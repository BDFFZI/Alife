function createRelics(THREE) {
    const group = new THREE.Group();
    group.position.y = -.5;
    const { sin, cos, PI } = Math;
    const tau = 2 * PI;
    let seed = 1521;
    function random() {
        seed = (1664525 * seed + 1013904223) >>> 0;
        return seed / 4294967296;
    }

    function texture(width, height, paint) {
        const canvas = document.createElement('canvas');
        canvas.width = width;
        canvas.height = height;
        paint(canvas.getContext('2d'), width, height);
        const map = new THREE.CanvasTexture(canvas);
        map.colorSpace = THREE.SRGBColorSpace;
        map.anisotropy = 4;
        return map;
    }

    const grain = document.createElement('canvas');
    grain.width = grain.height = 256;
    const grainContext = grain.getContext('2d');
    const pixels = grainContext.createImageData(256, 256);
    for (let i = 0; i < pixels.data.length; i += 4) {
        pixels.data[i] = pixels.data[i + 1] = pixels.data[i + 2] = 255 * random();
        pixels.data[i + 3] = 255;
    }
    grainContext.putImageData(pixels, 0, 0);
    function mottling(ctx, width, height) {
        ctx.save();
        ctx.globalCompositeOperation = 'overlay';
        for (const size of [9, 24, 61, 128, 256]) {
            ctx.globalAlpha = size === 256 ? .22 : .13;
            ctx.drawImage(grain, 0, 0, size, size, 0, 0, width, height);
        }
        ctx.restore();
    }

    function mesh(geometry, material) {
        const part = new THREE.Mesh(geometry, material);
        part.castShadow = part.receiveShadow = true;
        group.add(part);
    }

    // Bake the static fittings into one indexed mesh per finish.
    const batches = new Map();
    const metal = new THREE.MeshStandardMaterial({
        vertexColors: true, metalness: .82, roughness: .36,
        map: texture(128, 128, (ctx, w, h) => {
            ctx.fillStyle = '#eddfc9';
            ctx.fillRect(0, 0, w, h);
            mottling(ctx, w, h);
        })
    });
    const matte = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: .73 });
    const polished = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: .34 });
    const bronze = 0x996237, gilt = 0xe9b964, recess = 0x543220;
    const frame = new THREE.Matrix4();
    function place(x, z, angle) {
        frame.makeRotationY(angle).setPosition(x, 0, z);
    }

    function add(geometry, material, tint, x = 0, y = 0, z = 0) {
        if (!batches.has(material)) batches.set(material, { positions: [], normals: [], colors: [], uvs: [], indices: [] });
        const { positions, normals, colors, uvs, indices } = batches.get(material);
        const offset = positions.length / 3;
        geometry.applyMatrix4(new THREE.Matrix4().makeTranslation(x, y, z).premultiply(frame));
        const { position, normal, uv, color } = geometry.attributes;
        const base = new THREE.Color(tint);
        for (let i = 0; i < position.count; i++) {
            positions.push(position.getX(i), position.getY(i), position.getZ(i));
            normals.push(normal.getX(i), normal.getY(i), normal.getZ(i));
            if (color) colors.push(color.getX(i), color.getY(i), color.getZ(i));
            else colors.push(base.r, base.g, base.b);
            if (material.map) uvs.push(uv.getX(i), uv.getY(i));
        }
        if (geometry.index) {
            for (const index of geometry.index.array) indices.push(offset + index);
        } else {
            for (let i = 0; i < position.count; i++) indices.push(offset + i);
        }
    }

    function turned(profile, segments = 32) {
        return new THREE.LatheGeometry(profile.map(([r, y]) => new THREE.Vector2(r, y)), segments);
    }

    function ring(x, y, z, radius, gauge, tint = gilt, material = metal) {
        add(new THREE.TorusGeometry(radius, gauge, 5, 28).rotateX(PI / 2), material, tint, x, y, z);
    }

    function bead(x, y, z, r, height, tint, material = metal) {
        add(new THREE.SphereGeometry(r, 8, 4).scale(1, height / r, 1), material, tint, x, y, z);
    }

    function wire(points, radius, tint, material = metal) {
        const curve = new THREE.CatmullRomCurve3(points.map(p => new THREE.Vector3(...p)));
        add(new THREE.TubeGeometry(curve, points.length * 3, radius, 8), material, tint);
    }

    // A lobed brass foot, turned stem and two chased scroll arms.
    place(5.7, -2.8, -.24);
    const stem = turned([
        [0, 0], [.46, 0], [.49, .03], [.49, .066], [.45, .086], [.43, .1],
        [.428, .13], [.4, .145], [.32, .173], [.245, .23], [.205, .285],
        [.154, .296], [.136, .33], [.14, .36], [.19, .415], [.194, .46],
        [.178, .51], [.115, .58], [.084, .655], [.093, .71], [.146, .75],
        [.145, .82], [.092, .871], [.08, 1.12], [.13, 1.18], [.132, 1.22],
        [.091, 1.26], [.085, 1.35], [.145, 1.41], [0, 1.41]
    ], 64);
    const foot = stem.attributes.position;
    for (let i = 0; i < foot.count; i++) {
        const y = foot.getY(i);
        if ((y > .14 && y < .29) || (y > .36 && y < .58)) {
            const flute = .955 + .045 * cos(16 * Math.atan2(foot.getX(i), foot.getZ(i)));
            foot.setXYZ(i, foot.getX(i) * flute, y, foot.getZ(i) * flute);
        }
    }
    stem.computeVertexNormals();
    add(stem, metal, bronze);
    for (const [y, radius, gauge] of [[.066, .482, .016], [.13, .42, .013], [.29, .189, .019],
        [.36, .143, .015], [.6, .107, .018], [.736, .14, .019], [.833, .14, .015], [1.2, .132, .013]]) {
        ring(0, y, 0, radius, gauge);
    }
    for (let i = 0; i < 32; i++) {
        const a = tau * i / 32;
        bead(.437 * sin(a), .103, .437 * cos(a), .021, .022, gilt);
    }
    for (const side of [-1, 1]) {
        const arm = [[.09, .79], [.28, .69], [.51, .714], [.697, .866], [.72, 1.08]];
        const scroll = [[.695, .882], [.63, .996], [.484, 1.009], [.431, .916], [.5, .85], [.553, .91]];
        wire(arm.map(([x, y]) => [x * side, y, 0]), .052, bronze);
        wire(arm.map(([x, y]) => [x * side, y, .045]), .013, gilt);
        wire(scroll.map(([x, y]) => [x * side, y, 0]), .025, gilt);
        bead(.55 * side, .909, 0, .042, .044, bronze);
    }

    const wicks = [], lights = [];
    function candle(x, socket, top, scale) {
        add(turned([[0, -.09], [.09, -.09], [.117, -.06], [.112, -.018], [.17, .027],
            [.263, .064], [.278, .096], [.263, .109], [.234, .082], [.158, .057],
            [.143, .094], [.154, .186], [.144, .203], [.123, .202], [.12, .08], [0, .08]]),
            metal, bronze, x, socket, 0);
        ring(x, socket - .047, 0, .113, .015);
        ring(x, socket + .1, 0, .27, .012);
        ring(x, socket + .183, 0, .151, .012);
        ring(x, socket + .128, 0, .146, .008, recess);

        const wax = turned([[.127, socket + .12], [.126, top - .13], [.132, top - .06],
            [.128, top], [.106, top + .008], [.074, top - .023], [.03, top - .04], [0, top - .04]], 40);
        const rim = wax.attributes.position;
        const colors = [];
        for (let i = 0; i < rim.count; i++) {
            const a = tau * Math.floor(i / 8) / 40;
            const ripple = .019 * sin(3 * a + x) + .013 * sin(5 * a + 4 * x) + .006 * cos(9 * a);
            const row = i % 8;
            rim.setY(i, rim.getY(i) + ripple * [0, 0, .5, 1, 1, .5, 0, 0][row]);
            const color = new THREE.Color([0xb68c58, 0xecd39f, 0xffd180, 0xffb442,
                0xffce5f, 0xffdb74, 0xb87126, 0x483126][row]);
            colors.push(color.r, color.g, color.b);
        }
        wax.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
        wax.computeVertexNormals();
        add(wax, matte, 0, x);
        for (let i = 0; i < 8; i++) {
            const a = tau * i / 8 + random() * .38;
            const end = top - (.14 + random() * .72) * (top - socket - .21);
            const r = .012 + random() * .016;
            const drip = turned([[0, end - r], [.84 * r, end - .6 * r], [r, end], [.7 * r, end + .04],
                [.61 * r, (end + top) / 2], [1.15 * r, top - .071], [1.24 * r, top - .054], [0, top - .026]], 8);
            const drops = drip.attributes.position;
            for (let j = 0; j < drops.count; j++) {
                const bend = Math.max(0, drops.getY(j) - top + .073);
                drops.setZ(j, drops.getZ(j) - bend * .66);
            }
            add(drip.rotateY(a), matte, 0xf6dca8, x + .123 * sin(a), 0, .123 * cos(a));
        }
        wire([[x, top - .04, 0], [x, top + .013, 0], [x + .015, top + .066, 0]], .011, 0x2a1712, matte);
        const root = new THREE.Vector3(x + .006, top + .032, 0).applyMatrix4(frame);
        wicks.push(root.x, root.y, root.z, scale);
        const light = new THREE.PointLight(0xff922d, 1, 6);
        lights.push(light);
        group.add(light);
    }
    candle(-.72, 1.06, 1.79, .78);
    candle(0, 1.42, 2.23, .92);
    candle(.72, 1.06, 1.91, .85);

    // Two draws for the three flames and their halos. The wick stays in the same space as the brass.
    const roots = new THREE.InstancedBufferAttribute(new Float32Array(wicks), 4);
    const wind = new THREE.InstancedBufferAttribute(new Float32Array(lights.length * 4), 4)
        .setUsage(THREE.DynamicDrawUsage);
    const bounds = new THREE.Box3().setFromBufferAttribute(roots).getBoundingSphere(new THREE.Sphere());
    bounds.radius += .9;
    function instances(shape) {
        const geometry = new THREE.InstancedBufferGeometry().copy(shape);
        geometry.instanceCount = lights.length;
        geometry.setAttribute('wick', roots);
        geometry.setAttribute('wind', wind);
        geometry.boundingSphere = bounds;
        return geometry;
    }
    const flame = instances(turned([[0, 0], [.035, .032], [.061, .09], [.075, .16],
        [.081, .25], [.079, .34], [.071, .42], [.059, .51], [.046, .6], [.034, .69],
        [.023, .78], [.014, .86], [.007, .93], [0, 1]], 16));
    const body = new THREE.ShaderMaterial({
        transparent: true, depthWrite: false,
        vertexShader: `
            attribute vec4 wick, wind;
            varying float level, heat, facing;
            void main() {
                float h = position.y;
                level = h;
                heat = wind.w;
                // A ripple travels up the taper. All displacement vanishes at the wick.
                vec2 offset = wind.xy * h * (.28 + .72 * h);
                offset += vec2(wind.y, -wind.x) * (.24 * h * sin(6.28 * h + 4. * heat));
                vec2 radius = position.xz * (1. + .5 * (1. - wind.z) + .36 * (heat - 1.));
                vec3 p = vec3(radius.x + offset.x, .47 * h * wind.z, radius.y + offset.y);
                vec4 eye = modelViewMatrix * vec4(wick.xyz + wick.w * p, 1.);
                vec3 n = normal;
                n.y = (n.y - dot(n.xz, wind.xy) * (.28 + 1.44 * h)) / (.47 * wind.z);
                facing = dot(normalize(normalMatrix * n), normalize(-eye.xyz));
                gl_Position = projectionMatrix * eye;
            }`,
        fragmentShader: `
            varying float level, heat, facing;
            void main() {
                float core = smoothstep(.28, 1., facing) * (1. - smoothstep(.24, .84, level));
                vec3 amber = mix(vec3(1., .35, .015), vec3(1., .12, .004), smoothstep(.48, 1., level));
                vec3 color = mix(amber, vec3(1., .89, .57), core);
                color = mix(vec3(.06, .19, 1.), color, smoothstep(.055, .23, level));
                float alpha = (.38 + .6 * smoothstep(.04, .52, facing)) * (.55 + .45 * heat);
                alpha *= (1. - smoothstep(.77, 1., level)) * smoothstep(0., .12, level);
                gl_FragColor = vec4(color * heat, alpha);
                #include <colorspace_fragment>
            }`
    });
    group.add(new THREE.Mesh(flame, body));

    const halo = new THREE.ShaderMaterial({
        transparent: true, depthWrite: false, blending: THREE.AdditiveBlending,
        vertexShader: `
            attribute vec4 wick, wind;
            varying float heat;
            varying vec3 outward, view;
            void main() {
                heat = wind.w;
                vec3 center = vec3(.21 * wind.x, .18 * wind.z, .21 * wind.y);
                vec3 p = wick.xyz + wick.w * (center + position * (.54 + .15 * heat));
                vec4 eye = modelViewMatrix * vec4(p, 1.);
                outward = normalMatrix * normal;
                view = -eye.xyz;
                gl_Position = projectionMatrix * eye;
            }`,
        fragmentShader: `
            varying float heat;
            varying vec3 outward, view;
            void main() {
                float d = max(0., dot(normalize(outward), normalize(view)));
                float glow = .15 * pow(d, 6.) + .21 * pow(d, 42.);
                gl_FragColor = vec4(1., .48, .1, glow * heat);
            }`
    });
    const aura = new THREE.Mesh(instances(new THREE.SphereGeometry(1, 20, 12)), halo);
    aura.renderOrder = 1;
    group.add(aura);

    group.userData.update = time => {
        const draft = .064 * sin(2.8 * time) + .038 * cos(5.3 * time);
        for (let i = 0; i < lights.length; i++) {
            const t = time * (1 + .084 * i) + i * 1.47;
            const x = draft + .084 * sin(5.7 * t) + .046 * cos(11.3 * t);
            const z = .08 * cos(4.9 * t) + .044 * sin(9.2 * t);
            const pulse = .14 * sin(8.3 * t) + .085 * cos(14.6 * t) + .05 * sin(21.4 * t);
            const stretch = 1 + pulse - 2.6 * (x * x + z * z);
            const heat = 1 + pulse + .066 * cos(5.5 * t);
            wind.setXYZW(i, x, z, stretch, heat);
            const light = lights[i], scale = roots.getW(i);
            light.position.set(roots.getX(i) + .21 * scale * x, roots.getY(i) + .18 * scale * stretch,
                roots.getZ(i) + .21 * scale * z);
            light.intensity = 1.6 * scale * heat;
        }
        wind.needsUpdate = true;
    };
    group.userData.update(0);

    // Bindings and the seal share a six-petalled rosette.
    function rosette(x, y, z, radius, tint, material) {
        ring(x, y, z, radius, .05 * radius, tint, material);
        for (let i = 0; i < 6; i++) {
            const a = tau * i / 6;
            const petal = new THREE.TorusGeometry(.32 * radius, .048 * radius, 5, 14);
            petal.scale(.52, 1, 1).rotateX(PI / 2).rotateY(a);
            add(petal, material, tint, x + .48 * radius * sin(a), y, z + .48 * radius * cos(a));
        }
        bead(x, y, z, .16 * radius, .1 * radius, tint, material);
    }

    function slab(width, length, depth, bevel) {
        const shape = new THREE.Shape();
        const x = width / 2 - bevel, z = length / 2 - bevel;
        shape.moveTo(-x, -z);
        shape.lineTo(x, -z);
        shape.lineTo(x, z);
        shape.lineTo(-x, z);
        return new THREE.ExtrudeGeometry(shape, {
            depth: depth - bevel * 2, bevelThickness: bevel, bevelSize: bevel, bevelSegments: 2
        }).rotateX(-PI / 2).translate(0, bevel, 0);
    }

    place(-6.17, -2.23, .21);
    const leather = 0x481e18;
    for (const y of [0, .424]) add(slab(2.04, 2.88, .085, .028), matte, leather, 0, y);
    for (let i = 0; i < 18; i++) {
        const edge = i === 0 || i === 17;
        add(new THREE.BoxGeometry(1.91 + random() * .019, .019, 2.74 + random() * .024),
            matte, edge ? 0x704128 : [0xc79f6c, 0xdeb982, 0xab804c, 0xd1ae77][i % 4], 0, .093 + .019 * i);
    }
    const spine = new THREE.CylinderGeometry(.256, .256, 2.89, 24).rotateX(PI / 2);
    add(spine.scale(.57, 1, 1), matte, leather, -.965, .256);
    for (const z of [-1.24, -.74, 0, .74, 1.24]) {
        add(new THREE.CylinderGeometry(.274, .274, .091, 24).rotateX(PI / 2).scale(.61, .963, 1),
            matte, 0x642819, -.965, .273, z);
        for (const offset of [-.033, .033]) {
            add(new THREE.TorusGeometry(.274, .009, 5, 24).scale(.61, .963, 1), metal, bronze, -.965, .273, z + offset);
        }
    }

    const binding = texture(512, 768, (ctx, w, h) => {
        const field = ctx.createRadialGradient(243, 363, 18, 256, 384, 460);
        field.addColorStop(0, '#713323');
        field.addColorStop(.78, '#461811');
        field.addColorStop(1, '#925139');
        ctx.fillStyle = field;
        ctx.fillRect(0, 0, w, h);
        mottling(ctx, w, h);
        ctx.strokeStyle = ctx.fillStyle = '#d7a45c';
        ctx.shadowColor = '#230b04';
        ctx.shadowOffsetY = 3;
        ctx.lineWidth = 3;
        for (const d of [16, 23, 49, 55, 79]) {
            ctx.strokeRect(d, d, w - d * 2, h - d * 2);
        }
        ctx.setLineDash([3, 8]);
        ctx.lineWidth = 9;
        ctx.strokeRect(36, 36, 440, 696);
        ctx.setLineDash([]);
        ctx.translate(256, 384);
        ctx.textAlign = 'center';
        ctx.font = 'bold 31px Georgia, serif';
        ctx.fillText('L I B E R', 0, -235);
        ctx.fillText('S C A C O R V M', 0, 252);
        ctx.lineWidth = 3;
        for (let i = 0; i < 12; i++) {
            ctx.rotate(tau / 12);
            ctx.beginPath();
            ctx.moveTo(0, -52);
            ctx.bezierCurveTo(-86, -118, -11, -124, 0, -171);
            ctx.bezierCurveTo(11, -124, 86, -118, 0, -52);
            ctx.stroke();
            ctx.beginPath();
            ctx.ellipse(0, -119, 6, 16, 0, 0, tau);
            ctx.fill();
        }
        for (const r of [66, 81, 154, 176]) {
            ctx.beginPath();
            ctx.arc(0, 0, r, 0, tau);
            ctx.stroke();
        }
    });
    mesh(new THREE.PlaneGeometry(1.87, 2.824).rotateX(-PI / 2).translate(.054, .51, 0).applyMatrix4(frame),
        new THREE.MeshStandardMaterial({ map: binding, bumpMap: binding, bumpScale: .012, roughness: .54 }));
    add(turned([[0, 0], [.252, 0], [.232, .027], [.21, .037], [0, .037]]), metal, bronze, .054, .509);
    rosette(.054, .55, 0, .216, gilt, metal);
    bead(.054, .575, 0, .065, .045, 0x7e161a, polished);

    const corner = new THREE.Shape();
    corner.moveTo(0, 0);
    corner.lineTo(.416, 0);
    corner.lineTo(.41, .074);
    corner.quadraticCurveTo(.23, .062, .196, .196);
    corner.quadraticCurveTo(.062, .23, .074, .41);
    corner.lineTo(0, .416);
    for (let i = 0; i < 4; i++) {
        const x = i < 2 ? 1 : -1, z = i === 1 || i === 2 ? 1 : -1;
        const cap = new THREE.ExtrudeGeometry(corner, {
            depth: .018, bevelSize: .008, bevelThickness: .009, bevelSegments: 2
        }).rotateX(-PI / 2).rotateY(-i * PI / 2);
        add(cap, metal, 0xb47c3f, -x * 1.014, .51, -z * 1.433);
        for (const [u, v] of [[.092, .092], [.338, .038], [.038, .338]]) {
            bead(x * (u - 1.014), .54, z * (v - 1.433), u === .092 ? .044 : .023, .021, gilt);
        }
    }
    for (const z of [-.71, .71]) {
        add(slab(.3, .145, .036, .009), metal, bronze, .894, .509, z);
        bead(.82, .544, z, .034, .018, gilt);
        add(new THREE.BoxGeometry(.036, .46, .12), metal, bronze, 1.036, .3, z);
        add(new THREE.CylinderGeometry(.043, .043, .175, 12).rotateX(PI / 2), metal, gilt, 1.042, .415, z);
    }

    place(-6.06, .75, -.17);
    const parchment = texture(512, 640, (ctx, w, h) => {
        const vellum = ctx.createRadialGradient(240, 310, 85, 256, 320, 390);
        vellum.addColorStop(0, '#e1c596');
        vellum.addColorStop(.76, '#d2ae77');
        vellum.addColorStop(1, '#995a29');
        ctx.fillStyle = vellum;
        ctx.fillRect(0, 0, w, h);
        mottling(ctx, w, h);
        ctx.strokeStyle = '#8a422780';
        ctx.strokeRect(32, 50, 448, 535);
        ctx.fillStyle = '#862319';
        ctx.font = 'bold 28px Georgia, serif';
        ctx.textAlign = 'center';
        ctx.fillText('✧   De ludo scacorum   ✧', 256, 98);
        ctx.fillStyle = '#354544';
        ctx.fillRect(58, 129, 76, 80);
        ctx.strokeStyle = '#ddb466';
        ctx.lineWidth = 3;
        ctx.strokeRect(62, 133, 68, 72);
        ctx.fillStyle = '#edbd66';
        ctx.font = 'bold 76px Georgia, serif';
        ctx.fillText('R', 95, 195);
        ctx.textAlign = 'left';
        ctx.font = 'italic 25px "Palatino Linotype", Georgia, serif';
        const lines = [
            'ex unus est in medio exercitus,', 'cuius salus cura omnium est.',
            'Regina iuxta regem stat. Equites', 'per agros saliunt, turres in angulis',
            'manent. Pedites ante omnes in', 'aciem procedunt. Qui ludere cupit,',
            'prius consilium capiat et adversarii', 'mentem diligenter consideret.',
            'De arte et prudentia', 'Non semper vincit qui primus ferit.',
            'Saepe quiete paratur victoria.'
        ];
        for (let i = 0; i < lines.length; i++) {
            ctx.fillStyle = i === 8 ? '#922d1c' : '#3d2418';
            ctx.fillText(lines[i], i < 2 ? 145 : 56, 158 + i * 30 + random() * 2, i < 2 ? 309 : 396);
        }
        ctx.font = 'italic 34px "Segoe Script", cursive';
        ctx.fillText('✠  Matthæus', 73, 535, 206);
        ctx.beginPath();
        ctx.moveTo(68, 551);
        ctx.bezierCurveTo(355, 507, 209, 581, 140, 545);
        ctx.strokeStyle = '#54331f';
        ctx.lineWidth = 2;
        ctx.stroke();
    });
    const sheet = new THREE.PlaneGeometry(2, 2.52, 24, 40).rotateX(-PI / 2);
    const paper = sheet.attributes.position;
    for (let i = 0; i < paper.count; i++) {
        const x = paper.getX(i), z = paper.getZ(i);
        const curl = Math.pow(Math.abs(z) / 1.26, 10);
        const height = .012 + .004 * sin(x * 8 + z) + .005 * cos(z * 6) + curl * (.126 + .06 * sin(x * 3 + z));
        paper.setXYZ(i, x + .018 * x ** 9 * random(), height, z * (1 - .051 * curl) + .018 * random() * curl);
    }
    sheet.computeVertexNormals();
    mesh(sheet.applyMatrix4(frame), new THREE.MeshStandardMaterial({
        map: parchment, side: THREE.DoubleSide, roughness: .91, bumpMap: parchment, bumpScale: .007
    }));

    for (const sign of [-1, 1]) {
        add(new THREE.BoxGeometry(.095, .009, .475).rotateY(.3 * sign).rotateX(-.048),
            matte, 0x7e1820, .555 + .08 * sign, .029, .91);
    }
    const seal = turned([[0, .02], [.193, .02], [.21, .043], [.203, .076], [.18, .091],
        [.152, .084], [.144, .067], [0, .067]], 48);
    const edge = seal.attributes.position;
    for (let i = 0; i < edge.count; i++) {
        const a = Math.atan2(edge.getX(i), edge.getZ(i));
        const swell = 1 + .061 * sin(5 * a) + .048 * cos(7 * a);
        edge.setXYZ(i, edge.getX(i) * swell, edge.getY(i), edge.getZ(i) * swell);
    }
    seal.computeVertexNormals();
    add(seal, polished, 0x941719, .555, 0, .72);
    rosette(.555, .069, .72, .127, 0xc42e1e, polished);

    // Curve the vanes up from the shaft and sweep the individual barbs toward the tip.
    const shaft = t => [.24 - 1.72 * t + .22 * t * t, .034 + .36 * t ** 3, .87 - 1.96 * t];
    const quill = [];
    for (let i = 0; i <= 12; i++) quill.push(shaft(i / 12));
    wire(quill, .018, 0xe2c78e, matte);
    wire([shaft(.01), shaft(-.025), shaft(-.052)], .012, 0x30211b, matte);
    const feather = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: .48, side: THREE.DoubleSide });
    for (const side of [-1, 1]) {
        const vane = new THREE.PlaneGeometry(1, 1, 4, 160);
        const points = vane.attributes.position;
        const colors = [];
        for (let i = 0; i <= 160; i++) {
            const u = i / 160;
            const t = .27 + .73 * u;
            const [x, y, z] = shaft(t);
            const split = random() < .05 ? .67 : 1;
            const width = (side === 1 ? .236 : .176) * Math.pow(sin(PI * u), .62);
            const stripe = .72 + .21 * cos(u * 46) + .24 * random();
            for (let j = 0; j <= 4; j++) {
                const v = j / 4;
                const d = side * v * width * (j === 4 ? split * (.94 + random() * .1) : 1);
                const sweep = v * width * (.68 + .6 * u);
                points.setXYZ(i * 5 + j, x + d * .84 - sweep * .55, y + width * (.32 * v - .29 * v * v) + d * .1,
                    z - d * .55 - sweep * .84);
                const shade = new THREE.Color(j === 4 ? 0x97774d : side === 1 ? 0x376063 : 0x223b43);
                shade.multiplyScalar(stripe * (j === 0 ? .44 : 1));
                colors.push(shade.r, shade.g, shade.b);
            }
        }
        vane.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
        vane.computeVertexNormals();
        add(vane, feather, 0);
    }

    for (const [material, batch] of batches) {
        const geometry = new THREE.BufferGeometry();
        geometry.setAttribute('position', new THREE.Float32BufferAttribute(batch.positions, 3));
        geometry.setAttribute('normal', new THREE.Float32BufferAttribute(batch.normals, 3));
        geometry.setAttribute('color', new THREE.Float32BufferAttribute(batch.colors, 3));
        if (material.map) geometry.setAttribute('uv', new THREE.Float32BufferAttribute(batch.uvs, 2));
        geometry.setIndex(batch.indices);
        mesh(geometry, material);
    }
    return group;
}
