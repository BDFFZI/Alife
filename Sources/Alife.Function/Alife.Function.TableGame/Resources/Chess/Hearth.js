function createHearth(THREE) {
    const group = new THREE.Group();
    group.position.set(0, -11, -20);
    const { PI, sin, cos } = Math;
    const tau = 2 * PI;
    let seed = 7919;
    function random() {
        seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
        return seed / 4294967296;
    }

    // Multiscale aggregate for the cut limestone, projected in masonry coordinates.
    const grain = document.createElement('canvas');
    grain.width = grain.height = 256;
    const noise = grain.getContext('2d');
    const pixels = noise.createImageData(256, 256);
    for (let i = 0; i < pixels.data.length; i += 4) {
        pixels.data[i] = pixels.data[i + 1] = pixels.data[i + 2] = 255 * random();
        pixels.data[i + 3] = 255;
    }
    noise.putImageData(pixels, 0, 0);
    const stone = document.createElement('canvas');
    stone.width = stone.height = 512;
    const ctx = stone.getContext('2d');
    ctx.fillStyle = '#dadada';
    ctx.fillRect(0, 0, 512, 512);
    for (const size of [6, 16, 40, 90, 256]) {
        ctx.globalAlpha = size === 256 ? .22 : .14;
        ctx.drawImage(grain, 0, 0, size, size, 0, 0, 512, 512);
    }
    ctx.globalAlpha = .27;
    ctx.fillStyle = '#3a332b';
    for (let i = 0; i < 2500; i++) ctx.fillRect(random() * 512, random() * 512, random() * 3, 1);
    const grit = new THREE.CanvasTexture(stone);
    grit.wrapS = grit.wrapT = THREE.MirroredRepeatWrapping;

    const limestone = new THREE.MeshStandardMaterial({
        vertexColors: true, map: grit, bumpMap: grit, bumpScale: .042, roughness: .91
    });
    const inlay = new THREE.MeshStandardMaterial({ vertexColors: true, metalness: .24, roughness: .49 });
    const metal = new THREE.MeshStandardMaterial({ vertexColors: true, metalness: .83, roughness: .34 });
    const char = new THREE.MeshStandardMaterial({
        vertexColors: true, roughness: .96, bumpMap: grit, bumpScale: .071, map: grit
    });
    const ashlar = 0xc5b197, trim = 0xe0c7a0, shade = 0x837365;
    const gold = 0xe1ad55, brass = 0x96602c, iron = 0x382f2b, steel = 0xc0c6c9;
    const crimson = 0x821820, azure = 0x19384b;
    const frame = new THREE.Matrix4();
    const batches = new Map();

    // Transform each piece only once; the renderer receives one mesh per surface.
    function put(geometry, material, tint, x, y, z, angle = 0) {
        if (!batches.has(material)) batches.set(material, { positions: [], colors: [], normals: [], uvs: [], indices: [] });
        const { positions, colors, normals, uvs, indices } = batches.get(material);
        const start = positions.length / 3;
        const color = new THREE.Color(tint);
        geometry.applyMatrix4(new THREE.Matrix4().makeRotationZ(angle).setPosition(x, y, z).premultiply(frame));
        const { position, normal, uv } = geometry.attributes;
        const brightness = material === limestone ? .79 + .29 * random() : 1;
        for (let i = 0; i < position.count; i++) {
            const px = position.getX(i), py = position.getY(i), pz = position.getZ(i);
            const nx = normal.getX(i), ny = normal.getY(i), nz = normal.getZ(i);
            positions.push(px, py, pz);
            normals.push(nx, ny, nz);
            let light = brightness;
            if (material === limestone) {
                const sooting = Math.max(0, 1 - (px / 4.6) ** 2 - ((py - 3.8) / 3.9) ** 2);
                light *= (1 - sooting * .84) * (.95 + .1 * random());
                uvs.push((px + pz * .78) / 3.4, (py + pz * .56) / 3.4);
            } else if (material === char) {
                uvs.push(uv.getX(i) * 2.6, uv.getY(i) * .52);
                light *= .57 + .75 * random();
            }
            colors.push(color.r * light, color.g * light, color.b * light);
        }
        if (geometry.index) {
            for (const index of geometry.index.array) indices.push(start + index);
        } else {
            for (let i = 0; i < position.count; i++) indices.push(start + i);
        }
    }

    function relief(points, depth, bevel) {
        const shape = new THREE.Shape(points.map(([x, y]) => new THREE.Vector2(x, y)));
        return new THREE.ExtrudeGeometry(shape, {
            depth: depth - 2 * bevel, bevelEnabled: bevel > 0, bevelSize: bevel,
            bevelThickness: bevel, bevelSegments: 1
        }).translate(0, 0, bevel - depth / 2);
    }

    function block(x, y, z, width, height, depth, color, bevel = .045, material = limestone) {
        const w = width / 2 - bevel, h = height / 2 - bevel;
        const geometry = bevel ? relief([[-w, -h], [w, -h], [w, h], [-w, h]], depth, bevel)
            : new THREE.BoxGeometry(width, height, depth);
        put(geometry, material, color, x, y, z);
    }

    function turned(x, y, z, profile, color, material = metal, sides = 16) {
        put(new THREE.LatheGeometry(profile.map(([r, h]) => new THREE.Vector2(r, h)), sides), material, color, x, y, z);
    }

    function stud(x, y, z, radius, color, material = metal) {
        put(new THREE.IcosahedronGeometry(radius, 0), material, color, x, y, z);
    }

    function rod(points, radius, color, segments = 14) {
        const curve = new THREE.CatmullRomCurve3(points.map(p => new THREE.Vector3(...p)));
        put(new THREE.TubeGeometry(curve, segments, radius, 6), metal, color, 0, 0, 0);
    }

    // Recessed firebox, projecting flags and alternating courses of firebrick.
    block(0, .135, 2.5, 13.18, .27, 4.98, shade, .065);
    for (let i = -2; i <= 2; i++) block(2.54 * i, .38, 2.4, 2.526, .23, 4.77, ashlar);
    block(0, 3.94, .19, 8.7, 7, .36, 0x38312c, 0);
    for (let row = 0; row < 9; row++) {
        const count = 5 + row % 2;
        for (let i = 0; i < count; i++) {
            const w = 8.16 / count;
            block((i - (count - 1) / 2) * w, .88 + row * .768, .44, w - .023, .745,
                .23 + .08 * random(), 0x806352, .032);
        }
    }
    for (const side of [-1, 1]) {
        block(side * 4.96, 2.47, 1.64, 1.89, 3.96, 3.24, shade, 0);
        for (let row = 0; row < 5; row++) {
            block(side * 4.96, .883 + .79 * row, 1.76, 2.04, .783, 3.45 + .07 * random(), ashlar);
        }
        block(side * 5.08, .73, 2.04, 2.34, .48, 4.04, shade);
        block(side * 5.08, 1.065, 2.04, 2.24, .19, 4.04, trim);
        block(side * 5.08, 1.36, 3.49, 1.64, .41, 1.15, ashlar);
        for (const offset of [-.43, .43]) {
            const x = side * (5.08 + offset);
            turned(x, 1.54, 3.68, [[0, 0], [.428, 0], [.43, .12], [.39, .17], [.31, .21],
                [.34, .31], [.274, .36], [.267, 2.02], [.313, 2.11], [.294, 2.19],
                [.428, 2.39], [.43, 2.49], [0, 2.49]], trim, limestone, 12);
            for (const y of [1.89, 3.59]) {
                turned(x, y, 3.68, [[.26, -.055], [.323, -.039], [.33, .026], [.26, .066]], brass);
            }
        }
        block(side * 5.03, 4.14, 2.06, 2.28, .255, 4.08, trim);
        block(side * 5.03, 4.345, 2.1, 2.39, .156, 4.16, ashlar, .034);
    }

    // Each voussoir runs through to the back, including the underside of the arch.
    const spring = 4.42;
    function arch(angle, band) {
        return [(3.94 + band) * cos(angle), spring + (2.03 + band) * sin(angle)];
    }
    for (let i = 0; i < 17; i++) {
        const a = PI * i / 17 + .008, b = PI * (i + 1) / 17 - .008;
        const key = i === 8;
        const voussoir = [arch(a, .035), arch(b, .035), arch(b, 1.04), arch(a, 1.04)];
        put(relief(voussoir, key ? 4.14 : 3.76 + .075 * random(), .024), limestone, key ? trim : ashlar, 0, 0, 2.115);
        put(relief([arch(a, -.046), arch(b, -.046), arch(b, .123), arch(a, .123)], .235, .023),
            limestone, trim, 0, 0, 3.993);
        put(relief([arch(a, .865), arch(b, .865), arch(b, .994), arch(a, .994)], .156, .016),
            limestone, trim, 0, 0, 4.023);
        if (!key) {
            const [x, y] = arch((a + b) / 2, .495);
            put(new THREE.OctahedronGeometry(.148).scale(1, 1, .47), metal, brass, x, y, 4.005);
        }
    }
    for (const side of [-1, 1]) {
        const fill = [[side * 5.996, spring], [side * 5.996, 7.57], [0, 7.57]];
        for (let i = 0; i <= 16; i++) {
            const [x, y] = arch((16 - i) * PI / 32, 1.048);
            fill.push([x * side, y]);
        }
        put(relief(fill, 3.577, 0), limestone, shade, 0, 0, 1.81);
        for (let row = 0; row < 4; row++) {
            const y = spring + row * .785;
            const edge = v => 5.03 * Math.sqrt(Math.max(0, 1 - ((v - spring) / 3.16) ** 2));
            const points = [[side * 5.97, y + .04], [side * 5.97, y + .736]];
            for (let k = 4; k >= 0; k--) {
                const h = y + .04 + .174 * k;
                points.push([side * edge(h), h]);
            }
            put(relief(points, .28, .024), limestone, ashlar, 0, 0, 3.69);
        }
    }
    put(relief([[-.315, .6], [.315, .6], [.226, -.43], [0, -.64], [-.226, -.43]], .3, .038),
        limestone, trim, 0, 6.92, 4.2);
    put(new THREE.OctahedronGeometry(.2).scale(1, 1.76, .8), metal, brass, 0, 6.92, 4.35);

    // Cornice and raked chimney breast.
    block(0, 7.67, 2.05, 12.39, .227, 4.06, shade);
    block(0, 7.92, 1.97, 12.23, .322, 3.91, ashlar);
    for (let i = -12; i <= 12; i++) block(.493 * i, 7.94, 4.027, .269, .354, .405, trim, .023);
    block(0, 8.19, 2.145, 12.785, .226, 4.265, trim);
    block(0, 8.427, 2.22, 13.14, .314, 4.42, 0x4f2919, .06, inlay);
    block(0, 8.566, 4.421, 13.02, .065, .064, brass, .013, metal);
    for (let row = 0; row < 8; row++) {
        const y = 8.59 + row;
        const count = 5 + row % 2;
        block(0, y + .5, .62, 11.12 - .646 * row, 1.016, 1.21, 0x514436, 0);
        for (let i = 0; i < count; i++) {
            const masonry = relief([[-.985, -.456], [.985, -.456], [.985, .456], [-.985, .456]], 1.98, .029);
            const vertices = masonry.attributes.position;
            for (let j = 0; j < vertices.count; j++) {
                const h = vertices.getY(j) + .5 + row;
                const z = (1 + vertices.getZ(j)) * .5;
                const x = (i + .5 + vertices.getX(j) * .477) / count * 2 - 1;
                vertices.setXYZ(j, x * (5.914 - .323 * h), y + h - row, .025 + z * (3.44 - .248 * h));
            }
            masonry.computeVertexNormals();
            put(masonry, limestone, ashlar, 0, 0, 0);
        }
    }
    block(0, 16.722, .9, 7.01, .276, 1.77, shade);
    block(0, 16.916, .964, 7.356, .166, 1.897, trim, .034);

    // Mount the swords and the heraldry parallel to the sloping stone face.
    const mount = new THREE.Matrix4().makeRotationX(-Math.atan(.248)).setPosition(0, 12.55, 2.53);
    const sides = [-1, 1];
    for (const side of sides) {
        frame.copy(mount).multiply(new THREE.Matrix4().makeRotationZ(side * .874));
        const z = side === 1 ? .125 : .291;
        for (const edge of sides) {
            put(relief([[0, -4.97], [edge * .182, -4.115], [edge * .212, 3.04], [0, 3.04]], .084, .012),
                metal, edge === 1 ? steel : 0x777e85, 0, 0, z);
        }
        block(0, -.48, z + .051, .05, 7.04, .025, 0x4b5055, .008, metal);
        rod([[-1.01, 2.76, z], [-.85, 2.885, z], [-.45, 3.01, z], [0, 3.06, z],
            [.45, 3.01, z], [.85, 2.885, z], [1.01, 2.76, z]], .09, gold);
        for (const dir of sides) stud(1.015 * dir, 2.76, z, .153, brass);
        turned(0, 3, z, [[.177, 0], [.177, .19], [.117, .255], [.103, 1.309], [.145, 1.356], [.14, 1.423]],
            0x532819, inlay, 10);
        for (let j = 0; j <= 7; j++) {
            put(new THREE.TorusGeometry(.124, .021, 4, 10).rotateX(1.39), metal, brass, 0, 3.23 + .16 * j, z);
        }
        turned(0, 4.391, z, [[.115, 0], [.169, .057], [.238, .243], [.196, .4], [0, .489]], gold, metal, 8);
        stud(0, 4.641, z + .192, .097, crimson, inlay);
    }
    frame.copy(mount);
    block(0, 2.625, .217, 1.956, .207, .492, iron, .036, metal);
    for (const side of sides) block(side * 1.434, 0, .174, .46, .456, .446, iron, .036, metal);
    const shield = [[0, 2.36], [1.43, 2.095], [2.291, 2.194], [2.269, .55],
        [2.183, -.265], [1.917, -.986], [1.46, -1.657], [.859, -2.19], [0, -2.78]];
    shield.push(...shield.slice(1, -1).reverse().map(([x, y]) => [-x, y]));
    function escutcheon(scale, depth, z, color, material) {
        put(relief(shield.map(([x, y]) => [x * scale, y * scale]), depth, .046), material, color, 0, 0, z);
    }
    escutcheon(1, .315, .534, brass, metal);
    escutcheon(.966, .147, .694, gold, metal);
    escutcheon(.908, .152, .756, iron, metal);
    escutcheon(.876, .129, .807, crimson, inlay);
    for (const side of sides) {
        const field = side === 1
            ? [[.07, .086], [1.986, .086], [2.005, 1.897], [1.23, 1.829], [.07, 2.03]]
            : [[-.07, -.086], [-1.968, -.086], [-1.884, -.236], [-1.656, -.858],
                [-1.25, -1.435], [-.745, -1.901], [-.07, -2.363]];
        put(relief(field, .052, .01), inlay, azure, 0, 0, .866);
        for (const [x, y] of shield.slice(1, 8)) stud(side * x * .944, y * .944, .781, .067, gold);
    }
    block(0, -.174, .91, .145, 4.463, .067, gold, .021, metal);
    block(0, 0, .911, 3.969, .153, .068, gold, .021, metal);

    function lily(x, y, size) {
        const petals = [[0, 1.01], [.24, .629], [.243, .474], [.114, .13], [.112, -.135],
            [.254, .151], [.446, .282], [.631, .256], [.734, .08], [.647, -.14],
            [.512, -.236], [.532, -.076], [.434, -.008], [.285, -.107], [.151, -.326],
            [.228, -.51], [.394, -.569], [.28, -.655], [.132, -.592], [0, -.855]];
        petals.push(...petals.slice(1, -1).reverse().map(([u, v]) => [-u, v]));
        put(relief(petals.map(([u, v]) => [u * size, v * size]), .106, .018), metal, gold, x, y, .966);
        block(x, y - .311 * size, 1.023, .616 * size, .158 * size, .1, brass, .018, metal);
    }
    for (const side of sides) {
        lily(side * 1.031, .939, .805);
        lily(side * .861, -.851, .623);
    }
    put(new THREE.OctahedronGeometry(.324).scale(1, 1.25, .59), metal, gold, 0, 0, 1);
    put(new THREE.OctahedronGeometry(.191).scale(1, 1.24, .6), inlay, crimson, 0, 0, 1.123);

    const crown = [[-1.313, 2.511], [-1.59, 3.315], [-.923, 2.89], [-.719, 3.489],
        [-.436, 2.989], [0, 3.695], [.436, 2.989], [.719, 3.489], [.923, 2.89],
        [1.59, 3.315], [1.313, 2.511]];
    put(relief(crown, .189, .044), metal, gold, 0, 0, .537);
    for (const i of [1, 3, 5, 7, 9]) stud(...crown[i], .575, .12, gold);
    block(0, 2.59, .677, 2.785, .232, .17, brass, .04, metal);
    for (let i = -2; i <= 2; i++) stud(.547 * i, 2.59, .767, .103, i % 2 ? gold : crimson, inlay);
    frame.identity();

    // Caged wall lamps with forged brackets and open ribs.
    for (const side of sides) {
        const x = side * 5.647;
        block(x, 12.59, .127, .53, 2.26, .23, iron, .07, metal);
        for (const y of [11.73, 13.45]) stud(x, y, .255, .102, brass);
        rod([[x, 13.164, .172], [x, 13.56, .979], [x, 13.65, 1.909], [x, 13.311, 2.173]], .083, iron);
        rod([[x, 12.218, .162], [x, 12.465, .715], [x, 13.289, 1.053], [x, 13.667, 1.706]], .064, brass);
        put(new THREE.TorusGeometry(.18, .046, 6, 14).rotateY(.96), metal, brass, x, 13.143, 2.162);
        turned(x, 12, 2.162, [[0, .585], [.594, .585], [.607, .66], [.449, .713],
            [.152, .911], [.128, 1.029], [0, 1.077]], brass, metal, 8);
        turned(x, 12, 2.162, [[0, -1.346], [.137, -1.173], [.098, -1.028],
            [.423, -.876], [.452, -.766], [.335, -.719], [0, -.719]], brass, metal, 8);
        for (let i = 0; i < 8; i++) {
            const a = tau * i / 8;
            const rib = [[.393, -.813], [.443, -.344], [.346, .209], [.533, .622]];
            rod(rib.map(([r, dy]) => [x + sin(a) * r, 12 + dy, 2.162 + cos(a) * r]), .033, iron, 8);
            stud(x + .474 * sin(a), 12.693, 2.162 + .474 * cos(a), .064, gold);
        }
        turned(x, 11.249, 2.162, [[.191, 0], [.17, .48], [0, .473]], 0xf1c67b, inlay);
    }

    // The andirons support two layers of split, charred wood.
    const embers = new THREE.MeshStandardMaterial({
        color: 0x712310, roughness: .94, emissive: 0xff4305, emissiveIntensity: 1.28
    });
    for (let i = 0; i < 112; i++) {
        const a = i * 2.4, r = Math.sqrt(random());
        const x = 3.29 * r * cos(a), z = 2.69 + 1.47 * r * sin(a);
        const size = .09 + .222 * random();
        const coal = new THREE.DodecahedronGeometry(size).scale(1.176, .707, 1).rotateY(a);
        put(coal, char, 0x48332a, x, .532 + size * .22, z, a);
        if (i % 3 !== 0) put(new THREE.OctahedronGeometry(size * .667).scale(1, .412, .62),
            embers, 0xffffff, x, .525 + .797 * size, z + .034, a);
    }
    for (const side of sides) {
        const x = side * 2.16;
        rod([[x, .536, 1.41], [x, .941, 1.425], [x, 1, 2.568],
            [x, .983, 3.847], [x, .565, 4.172]], .104, iron);
        turned(x, .495, 3.886, [[.288, 0], [.289, .134], [.118, .221], [.102, .428],
            [.171, .56], [.131, .743], [.087, 1.497], [.214, 1.612], [.179, 1.693], [0, 1.71]], iron);
        turned(x, 2.126, 3.886, [[.117, 0], [.164, .102], [.234, .205], [.203, .339],
            [.074, .473], [0, .611]], brass, metal, 8);
        for (const d of sides) {
            rod([[x, 1.48, 3.9], [x + .368 * d, 1.223, 3.9], [x + .478 * d, 1.493, 3.9],
                [x + .317 * d, 1.556, 3.9]], .047, iron);
        }
    }
    for (let i = 0; i < 6; i++) {
        const radius = .295 + .104 * random();
        const length = 5.321 + random() * .733;
        const log = new THREE.CylinderGeometry(radius, radius * .87, length, 12, 9);
        const bark = log.attributes.position;
        for (let j = 0; j < bark.count; j++) {
            const a = Math.atan2(bark.getZ(j), bark.getX(j));
            const r = 1 + .106 * sin(5 * a + i) + .051 * cos(4 * bark.getY(j) + a);
            bark.setXYZ(j, bark.getX(j) * r, bark.getY(j), bark.getZ(j) * r);
        }
        log.computeVertexNormals();
        const x = (random() - .5) * .657, y = i < 3 ? 1.341 : 1.913 + .075 * (i - 3);
        const z = i < 3 ? 1.83 + i * .718 : 1.967 + (i - 3) * .67;
        frame.makeRotationY(i < 3 ? .056 : -.174).setPosition(x, y, z);
        frame.multiply(new THREE.Matrix4().makeRotationZ(i < 3 ? 0 : .065 * (i - 4)));
        put(log, char, i % 2 ? 0x49322a : 0x302522, 0, 0, 0, PI / 2);
        for (let j = 0; j < 12; j++) {
            const a = random() * PI;
            const line = new THREE.OctahedronGeometry(1).scale(.125 + random() * .364, .022, .058);
            put(line, embers, 0xffffff, (random() - .5) * (length - 1), radius * cos(a), radius * sin(a), .074 * sin(j));
        }
    }
    frame.identity();

    for (const [material, batch] of batches) {
        const geometry = new THREE.BufferGeometry();
        geometry.setAttribute('position', new THREE.Float32BufferAttribute(batch.positions, 3));
        geometry.setAttribute('normal', new THREE.Float32BufferAttribute(batch.normals, 3));
        geometry.setAttribute('color', new THREE.Float32BufferAttribute(batch.colors, 3));
        if (batch.uvs.length) geometry.setAttribute('uv', new THREE.Float32BufferAttribute(batch.uvs, 2));
        geometry.setIndex(batch.indices);
        const mesh = new THREE.Mesh(geometry, material);
        mesh.castShadow = material !== embers;
        mesh.receiveShadow = true;
        group.add(mesh);
    }

    // Closed radial meshes. Each ring follows a travelling wave, keeping the root fixed.
    const positions = [], origins = [], levels = [], indices = [];
    function tongue(x, y, z, width, height, spark = false) {
        const phase = random() * tau;
        const first = positions.length / 3;
        const rings = spark ? 2 : 16;
        const sides = spark ? 4 : 11;
        for (let row = 0; row <= rings; row++) {
            const h = row / rings;
            const r = width * Math.pow(sin(PI * h), .354) * (1 - .976 * h);
            for (let i = 0; i < sides; i++) {
                const angle = tau * i / sides;
                positions.push(cos(angle) * r, h * height, sin(angle) * r);
                origins.push(x, y, z, spark ? -phase - 1 : phase);
                levels.push(h);
                if (row === rings) continue;
                const a = first + row * sides + i, b = first + row * sides + (i + 1) % sides;
                indices.push(a, a + sides, b, b, a + sides, b + sides);
            }
        }
    }
    for (const side of sides) tongue(5.647 * side, 11.695, 2.162, .194, .709);
    for (let row = 0; row < 3; row++) {
        for (let i = -4; i <= 4; i++) {
            const x = i * .614 + (random() - .5) * .401;
            const y = row === 2 ? .532 : 1.48;
            const height = (.41 + .59 * random()) * (1 - .064 * Math.abs(i)) * [4.36, 3.54, 2.44][row];
            tongue(x, y, 1.769 + row * .86 + .263 * random(), Math.min(height * .323, .42 + .5 * random()), height);
        }
    }
    for (let i = 0; i < 39; i++) {
        tongue(4.2 * random() - 2.1, 1.783, 2.134 + random() * 1.3, .014 + .016 * random(), .081 + .154 * random(), true);
    }
    const fire = new THREE.BufferGeometry();
    fire.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
    fire.setAttribute('origin', new THREE.Float32BufferAttribute(origins, 4));
    fire.setAttribute('level', new THREE.Float32BufferAttribute(levels, 1));
    fire.setIndex(indices);
    fire.boundingSphere = new THREE.Sphere(new THREE.Vector3(0, 6.64, 2.4), 8.9);
    const shader = new THREE.ShaderMaterial({
        uniforms: { seconds: { value: 0 } },
        transparent: true, depthWrite: false, blending: THREE.AdditiveBlending,
        vertexShader: `
            attribute vec4 origin;
            attribute float level;
            uniform float seconds;
            varying vec3 vLocal;
            varying float vHeat;
            varying float vSeed;
            void main() {
                vec3 p = position;
                float seed = origin.w;
                float t = seconds;
                vSeed = seed;
                vLocal = position;
                if (seed < 0.) {
                    float age = fract(t * (.34 - .054 * seed) + seed * 3.);
                    p.y += 3.96 * age;
                    p.xz += age * vec2(.56 * sin(6. * age + seed), .35 * cos(seed + age * 5.));
                    vHeat = 1. - age;
                } else {
                    float h = position.y;
                    float sway = h * (.103 + .16 * level);
                    float a = h * 3.1 - t * 4.2 + seed;
                    p.xz *= 1. + .21 * sin(a * 1.64 + seed) + .13 * cos(2.3 * a + position.x * 8.);
                    p.x += sway * (.55 * sin(a) + .21 * cos(a * 1.74 + seed));
                    p.z += sway * .47 * sin(a * 1.23);
                    p.y *= .95 + .143 * sin(4.32 * t + seed) + .098 * sin(7.51 * t + seed * 3.);
                    vHeat = 1. - level;
                }
                gl_Position = projectionMatrix * modelViewMatrix * vec4(origin.xyz + p, 1.);
            }`,
        fragmentShader: `
            uniform float seconds;
            varying vec3 vLocal;
            varying float vHeat;
            varying float vSeed;
            float hash(vec3 p) {
                p = fract(p * .1031);
                p += dot(p, p.zyx + 31.32);
                return fract((p.x + p.y) * p.z);
            }
            float noise3(vec3 p) {
                vec3 i = floor(p), f = fract(p);
                f = f * f * (3. - 2. * f);
                vec3 d = vec3(1., 0., 0.);
                return mix(mix(mix(hash(i), hash(i+d.xyy), f.x),
                               mix(hash(i+d.yxy), hash(i+d.xxy), f.x), f.y),
                           mix(mix(hash(i+d.yyx), hash(i+d.xyx), f.x),
                               mix(hash(i+d.yxx), hash(i+1.), f.x), f.y), f.z);
            }
            void main() {
                if (vSeed < 0.) {
                    gl_FragColor = vec4(3., .78, .073, vHeat);
                } else {
                    vec3 q = vLocal * vec3(4.7, 2.3, 4.7) + vec3(vSeed, -seconds * 3.8, 0.);
                    float flow = .68 * noise3(q) + .32 * noise3(2.31 * q + seconds);
                    float heat = clamp(.23 + .69 * vHeat + 1.19 * (flow - .5), 0., 1.);
                    vec3 color = mix(vec3(.82, .019, .001), vec3(1.3, .328, .009), smoothstep(.2, .82, heat));
                    color = mix(color, vec3(1.5, .954, .19), smoothstep(.8, 1., heat));
                    float opacity = smoothstep(.06, .67, heat) * smoothstep(0., .12, vHeat);
                    gl_FragColor = vec4(color, .66 * opacity);
                }
                #include <colorspace_fragment>
            }`
    });
    group.add(new THREE.Mesh(fire, shader));
    const glow = new THREE.PointLight(0xff802d, 54, 13, 2);
    glow.position.set(0, 3.16, 3.64);
    group.add(glow);
    group.userData.update = time => {
        shader.uniforms.seconds.value = time;
        const flicker = .115 * sin(5.31 * time) + .068 * sin(11.87 * time) + .036 * cos(17.49 * time);
        glow.intensity = 54 * (1 + flicker);
        embers.emissiveIntensity = 1.26 + flicker;
    };
    return group;
}
