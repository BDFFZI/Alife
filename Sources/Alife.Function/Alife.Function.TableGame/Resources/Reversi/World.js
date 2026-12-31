function createWorld(THREE, scene, root, kit) {
    const T = THREE, pi = Math.PI, tau = 2 * pi;
    const vector = (x, y, z) => new T.Vector3(x, y, z);
    const up = vector(0, 1, 0);
    const squareX = i => i % 8 - 3.5, squareZ = i => Math.floor(i / 8) - 3.5;
    let seed = 808;
    const random = () => (seed = seed * 16807 % 2147483647) / 2147483647;

    function place(parent, object, x, y, z) {
        object.position.set(x, y, z);
        parent.add(object);
        return object;
    }
    const group = (parent, x = 0, y = 0, z = 0) => place(parent, new T.Group(), x, y, z);
    const mesh = (parent, shape, finish, x, y, z) => place(parent, new T.Mesh(shape, finish), x, y, z);
    const metal = (color, metalness = .69, roughness = .34, options) =>
        new T.MeshStandardMaterial({color, metalness, roughness, ...options});
    const lit = (color, options) => new T.MeshBasicMaterial({color, toneMapped: false, ...options});
    const cube = new T.BoxGeometry();
    function box(parent, material, x, y, z, w, h, d) {
        const part = mesh(parent, cube, material, x, y, z);
        part.scale.set(w, h, d);
        return part;
    }
    function brace(parent, material, a, b, width, depth = width) {
        const middle = a.clone().lerp(b, .5);
        const part = box(parent, material, middle.x, middle.y, middle.z, width, depth, a.distanceTo(b));
        part.quaternion.setFromUnitVectors(vector(0, 0, 1), b.clone().sub(a).normalize());
        return part;
    }
    function cylinder(parent, material, x, y, z, r, h, segments = 48) {
        return mesh(parent, new T.CylinderGeometry(r, r, h, segments), material, x, y, z);
    }
    function hoop(parent, material, radius, thickness, y, arc = tau, segments = 96) {
        const shape = new T.TorusGeometry(radius, thickness, 6, segments, arc);
        return mesh(parent, shape.rotateX(-pi / 2), material, 0, y, 0);
    }
    function radial(parent, count, callback) {
        for (let i = 0; i < count; i++) {
            const sector = group(parent);
            sector.rotation.y = tau * i / count;
            callback(sector, i);
        }
    }
    function plate(parent, material, width, depth, bevel, height, y) {
        const x = width / 2, z = depth / 2;
        const shape = new T.Shape();
        shape.moveTo(-x + bevel, -z);
        shape.lineTo(x - bevel, -z);
        shape.lineTo(x, -z + bevel);
        shape.lineTo(x, z - bevel);
        shape.lineTo(x - bevel, z);
        shape.lineTo(-x + bevel, z);
        shape.lineTo(-x, z - bevel);
        shape.lineTo(-x, -z + bevel);
        shape.closePath();
        const body = new T.ExtrudeGeometry(shape, {
            depth: height, bevelSize: .018, bevelThickness: .018, bevelSegments: 1
        });
        return mesh(parent, body.rotateX(-pi / 2), material, 0, y, 0);
    }

    scene.background = new T.Color(0x030619);
    const sun = place(scene, new T.DirectionalLight(0xffedd5, 2.45), -7, 12, -6);
    sun.castShadow = true;
    sun.shadow.mapSize.set(1024, 1024);
    Object.assign(sun.shadow.camera, {left: -6.5, right: 6.5, bottom: -6.5, top: 6.5, near: 4, far: 28});
    sun.shadow.camera.updateProjectionMatrix();
    sun.shadow.normalBias = .008;
    sun.shadow.bias = -.00024;
    place(scene, new T.DirectionalLight(0x89beff, 1.4), 5, 3, 4);
    scene.add(new T.HemisphereLight(0xb4cdff, 0x664bb3, 1.05));
    scene.environmentIntensity = 1.3;
    place(scene, new T.PointLight(0x18d3ff, 23, 8), -5.2, 2.7, .4);
    place(scene, new T.PointLight(0x925aff, 32, 8), 5.2, 2.7, .4);

    // Stars and diffuse dust occupy separate depths, including below the open station.
    const glowMap = kit.texture(64, 64, ctx => {
        const light = ctx.createRadialGradient(32, 32, 0, 32, 32, 32);
        light.addColorStop(0, '#fff');
        light.addColorStop(.2, '#ffffffa0');
        light.addColorStop(.6, '#ffffff22');
        light.addColorStop(1, '#ffffff00');
        ctx.fillStyle = light;
        ctx.fillRect(0, 0, 64, 64);
    });
    function points(parent, size, map, opacity, count, generate) {
        const shape = new T.BufferGeometry(), positions = [], colors = [];
        for (let i = 0; i < count; i++) {
            const [position, color] = generate(i);
            positions.push(position.x, position.y, position.z);
            colors.push(color.r, color.g, color.b);
        }
        shape.setAttribute('position', new T.Float32BufferAttribute(positions, 3));
        shape.setAttribute('color', new T.Float32BufferAttribute(colors, 3));
        parent.add(new T.Points(shape, new T.PointsMaterial({
            size, map, opacity, vertexColors: true, transparent: true, depthWrite: false,
            toneMapped: false, blending: T.AdditiveBlending
        })));
    }
    const sky = group(scene);
    const star = () => [new T.Vector3().setFromSphericalCoords(65 + random() * 92,
        Math.acos(2 * random() - 1), tau * random()), new T.Color().setHSL(.5 + random() * .2, .55, .4 + random() * .58)];
    points(sky, .32, null, .85, 6200, star);
    points(sky, 1.5, glowMap, 1, 1550, star);
    points(sky, 31, glowMap, .17, 1100, () => {
        const angle = tau * random(), height = .83 * Math.cos(angle - 2.82) + (random() + random() - 1) * .45;
        return [new T.Vector3().setFromSphericalCoords(81 + random() * 56, pi / 2 + height, angle),
            new T.Color(random() > .5 ? 0x2252b3 : 0x762caa)];
    });

    // Periodic turbulence bends the cloud bands without a seam at the planet's meridian.
    const clouds = kit.texture(1024, 512, (ctx, w, h) => {
        const field = Float32Array.from({length: 65536}, random);
        const sample = (x, y) => field[(x & 255) + ((y & 255) << 8)];
        const mix = T.MathUtils.lerp;
        function noise(x, y) {
            const a = Math.floor(x), b = Math.floor(y);
            const u = T.MathUtils.smoothstep(x - a, 0, 1), v = T.MathUtils.smoothstep(y - b, 0, 1);
            return mix(mix(sample(a, b), sample(a + 1, b), u), mix(sample(a, b + 1), sample(a + 1, b + 1), u), v);
        }
        const pixels = ctx.createImageData(w, h);
        const bands = [[4,10,37],[11,28,78],[25,68,140],[46,138,181],[125,200,221],[246,221,190],[255,248,224]];
        for (let y = 0; y < h; y++) {
            for (let x = 0; x < w; x++) {
                const u = x / w, v = y / h;
                const warp = noise(u * 16, v * 12) + .45 * noise(u * 32, v * 24) + .17 * noise(u * 64, v * 64);
                const lat = y + warp * 20 + 8 * noise(u * 16 + warp, v * 25 + warp);
                const swirl = noise(u * 32, lat * .24) + .42 * noise(u * 128, lat * .69);
                const f = 2.5 * noise(6, lat * .056) + 1.2 * noise(8, lat * .32)
                    + 1.55 * swirl + .35 * random() + .38 * Math.sin(lat * .24);
                const n = T.MathUtils.clamp(Math.floor(f), 0, 5), index = 4 * (y * w + x);
                for (let c = 0; c < 3; c++) pixels.data[index + c] = mix(bands[n][c], bands[n + 1][c], f - n);
                pixels.data[index + 3] = 255;
            }
        }
        ctx.putImageData(pixels, 0, 0);
    });
    const system = group(scene, 23, -21.8, -31);
    system.rotation.set(-.44, .05, .38);
    const planet = mesh(system, new T.SphereGeometry(9.4, 64, 40), new T.ShaderMaterial({
        uniforms: {clouds: {value: clouds}},
        vertexShader: `
            varying vec2 coords;
            varying vec3 surface;
            varying vec3 direction;
            void main() {
                coords = uv;
                vec4 p = modelMatrix * vec4(position, 1.);
                surface = mat3(modelMatrix) * normal;
                direction = cameraPosition - p.xyz;
                gl_Position = projectionMatrix * viewMatrix * p;
            }`,
        fragmentShader: `
            uniform sampler2D clouds;
            varying vec2 coords;
            varying vec3 surface;
            varying vec3 direction;
            void main() {
                vec3 normal = normalize(surface);
                float light = dot(normal, normalize(vec3(-1., .75, -.68)));
                float rim = pow(1. - max(0., dot(normal, normalize(direction))), 3.);
                vec3 sky = vec3(.04, .51, 1.);
                vec3 gas = texture2D(clouds, coords).rgb;
                vec3 color = gas * (.025 + max(0., light + .075) * 1.62);
                color += sky * (rim * (.14 + max(light, 0.)) + .014);
                gl_FragColor = vec4(color, 1.);
                #include <tonemapping_fragment>
                #include <colorspace_fragment>
            }`
    }), 0, 0, 0);
    mesh(system, new T.SphereGeometry(9.85, 64, 40), new T.ShaderMaterial({
        transparent: true, blending: T.AdditiveBlending, depthWrite: false, side: T.BackSide,
        vertexShader: `
            varying vec3 direction;
            varying vec3 surface;
            void main() {
                vec4 p = modelViewMatrix * vec4(position, 1.);
                surface = normalMatrix * normal;
                direction = -p.xyz;
                gl_Position = projectionMatrix * p;
            }`,
        fragmentShader: `
            varying vec3 direction;
            varying vec3 surface;
            void main() {
                float edge = abs(dot(normalize(direction), normalize(surface)));
                gl_FragColor = vec4(.24, .58, 1., pow(smoothstep(0., .31, edge), 3.));
            }`
    }), 0, 0, 0);
    const ringMap = kit.texture(1024, 2, ctx => {
        for (let i = 0; i < 1024; i++) {
            const gap = (i > 263 && i < 295) || (i > 850 && i < 924);
            const band = .55 + .15 * Math.cos(i * .031) + .14 * Math.sin(i * .22) + .14 * Math.sin(i * .53);
            ctx.globalAlpha = gap ? .07 : band * (.55 + .43 * random());
            ctx.fillStyle = i < 263 || i > 860 ? '#7cbeff' : '#ffd8ae';
            ctx.fillRect(i, 0, 1, 2);
        }
    });
    const belt = new T.RingGeometry(12, 21, 160).rotateX(-pi / 2);
    const vertices = belt.attributes.position;
    for (let i = 0; i < vertices.count; i++) {
        belt.attributes.uv.setXY(i, i <= 160 ? 0 : 1, .5);
    }
    mesh(system, belt, lit(0xffffff, {
        map: ringMap, side: T.DoubleSide, transparent: true, depthWrite: false
    }), 0, 0, 0);
    const belts = group(system);
    const ice = lit(0xffdeb3, {transparent: true, opacity: .54, depthWrite: false});
    for (const radius of [12, 14.3, 14.7, 19.35, 20.95]) hoop(belts, ice, radius, .023, 0, tau, 112);
    kit.batch(belts);
    points(system, .09, null, .85, 2900, () => {
        const a = random() * tau, r = 12 + random() * 9;
        return [vector(Math.cos(a) * r, random() * .18, Math.sin(a) * r), new T.Color(0xcbdcff)];
    });
    const moon = metal(0xb9784f, .1, .84, {map: clouds, emissive: 0xcc601e, emissiveMap: clouds, emissiveIntensity: 1.3});
    mesh(scene, new T.SphereGeometry(4.4, 48, 24), moon, -20, -23, -31).rotation.z = .74;
    mesh(scene, new T.SphereGeometry(2.75, 36, 20), moon, 14, -25, 29);

    const brushed = kit.texture(256, 256, ctx => {
        ctx.fillStyle = '#e8edff';
        ctx.fillRect(0, 0, 256, 256);
        for (let i = 0; i < 3200; i++) {
            ctx.fillStyle = random() > .5 ? '#ffffff42' : '#0e173a21';
            ctx.fillRect(random() * 300 - 48, random() * 256, random() * 56, .7);
        }
        ctx.strokeStyle = '#191d354f';
        ctx.lineWidth = 4;
        ctx.strokeRect(0, 0, 256, 256);
    });
    const graphite = metal(0x253452, .53, .49, {map: brushed});
    const titanium = metal(0x92a9c3, .65, .42, {map: brushed});
    const gunmetal = metal(0x4c6177, .57, .45, {map: brushed});
    const brass = metal(0xc38243, .76, .28), ceramic = metal(0xcddcec, .46);
    const cyan = lit(0x64fbff), violet = lit(0xd095ff), amber = lit(0xffbc6c), white = lit(0xe0f9ff);
    const blue = lit(0x1371bb);
    const additive = {transparent: true, blending: T.AdditiveBlending, depthWrite: false};
    const horizontal = new T.PlaneGeometry(1, 1).rotateX(-pi / 2);
    function glow(parent, finish, x, y, z, width, depth) {
        const part = mesh(parent, horizontal, finish, x, y, z);
        part.scale.set(width, 1, depth);
        return part;
    }

    // Interrupted trusses keep the view into space open between the docking arms.
    const station = group(scene);
    hoop(station, graphite, 8.55, .29, -3.25);
    hoop(station, titanium, 8.31, .09, -2.97);
    hoop(station, blue, 8.24, .036, -3.18);
    hoop(station, graphite, 9.12, .13, -4.18);
    hoop(station, brass, 8.98, .055, -4.25);
    radial(station, 48, (sector, i) => {
        const a = vector(-.55, -3.27, 8.54), b = vector(.55, -3.27, 8.54);
        const foot = vector(0, -4.18, 9.12);
        brace(sector, gunmetal, a, foot, .1, .13);
        brace(sector, titanium, b, foot, .07, .1);
        if (i % 3 === 0) {
            box(sector, graphite, 0, -3.46, 8.67, .62, 1.42, 1.05).rotation.x = -.34;
            box(sector, gunmetal, 0, -2.82, 8.46, .51, .26, 1.47);
            for (const x of [-.22, .22]) box(sector, titanium, x, -2.66, 8.46, .048, .08, 1.35);
            box(sector, amber, 0, -2.65, 8, .32, .08, .14);
        } else {
            box(sector, gunmetal, 0, -3, 8.56, 1.07, .18, .66);
            box(sector, i % 2 ? cyan : blue, 0, -2.9, 8.34, .92, .02, .054);
            for (let j = -2; j <= 2; j++) box(sector, graphite, j * .17, -2.88, 8.68, .09, .06, .3);
        }
    });
    const orbit = group(station, 0, -27, 0);
    orbit.rotation.set(-.36, 0, -.18);
    for (const r of [23.4, 25.4]) {
        hoop(orbit, gunmetal, r, .36, 0, tau, 144);
        hoop(orbit, blue, r, .075, .36, tau, 144);
    }
    radial(orbit, 80, (sector, i) => {
        box(sector, graphite, 0, 0, 24.4, 1.82, .48, 1.7);
        box(sector, titanium, 0, .28, 24.4, .17, .12, 2.16).rotation.y = .58;
        box(sector, i % 4 ? white : amber, .48, .27, 24.8, .49, .06, .13);
    });
    radial(station, 8, (sector, i) => {
        sector.rotation.y -= .219;
        const tower = group(sector, 0, -1, 24);
        for (const x of [-.84, .84]) {
            box(tower, graphite, x, -2, 0, .45, 30, 1.4);
            box(tower, titanium, x, .32, -.77, .14, 24.1, .18);
            for (const y of [-8, 0, 8]) box(tower, blue, x, y, -.88, .11, 5.65, .06);
        }
        for (let j = -8; j <= 6; j++) {
            box(tower, gunmetal, 0, j * 2, .07, .26, 2.62, .74).rotation.z = j % 2 ? .72 : -.72;
            box(tower, titanium, 0, j * 2, 0, 2.24, .14, 1.77);
        }
        for (const y of [-16.5, 11]) {
            box(tower, graphite, 0, y, 0, 3.55, 2, 2.22);
            box(tower, amber, 0, y, -1.13, 2.6, .12, .1);
        }
        for (const y of [-12, -4, 4]) {
            box(tower, graphite, 0, y, -.87, 2.55, 2.27, .58);
            box(tower, gunmetal, 0, y, -1.26, 2.23, 1.82, .3);
            for (let j = -2; j <= 2; j++) {
                box(tower, j === 2 ? amber : graphite, 0, y + j * .32, -1.44, 1.61, .15, .12);
            }
            for (const x of [-1.12, 1.12]) {
                box(tower, brass, x, y, -1.36, .15, 2, .29);
                box(tower, titanium, x, y + 3.84, -.43, .1, 5.4, .17);
            }
        }
        if (i % 2) {
            brace(tower, graphite, vector(0, -12, 0), vector(0, -23, -10), .68, 1.6);
            brace(tower, titanium, vector(0, -12, -1), vector(0, -22, -10.8), .18);
        }
    });
    for (const y of [-16.5, 10]) {
        hoop(station, gunmetal, 24, .45, y, tau, 144);
        hoop(station, cyan, 23.54, .055, y, tau, 144);
        hoop(station, graphite, 24.4, .27, y - 1.3, tau, 144);
    }
    kit.batch(station);

    const turbine = group(scene, 0, -1.36, 0);
    hoop(turbine, titanium, 5.37, .11, 0);
    hoop(turbine, blue, 5.2, .066, 0);
    radial(turbine, 36, (sector, i) => {
        box(sector, gunmetal, 0, .01, 5.35, .64, .21, .64).rotation.y = .28;
        box(sector, i % 3 ? cyan : amber, 0, .12, 5.35, .46, .03, .065).rotation.y = .28;
    });
    kit.batch(turbine);

    const chassis = group(scene);
    cylinder(chassis, graphite, 0, -1.22, 0, 3.82, 1, 16);
    hoop(chassis, cyan, 3.83, .07, -1.22);
    hoop(chassis, gunmetal, 4, .18, -1.52);
    plate(chassis, graphite, 8.94, 8.94, .86, .32, -.96);
    plate(chassis, blue, 9.02, 9.02, .57, .08, -.65);
    plate(chassis, gunmetal, 9.22, 9.22, .42, .26, -.56);
    plate(chassis, graphite, 9.08, 9.08, .38, .21, -.31);
    plate(chassis, cyan, 8.17, 8.17, .07, .025, -.118);
    const edge = kit.texture(1024, 128, (ctx, w, h) => {
        ctx.fillStyle = '#101e33';
        ctx.fillRect(0, 0, w, h);
        ctx.fillStyle = '#90b6d3';
        for (let i = 0; i < w; i += 8) ctx.fillRect(i, 2, 1, i % 32 ? 5 : 9);
        ctx.fillStyle = '#d8f5ff';
        ctx.textAlign = 'center';
        ctx.font = 'bold 37px Consolas, monospace';
        for (let i = 0; i < w; i += 8) ctx.fillRect(i, 66, 1, i % 32 ? 5 : 9);
        for (let i = 0; i < 8; i++) {
            ctx.fillText('abcdefgh'[i], 64 + i * 128, 45);
            ctx.fillText(String(i + 1), 64 + i * 128, 109);
        }
    });
    function ruler(ranks) {
        const shape = new T.PlaneGeometry(8, .32).rotateX(-pi / 2);
        const uv = shape.attributes.uv;
        for (let i = 0; i < uv.count; i++) uv.setY(i, (uv.getY(i) + (ranks ? 0 : 1)) / 2);
        return shape;
    }
    const marks = lit(0xffffff, {map: edge});
    const files = ruler(false), ranks = ruler(true);
    radial(chassis, 4, (side, i) => {
        const light = i % 2 ? violet : cyan;
        box(side, titanium, 0, -.093, 4.29, 8.35, .16, .47);
        box(side, graphite, 0, -.163, 4.48, 8.28, .22, .18);
        box(side, light, 0, -.039, 4.51, 8.26, .037, .05);
        mesh(side, i % 2 ? ranks : files, marks, 0, .001, 4.242).rotation.y = [0, pi, pi, 0][i];
        box(side, graphite, 0, -.405, 4.628, 7.7, .24, .05);
        for (const sign of [-1, 1]) {
            box(side, light, sign * 1.9, -.408, 4.66, 2.24, .051, .04);
            for (let j = 0; j < 6; j++) {
                box(side, titanium, sign * (3.17 + j * .127), -.4, 4.66, .062, .24, .1).rotation.z = .32;
            }
            box(side, brass, sign * 1.54, -.159, 4.59, .59, .25, .11);
            box(side, gunmetal, sign * 2.71, -.693, 4.48, 1.34, .23, .19);
            box(side, ceramic, sign * 2.71, -.693, 4.581, 1.04, .077, .025);
        }
        for (let j = -2; j <= 2; j++) box(side, amber, j * .18, -.39, 4.667, .11, .107, .041).rotation.z = .37;
        const lock = group(side, 4.256, .012, 4.256);
        plate(lock, gunmetal, .51, .51, .13, .19, -.2);
        cylinder(lock, graphite, 0, .021, 0, .191, .07, 16);
        hoop(lock, brass, .171, .028, .058, tau, 32);
        cylinder(lock, titanium, 0, .058, 0, .118, .07, 6);
        cylinder(lock, graphite, 0, .093, 0, .06, .01, 6);
        for (let j = 0; j < 5; j++) {
            box(side, amber, 3.46 + j * .102, -.016, 4.405, .054, .025, .105).rotation.y = .42;
        }
        const arm = group(side);
        arm.rotation.y = pi / 4;
        brace(arm, gunmetal, vector(0, -.63, 5.37), vector(0, -3.4, 8.72), .57, .45);
        for (const x of [-.38, .38]) {
            const piston = group(arm, x, -2.04, 7.1);
            piston.rotation.x = -.89;
            cylinder(piston, titanium, 0, 0, 0, .073, 4.2, 12);
            cylinder(piston, graphite, 0, -.87, 0, .142, 2.12, 16);
            for (const y of [-1.86, -.16, .15, 1.59]) cylinder(piston, brass, 0, y, 0, .152, .11, 16);
            cylinder(piston, light, 0, -.03, 0, .147, .055, 16);
        }
        for (let j = 0; j < 6; j++) {
            box(arm, titanium, 0, -1.1 - j * .26, 6.42 + j * .315, .48, .16, .12).rotation.x = -.88;
        }
        box(arm, graphite, 0, -.425, 6.134, .61, .67, .29);
        box(arm, light, 0, -.342, 6.29, .47, .086, .02);
    });
    kit.batch(chassis);

    const tileMap = kit.texture(256, 256, (ctx, w, h) => {
        const surface = ctx.createLinearGradient(0, 0, w, h);
        surface.addColorStop(0, '#25596f');
        surface.addColorStop(.45, '#163651');
        surface.addColorStop(1, '#11223d');
        ctx.fillStyle = surface;
        ctx.fillRect(0, 0, w, h);
        ctx.fillStyle = '#b8fbff14';
        for (let i = 0; i < 1100; i++) ctx.fillRect(random() * w, random() * h, random() * 9, .5);
        for (let i = 0; i < w; i += 12) {
            for (let j = 0; j < h; j += 12) ctx.fillRect(i, j, 2, 2);
        }
        ctx.strokeStyle = '#56cbdd60';
        ctx.lineWidth = 1.5;
        ctx.strokeRect(7, 7, w - 14, h - 14);
        ctx.translate(128, 128);
        for (let i = 0; i < 4; i++) {
            ctx.strokeStyle = '#9efcffb0';
            ctx.lineWidth = 3;
            ctx.beginPath();
            ctx.moveTo(99, 115);
            ctx.lineTo(115, 115);
            ctx.lineTo(115, 99);
            ctx.stroke();
            ctx.rotate(pi / 2);
        }
    });
    const glass = metal(0xffffff, .34, .27, {map: tileMap, emissiveMap: tileMap, emissive: 0x76d4fb, emissiveIntensity: .34});
    const tiles = group(scene);
    for (let i = 0; i < 64; i++) {
        const x = squareX(i), z = squareZ(i);
        box(tiles, glass, x, -.05, z, .983, .1, .983).receiveShadow = true;
    }
    for (const x of [-2, 2]) {
        for (const z of [-2, 2]) {
            cylinder(tiles, graphite, x, .004, z, .076, .009, 16);
            cylinder(tiles, white, x, .01, z, .044, .005, 16);
        }
    }
    kit.batch(tiles);

    const accents = {B: cyan, W: violet};
    function projector(side) {
        const mount = group(scene);
        const base = group(mount);
        const tint = accents[side];
        cylinder(base, graphite, 0, -1.18, 0, 1.02, .47, 12);
        cylinder(base, gunmetal, 0, -.93, 0, .88, .13);
        cylinder(base, graphite, 0, -.86, 0, .64, .08);
        hoop(base, tint, .63, .025, -.794);
        hoop(base, titanium, .93, .071, -.94);
        hoop(base, tint, 1.015, .033, -1.21);
        radial(base, 12, part => {
            box(part, titanium, 0, -.94, .895, .14, .31, .258);
            box(part, brass, 0, -.78, .895, .112, .035, .12);
            box(part, tint, 0, -.835, .73, .06, .045, .12);
        });
        kit.batch(base);
        const beam = lit(tint.color, {...additive, opacity: .67, map: glowMap});
        glow(mount, beam, 0, -.77, 0, 3.5, 3.5);
        const flux = group(mount);
        for (let i = 0; i < 3; i++) {
            hoop(flux, tint, .48 + i * .045, .014, -.6 + i * .18, pi * 1.25, 36).rotation.y = i * 2.1;
        }
        radial(flux, 16, (part, i) => {
            const h = .1 + .33 * ((i * 7) % 16) / 16;
            box(part, tint, 0, -.74 + h / 2, .388, .012, h, .012);
        });
        kit.batch(flux);

        const dial = group(mount, 0, .47, 0);
        const rim = group(dial);
        cylinder(rim, graphite, 0, 0, 0, .927, .22);
        hoop(rim, titanium, .9, .046, .1);
        hoop(rim, tint, .932, .024, -.027);
        hoop(rim, tint, .815, .022, .123);
        radial(rim, 4, sector => {
            hoop(sector, tint, .985, .027, .066, pi * .31, 20);
            box(sector, brass, 0, .091, .935, .16, .078, .135);
        });
        kit.batch(rim);
        const map = kit.texture(256, 256, () => {});
        map.anisotropy = 1;
        mesh(dial, new T.CircleGeometry(.805, 64).rotateX(-pi / 2), lit(0xffffff, {map}), 0, .119, 0);
        const ctx = map.image.getContext('2d');
        let previous = -1, selected;
        function display(score, active) {
            if (score === previous && active === selected) return;
            previous = score;
            selected = active;
            const color = '#' + tint.color.getHexString();
            ctx.save();
            ctx.translate(128, 128);
            ctx.fillStyle = '#07142a';
            ctx.fillRect(-128, -128, 256, 256);
            ctx.fillStyle = color;
            for (let i = 0; i < 64; i++) {
                ctx.globalAlpha = i < score ? 1 : .27;
                ctx.fillRect(-3, -121, 6, i < score ? 16 : 8);
                ctx.rotate(tau / 64);
            }
            ctx.globalAlpha = 1;
            ctx.textAlign = 'center';
            ctx.font = 'bold 22px Segoe UI, sans-serif';
            ctx.fillText(side === 'B' ? 'BLACK' : 'WHITE', 0, -58);
            ctx.font = 'bold 114px Segoe UI, sans-serif';
            ctx.shadowBlur = active ? 12 : 4;
            ctx.shadowColor = color;
            ctx.fillStyle = active ? '#ffffff' : color;
            ctx.fillText(String(score).padStart(2, '0'), 0, 48);
            ctx.fillStyle = side === 'B' ? '#030510' : '#ffffff';
            ctx.strokeStyle = color;
            ctx.lineWidth = 3;
            ctx.beginPath();
            ctx.arc(0, 78, 15, 0, tau);
            ctx.fill();
            ctx.stroke();
            ctx.restore();
            map.needsUpdate = true;
        }
        function float(t) {
            const narrow = kit.camera.aspect < 1.43;
            const sign = side === 'B' ? -1 : 1;
            const eye = kit.camera.position;
            const near = narrow ? -eye.z : sign * eye.x;
            const retract = T.MathUtils.smoothstep(near, eye.y * .49, eye.y * .89);
            mount.position.set(sign * (narrow ? 2.48 : 6.18), -1.65 * retract, narrow ? -6.03 : .12);
            dial.position.y = .47 + .078 * Math.sin(1.62 * t + sign);
            dial.quaternion.copy(kit.camera.quaternion);
            dial.rotateY(-sign * .11);
            dial.rotateX(pi / 2 - .28);
            flux.rotation.y = t * sign;
        }
        float(0);
        return {display, float};
    }
    const blackDial = projector('B'), whiteDial = projector('W');

    // Each piece has two permanent faces on the same axis. All pieces share the same draws.
    function instances(shape, material, count = 64) {
        const batch = new T.InstancedMesh(shape, material, count);
        batch.instanceMatrix.setUsage(T.DynamicDrawUsage);
        batch.frustumCulled = false;
        batch.count = 0;
        scene.add(batch);
        return batch;
    }
    const cap = new T.LatheGeometry([
        new T.Vector2(.39, .008), new T.Vector2(.417, .035), new T.Vector2(.416, .074),
        new T.Vector2(.407, .096), new T.Vector2(.384, .11), new T.Vector2(.345, .116),
        new T.Vector2(.329, .112), new T.Vector2(0, .125)
    ], 32);
    const obsidian = metal(0x111a31, .32, .31), porcelain = metal(0xf0f5ff, .25, .29);
    const darkFace = instances(cap, obsidian);
    const paleFace = instances(cap.clone().rotateX(pi), porcelain);
    const band = instances(new T.CylinderGeometry(.409, .409, .046, 32, 1, true), brass);
    const inlay = new T.RingGeometry(.323, .343, 32).rotateX(-pi / 2);
    const blueRim = instances(inlay.clone().translate(0, .117, 0), cyan);
    const pearlRim = instances(inlay.rotateX(pi).translate(0, -.117, 0), lit(0xb6a1e1));
    const pieces = [darkFace, paleFace, band, blueRim, pearlRim];
    darkFace.castShadow = paleFace.castShadow = true;
    darkFace.receiveShadow = paleFace.receiveShadow = true;
    const contact = instances(horizontal, lit(0x010412, {map: glowMap, transparent: true, opacity: .98, depthWrite: false}));
    const hintRing = instances(new T.TorusGeometry(.195, .016, 5, 32).rotateX(-pi / 2), cyan);
    const hintDot = instances(new T.SphereGeometry(.061, 12, 8), white);
    const aura = instances(horizontal, lit(0xffffff, {map: glowMap, ...additive, opacity: .61}));
    const target = group(scene);
    radial(target, 4, side => {
        box(side, amber, .335, .025, .453, .22, .029, .035);
        box(side, amber, .453, .025, .37, .035, .029, .2);
    });
    kit.batch(target);
    target.visible = false;

    const hintMap = kit.texture(128, 128, () => {});
    const cursor = group(scene);
    cylinder(cursor, graphite, 0, .041, 0, .341, .066);
    hoop(cursor, white, .327, .016, .089, tau, 48);
    mesh(cursor, new T.CircleGeometry(.311, 40).rotateX(-pi / 2), lit(0xffffff, {map: hintMap}), 0, .083, 0);
    cursor.visible = false;
    const canvas = root.querySelector('.tg-canvas');
    const plane = new T.Plane(up, 0), point = new T.Vector3();
    let cells = [], hovered = -1;
    function locate(raycaster) {
        if (!raycaster || !raycaster.ray.intersectPlane(plane, point)) return -1;
        const x = Math.floor(point.x + 4), z = Math.floor(point.z + 4);
        if (x < 0 || x > 7 || z < 0 || z > 7) return -1;
        const i = z * 8 + x;
        return cells[i]?.disabled === false ? i : -1;
    }
    function highlight(i) {
        if (i === hovered) return;
        hovered = i;
        cursor.visible = i >= 0;
        canvas.style.cursor = i >= 0 ? 'pointer' : '';
        if (i < 0) return;
        cursor.position.set(squareX(i), 0, squareZ(i));
        const ctx = hintMap.image.getContext('2d');
        ctx.fillStyle = '#101a30';
        ctx.fillRect(0, 0, 128, 128);
        ctx.textAlign = 'center';
        ctx.fillStyle = '#ffffff';
        ctx.font = 'bold 85px Consolas, monospace';
        ctx.fillText(cells[i].dataset.flips, 64, 93);
        hintMap.needsUpdate = true;
    }
    function onFocus(e) {
        highlight(cells.indexOf(e.target));
    }
    const clear = () => highlight(-1);
    root.addEventListener('focusin', onFocus);
    root.addEventListener('focusout', clear);

    const pulse = instances(new T.RingGeometry(.45, .49, 48).rotateX(-pi / 2), lit(0xffffff, additive));
    const trail = instances(cube, lit(0xffffff, additive));
    const sparks = instances(new T.OctahedronGeometry(), lit(0xffffff, additive), 64 * 6);
    const transform = new T.Object3D(), tint = new T.Color(), axis = new T.Vector3();
    function write(batch, color) {
        transform.updateMatrix();
        if (color) batch.setColorAt(batch.count, color);
        batch.setMatrixAt(batch.count++, transform.matrix);
    }
    function upload(batch) {
        batch.instanceMatrix.needsUpdate = true;
        if (batch.instanceColor) batch.instanceColor.needsUpdate = true;
    }
    const motion = [...pieces, contact, pulse, trail, sparks];
    let board = '', lastMove = -1, changes = [], elapsed = 0, animating = false;
    function animate(age) {
        for (const batch of motion) batch.count = 0;
        animating = false;
        for (let i = 0; i < board.length; i++) {
            if (board[i] === '.') continue;
            const x = squareX(i), z = squareZ(i), blackUp = board[i] === 'B';
            let lift = 0, turn = 0;
            if (changes[i]) {
                const origin = i === lastMove;
                const dx = x - squareX(lastMove), dz = z - squareZ(lastMove);
                const step = Math.max(Math.abs(dx), Math.abs(dz));
                const start = origin ? 0 : .13 + step * .085;
                const duration = origin ? .22 : .43;
                const progress = T.MathUtils.clamp((age - start) / duration, 0, 1);
                const impact = age - start - duration;
                if (impact < .37) animating = true;
                if (origin) {
                    lift = 1.42 * (1 - progress * progress);
                } else {
                    axis.set(dz, 0, -dx).normalize();
                    lift = 2.81 * progress * (1 - progress);
                    turn = pi * (T.MathUtils.smoothstep(progress, 0, 1) - 1);
                    const wave = (age - start + .12) / .19;
                    if (wave > 0 && wave < 1) {
                        const length = Math.hypot(dx, dz) / step;
                        transform.position.set(x - (1 - wave) * dx / step, .026, z - (1 - wave) * dz / step);
                        transform.rotation.set(0, Math.atan2(dx, dz), 0);
                        transform.scale.set(.062, .032, length * .89);
                        write(trail, accents[board[i]].color);
                    }
                }
                if (impact > 0 && impact < .37) {
                    const phase = impact / .37;
                    lift = phase < .5 ? .055 * Math.sin(phase * tau) : 0;
                    tint.copy(accents[board[i]].color).multiplyScalar(1 - phase);
                    transform.position.set(x, .018, z);
                    transform.rotation.set(0, 0, 0);
                    transform.scale.setScalar(.83 + phase * (origin ? 2.3 : 1));
                    write(pulse, tint);
                    for (let j = 0; j < 6; j++) {
                        const a = j * tau / 6 + i;
                        const radius = .35 + phase * (.21 + j * .055);
                        transform.position.set(x + Math.sin(a) * radius, .055 + (1.3 + j * .19) * phase * (1 - phase), z + Math.cos(a) * radius);
                        transform.scale.set(.022, .074 * (1 - phase), .022);
                        write(sparks, tint);
                    }
                }
            }
            transform.position.set(x, .004, z);
            transform.rotation.set(0, 0, 0);
            transform.scale.setScalar(1.62 - .52 * lift);
            write(contact);
            transform.position.y = .127 + lift;
            transform.scale.setScalar(1);
            if (turn) transform.quaternion.setFromAxisAngle(axis, turn);
            if (!blackUp) transform.rotateX(pi);
            transform.updateMatrix();
            for (const batch of pieces) batch.setMatrixAt(batch.count++, transform.matrix);
        }
        for (const batch of motion) upload(batch);
        kit.invalidateShadow();
    }

    function update() {
        const grid = root.querySelector('.rv-grid');
        const preview = root.dataset.preview === 'true';
        cells = Array.from(root.querySelectorAll('.rv-cell'));
        const next = cells.map(cell => cell.dataset.disc).join('');
        const last = Number(grid?.dataset.last ?? -1);
        const side = grid?.dataset.turn;
        if (next !== board) {
            clear();
            changes = [];
            if (board && !preview && last >= 0 && !kit.reduced) {
                for (let i = 0; i < next.length; i++) changes[i] = next[i] !== board[i];
            }
            board = next;
            lastMove = last;
            target.visible = last >= 0;
            if (target.visible) target.position.set(squareX(last), 0, squareZ(last));
            elapsed = 0;
            animate(0);
        }
        if (cells[hovered]?.disabled) clear();
        let blacks = 0, whites = 0;
        const hints = [hintRing, hintDot, aura];
        for (const batch of hints) batch.count = 0;
        transform.rotation.set(0, 0, 0);
        for (let i = 0; i < cells.length; i++) {
            if (board[i] === 'B') blacks++;
            if (board[i] === 'W') whites++;
            if (preview || !cells[i].dataset.flips) continue;
            transform.position.set(squareX(i), .029, squareZ(i));
            transform.scale.setScalar(1);
            write(hintRing);
            write(hintDot);
            transform.scale.setScalar(.93);
            write(aura, accents[side].color);
        }
        if (hintRing.count) hintRing.material = accents[side];
        for (const batch of hints) upload(batch);
        blackDial.display(blacks, hintRing.count > 0 && side === 'B');
        whiteDial.display(whites, hintRing.count > 0 && side === 'W');
    }

    function view(aspect, preview, top) {
        if (preview) {
            if (aspect < 1) return {eye: [-10.8, 19.25, 16], target: [0, -3.35, 0], fov: 49};
            const shift = -Math.min(5.4, 2.7 * aspect);
            return {eye: [shift - 4.48, 11.35, 12.4], target: [shift, .71, 0], fov: 40};
        }
        const narrow = aspect < 1.43;
        const elevation = top ? pi / 2 : narrow ? 1.12 : .858;
        const z = narrow ? -.78 : top ? -.17 : .29;
        const heightFit = top ? (narrow ? 22.7 : 18.9) : (narrow ? 20.4 : 16.28);
        const distance = Math.max(heightFit, 15.7 / aspect + 4.6 * Math.cos(elevation));
        return {eye: [0, distance * Math.sin(elevation), z + distance * Math.cos(elevation)], target: [0, 0, z], fov: 35};
    }
    function frame(t, dt) {
        const time = kit.reduced ? 0 : t;
        planet.rotation.y = time * .009;
        turbine.rotation.y = -.046 * time;
        blackDial.float(time);
        whiteDial.float(time);
        if (cursor.visible) {
            const right = kit.camera.matrixWorld.elements;
            cursor.rotation.y = Math.atan2(-right[2], right[0]);
        }
        aura.material.opacity = .63 + .16 * Math.sin(3.6 * time);
        if (animating) {
            elapsed += dt;
            animate(elapsed);
        }
    }
    return {
        update, view, frame,
        pick(raycaster) { cells[locate(raycaster)]?.click(); },
        hover(raycaster) { highlight(locate(raycaster)); },
        dispose() {
            root.removeEventListener('focusin', onFocus);
            root.removeEventListener('focusout', clear);
        }
    };
}
