function createFurniture(THREE) {
    const group = new THREE.Group();
    const { abs, min, max, sin, cos, PI } = Math;
    const ends = [-1, 1];
    let seed = 7941;
    function random() {
        seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
        return seed / 4294967296;
    }

    function texture(data, width, height) {
        const map = new THREE.DataTexture(data, width, height);
        map.colorSpace = THREE.SRGBColorSpace;
        map.generateMipmaps = true;
        map.minFilter = THREE.LinearMipmapLinearFilter;
        map.magFilter = THREE.LinearFilter;
        map.anisotropy = 4;
        map.needsUpdate = true;
        return map;
    }

    // Quarter-repeat wool pattern. The octagons and hooked stars follow the warp and weft.
    function kilim() {
        const ink = 0x211d29, blue = 0x20354a, lake = 0x41706a, ruby = 0x862c29;
        const wine = 0x561d25, madder = 0xb24930, straw = 0xc48a47, flax = 0xe3c28c;
        const fold = (x, period) => abs(x - Math.round(x / period) * period);
        function flower(x, y, field, petal) {
            const a = max(x, y), b = min(x, y);
            const octagon = a + .414 * b;
            const star = min(a, (a + b) * .707);
            if (octagon < .105) return flax;
            if (a + b < .21) return ink;
            if (star < .29) return petal;
            if (star < .345) return straw;
            if (star < .415) return ink;
            if (octagon < .655) return min(b, a - b) < .055 ? flax : field;
            if (octagon < .72) return straw;
            if (octagon < .79) return ink;
            if (octagon < .88) return petal;
            return octagon < .94 ? flax : ink;
        }
        function knot(x, z) {
            const dx = 13 - x, dz = 14 - z, edge = min(dx, dz);
            if (edge < .13) return edge < .06 ? wine : straw;
            if (edge < .23 || abs(edge - 2.97) < .07) return ink;
            const along = dx < dz ? z : x;
            if (edge < .68 || edge > 2.42 && edge < 2.9) {
                const stripe = abs(edge - (edge < 1 ? .45 : 2.66));
                if (stripe > .175) return straw;
                const d = fold(along, .5) + stripe;
                return d < .066 ? ruby : d < .16 ? flax : d < .22 ? lake : blue;
            }
            if (edge < 2.42) {
                const u = fold(along, 1.9), v = abs(edge - 1.55);
                if (max(dx, dz) < 2.42) return flower(abs(dx - 1.55), abs(dz - 1.55), ruby, lake);
                if (u + .46 * v < .78 && v + .46 * u < .78)
                    return flower(u * 1.21, v * 1.21, ruby, lake);
                if (abs(.95 - u) + abs(v - .47) < .21) return straw;
                return v < .07 ? flax : blue;
            }
            const radius = max(x, z) + .54 * min(x, z);
            if (radius < 5.7) {
                if (radius < 2.95) return flower(x / 3, z / 3, madder, blue);
                if (radius < 3.2 || radius > 5.48) return straw;
                const spoke = min(x, z, abs(x - z) * .707);
                const tip = spoke + abs(radius - 4.35) * .58;
                if (tip < .24) return ruby;
                if (tip < .51) return flax;
                if (tip < .62) return straw;
                if (abs(spoke - 1.21) + abs(radius - 4.26) < .48)
                    return flower(abs(spoke - 1.21) * 1.96, abs(radius - 4.26) * 1.96, madder, lake);
                return spoke < .75 ? wine : spoke < .84 ? straw : blue;
            }
            const u = fold(x, 3.2), v = fold(z, 3.2);
            if (u + v < 1.06) return flower(u * 1.14, v * 1.14, lake, ruby);
            if (u + v > 2.22) return flower((1.6 - u) * 1.3, (1.6 - v) * 1.3, blue, madder);
            const vine = abs(u + v - 1.6);
            if (vine < .055) return straw;
            if (abs(u - v) + abs(vine - .28) < .19) return lake;
            if (max(u, v) > 1.39 && min(u, v) < .21) return flax;
            return vine < .13 ? wine : ruby;
        }

        const width = 1560, height = 1680;
        const pixels = new Uint8Array(width * height * 4);
        const warp = Float32Array.from({ length: width }, () => random() * .13);
        for (let row = 0; row < height / 2; row++) {
            const shift = .32 * sin(row * .081) + random() * .46;
            const weft = .78 + random() * .12 + .036 * sin(row / 38) + .024 * sin(row / 6);
            for (let col = 0; col < width / 2; col++) {
                const dye = knot((col + shift) / 60, (row + .4 * random()) / 60);
                const thread = weft + warp[col] + ((col ^ row) & 1) * .095;
                const left = width / 2 - col - 1, right = width / 2 + col;
                const near = (height / 2 - 1 - row) * width, far = (height / 2 + row) * width;
                for (let k = 0; k < 4; k++) {
                    const i = ((k < 2 ? near : far) + (k & 1 ? right : left)) * 4;
                    const light = thread + .24 * (random() - .5);
                    pixels[i] = min(255, (dye >> 16) * light);
                    pixels[i + 1] = min(255, ((dye >> 8) & 255) * light);
                    pixels[i + 2] = (dye & 255) * light;
                    pixels[i + 3] = 255;
                }
            }
        }
        return texture(pixels, width, height);
    }

    const cloth = kilim();
    const rug = new THREE.Mesh(new THREE.BoxGeometry(26, .09, 28),
        new THREE.MeshStandardMaterial({ map: cloth, bumpMap: cloth, bumpScale: .015, roughness: 1 }));
    rug.position.y = -10.955;
    rug.receiveShadow = true;
    group.add(rug);

    const grain = new Uint8Array(256 * 512 * 4);
    for (let y = 0, i = 0; y < 512; y++) {
        for (let x = 0; x < 256; x++, i += 4) {
            const fiber = x + 3 * sin(.012 * y + .038 * x) + .7 * cos(.049 * y + x * .13);
            const shade = 212 + 12 * sin(fiber * .51) + 16 * sin(fiber * 2) + 26 * (random() - .5);
            grain[i] = grain[i + 1] = grain[i + 2] = shade;
            grain[i + 3] = 255;
        }
    }
    const oak = texture(grain, 256, 512);
    const wood = new THREE.MeshStandardMaterial({ map: oak, vertexColors: true, roughness: .51, bumpMap: oak, bumpScale: .012 });
    const brass = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: .39, metalness: .74 });
    const hide = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: .64 });
    const walnut = 0x633721, carved = 0x91532c, ebony = 0x3d2018, bronze = 0xa56b37, gilt = 0xd3a661;

    // Bake repeated parts into a single indexed mesh per finish, including both chairs.
    const batches = new Map();
    const frame = new THREE.Matrix4(), matrix = new THREE.Matrix4(), normalMatrix = new THREE.Matrix3();
    const point = new THREE.Vector3(), normal = new THREE.Vector3(), tint = new THREE.Color();
    function put(geometry, material, color, x, y, z, sx = 1, sy = 1, sz = 1) {
        if (!batches.has(material)) batches.set(material, { positions: [], normals: [], colors: [], uv: [], indices: [] });
        const batch = batches.get(material);
        const offset = batch.positions.length / 3;
        const attributes = geometry.attributes;
        matrix.makeScale(sx, sy, sz).setPosition(x, y, z).premultiply(frame);
        normalMatrix.getNormalMatrix(matrix);
        tint.set(color);
        for (let i = 0; i < attributes.position.count; i++) {
            point.fromBufferAttribute(attributes.position, i).applyMatrix4(matrix);
            normal.fromBufferAttribute(attributes.normal, i).applyNormalMatrix(normalMatrix);
            batch.positions.push(point.x, point.y, point.z);
            batch.normals.push(normal.x, normal.y, normal.z);
            const shade = attributes.shade ? attributes.shade.getX(i) : 1;
            batch.colors.push(tint.r * shade, tint.g * shade, tint.b * shade);
            if (material.map) batch.uv.push(attributes.uv.getX(i), attributes.uv.getY(i));
        }
        if (geometry.index) {
            for (const index of geometry.index.array) batch.indices.push(offset + index);
        } else {
            for (let i = 0; i < attributes.position.count; i++) batch.indices.push(offset + i);
        }
    }

    const block = new THREE.BoxGeometry();
    const boss = new THREE.SphereGeometry(1, 7, 4);
    const diamond = new THREE.OctahedronGeometry();
    function turned(profile, segments = 16) {
        return new THREE.LatheGeometry(profile.map(([r, y]) => new THREE.Vector2(r, y)), segments);
    }

    // Paired strands split below each binding and lie against the floor.
    const strand = new THREE.CylinderGeometry(.012, .028, 1, 4, 1, true).rotateX(PI / 2);
    for (const side of ends) {
        frame.makeRotationY(side > 0 ? 0 : PI);
        for (let i = -100; i <= 100; i++) {
            const x = i * .128;
            const color = i % 5 ? 0xd2af78 : 0xb98449;
            put(block, hide, color, x, -10.96, 14.07, .09, .068, .16);
            for (const twist of ends) {
                const length = .35 + random() * .28;
                put(strand, hide, color, x + twist * .028, -10.971, 14.14 + length / 2, 1, 1, length);
            }
        }
    }

    const rail = block.clone().rotateZ(PI / 2);
    const shank = turned([
        [0, 0], [.65, 0], [.73, .12], [.73, .32], [.55, .42], [.47, .53], [.6, .68], [.63, .82],
        [.56, .98], [.39, 1.11], [.4, 1.29], [.48, 1.43], [.5, 1.57], [.4, 1.73],
        [.34, 1.97], [.42, 4.99], [.56, 5.18], [.56, 5.34], [.41, 5.48], [.46, 5.69],
        [.68, 5.91], [.77, 6.29], [.67, 6.59], [.45, 6.84], [.44, 7], [.62, 7.2], [.67, 7.4], [.73, 7.48]
    ], 20);
    const reed = turned([[.01, 0], [.064, .1], [.082, 2.72], [.01, 2.98]], 6).rotateZ(-.025);
    const reeds = Array.from({ length: 12 }, (_, i) => reed.clone().rotateY(i * PI / 6));
    const collar = turned([[.75, -.09], [1, -.06], [1, .055], [.75, .09]]);
    const tracery = new THREE.Shape();
    tracery.moveTo(-.5, 0);
    tracery.lineTo(.5, 0);
    tracery.lineTo(.5, -.47);
    tracery.bezierCurveTo(.24, -.41, .29, -.22, 0, -.1);
    tracery.bezierCurveTo(-.29, -.22, -.24, -.41, -.5, -.47);
    tracery.closePath();
    function relief(shape, depth) {
        return new THREE.ExtrudeGeometry(shape, { depth, curveSegments: 6, bevelSize: .022, bevelThickness: .02, bevelSegments: 1 });
    }
    const arch = relief(tracery, .17);
    for (let side = 0; side < 4; side++) {
        frame.makeRotationY(side * PI / 2);
        const span = side % 2 ? 6 : 8;
        const depth = 14 - span;
        const x = span - 1.19, z = depth - 1.19;
        put(shank, wood, walnut, x, -10.91, z);
        put(block, wood, walnut, x, -2.24, z, 1.47, 2.46, 1.47);
        put(block, wood, carved, x, -3.32, z, 1.56, .2, 1.56);
        for (const [height, width] of [[.28, .75], [1.5, .53], [5.27, .58], [6.98, .49], [7.34, .73]])
            put(collar, brass, bronze, x, -10.91 + height, z, width, 1, width);
        for (let flute = 0; flute < 12; flute++) {
            const angle = flute * PI / 6;
            put(reeds[flute], wood, carved, x + .334 * cos(angle), -8.94, z - .334 * sin(angle));
            put(diamond, wood, carved, x + .704 * cos(angle), -4.64, z - .704 * sin(angle), .114, .39, .114);
        }

        put(rail, wood, walnut, 0, -1.14, depth - .18, span * 2 - .34, .28, .34);
        put(rail, brass, bronze, 0, -1.22, depth - .004, span * 2 - .28, .054, .036);
        put(rail, wood, ebony, 0, -2.025, z, 2 * x, 1.57, .52);
        put(rail, wood, carved, 0, -1.51, z + .33, 2 * x, .14, .2);
        put(rail, wood, carved, 0, -2.76, z + .33, 2 * x, .19, .25);
        put(rail, brass, bronze, 0, -2.72, z + .45, 2 * x, .043, .04);
        put(rail, wood, walnut, 0, -9.52, z, 2 * x, .47, .38);
        const bays = span * 2 - 4, pitch = (2 * x - 1.45) / bays;
        for (let bay = 0; bay < bays; bay++) {
            const center = (bay - (bays - 1) / 2) * pitch;
            put(arch, wood, walnut, center, -2.82, z + .08, pitch, 1, 1);
            put(diamond, wood, carved, center, -2.13, z + .26, .48, .52, .12);
            put(diamond, brass, bronze, center, -2.13, z + .36, .29, .33, .067);
            put(boss, brass, gilt, center, -2.13, z + .42, .09, .09, .05);
        }
        for (const end of ends) {
            put(diamond, wood, ebony, end * x, -2.26, z + .74, .65, .82, .15);
            put(diamond, brass, bronze, end * x, -2.26, z + .84, .47, .64, .098);
            put(boss, brass, gilt, end * x, -2.26, z + .918, .19, .19, .09);
        }
    }

    // Quilted panels with recessed studs. The seat and back use the same upholstery pattern.
    function upholstery(width, height, columns, rows, loft) {
        const panel = new THREE.PlaneGeometry(width, height, columns * 6, rows * 6);
        const vertices = panel.attributes.position;
        const colors = [];
        for (let i = 0; i < vertices.count; i++) {
            const u = vertices.getX(i) / width + .5, v = vertices.getY(i) / height + .5;
            const edge = min(1, 12 * min(u, v, 1 - u, 1 - v));
            const a = sin(PI * (u * columns + v * rows) * .5);
            const b = sin(PI * (u * columns - v * rows) * .5);
            const puff = Math.pow(abs(a * b), .35);
            vertices.setZ(i, .09 + loft * edge * (.38 + .62 * puff));
            colors.push(.48 + .52 * puff);
        }
        panel.setAttribute('shade', new THREE.Float32BufferAttribute(colors, 1));
        panel.computeVertexNormals();
        return panel;
    }
    const pad = upholstery(5.04, 4.4, 6, 5, .41).rotateX(-PI / 2);
    const back = upholstery(4.05, 3.93, 6, 6, .24);
    const post = turned([[.16, 0], [.22, .08], [.22, .23], [.15, .3], [.125, 1.2],
        [.19, 1.35], [.16, 1.58], [.14, 3.43], [.25, 3.86], [.2, 4.04], [.23, 4.3], [.25, 5.35]], 12);
    const finial = turned([[.19, 0], [.28, .07], [.29, .17], [.16, .22], [.14, .32],
        [.22, .45], [.19, .58], [.1, .67], [0, .87]], 12);
    const crest = new THREE.Shape();
    crest.moveTo(-2.31, -.85);
    crest.lineTo(-2.31, -.27);
    crest.bezierCurveTo(-1.2, -.72, -.89, .3, 0, .43);
    crest.bezierCurveTo(.89, .3, 1.2, -.72, 2.31, -.27);
    crest.lineTo(2.31, -.85);
    crest.closePath();
    const crown = relief(crest, .36);
    const shield = new THREE.Shape();
    shield.moveTo(0, 1.33);
    shield.quadraticCurveTo(.6, 1, 1.28, 1.06);
    shield.bezierCurveTo(1.26, -.22, 1.01, -.83, 0, -1.48);
    shield.bezierCurveTo(-1.01, -.83, -1.26, -.22, -1.28, 1.06);
    shield.quadraticCurveTo(-.6, 1, 0, 1.33);
    const escutcheon = relief(shield, .09);
    const leaf = new THREE.SphereGeometry(1, 8, 4).scale(.085, .31, .068);
    const rosette = Array.from({ length: 8 }, (_, i) => leaf.clone().translate(0, .31, 0).rotateZ(i * PI / 4));

    for (const side of ends) {
        frame.makeRotationY(side > 0 ? PI : 0).setPosition(0, 0, side * 8.7);
        const leather = side > 0 ? 0x8b3026 : 0x22504b;
        for (const end of ends) {
            for (const leg of ends) {
                put(post, wood, carved, end * 2.24, -10.91, leg * 1.94);
                put(collar, brass, bronze, end * 2.24, -9.55, leg * 1.94, .208, .65, .208);
                put(collar, brass, bronze, end * 2.24, -6.69, leg * 1.94, .239, .6, .239);
            }
            put(block, wood, walnut, end * 2.24, -9.18, 0, .19, .21, 3.89);
            put(block, wood, walnut, end * 2.26, -2.98, -2.08, .44, 5.56, .49);
            put(finial, brass, bronze, end * 2.26, -.34, -2.08);
            put(block, brass, bronze, end * 2.26, -2.75, -1.83, .054, 4.61, .045);
            put(block, brass, bronze, end * 1.87, -2.95, -2.302, .045, 3.78, .04);
            put(rail, wood, carved, 0, -2.95 + end * 1.87, -2.308, 4.21, .115, .09);
            put(rail, wood, carved, 0, -5.85, end * 2.137, 5.08, .16, .16);
        }
        put(rail, wood, walnut, 0, -9.18, 0, 4.54, .24, .24);
        put(block, wood, walnut, 0, -5.71, 0, 5.04, .46, 4.36);
        put(block, hide, leather, 0, -5.39, 0, 5.04, .18, 4.4);
        put(pad, hide, leather, 0, -5.39, 0);
        put(rail, wood, walnut, 0, -3.06, -2.16, 4.28, 4.86, .26);
        put(block, hide, leather, 0, -2.78, -1.955, 4.05, 3.93, .18);
        put(back, hide, leather, 0, -2.78, -1.955);
        put(crown, wood, carved, 0, 0, -2.297);
        for (const end of ends) {
            put(rail, brass, bronze, 0, -.77, -2.117 + end * .205, 4.15, .065, .04);
            put(diamond, brass, bronze, 0, -.2, -2.09 + end * .18, .52, .48, .12);
            put(boss, brass, gilt, 0, -.2, -2.09 + end * .304, .1, .1, .06);
        }
        put(escutcheon, brass, bronze, 0, -2.8, -2.38);
        put(escutcheon, wood, ebony, 0, -2.8, -2.427, .9, .9, .85);
        put(escutcheon, wood, carved, 0, -2.8, -2.464, .82, .82, .76);
        for (const petal of rosette) put(petal, brass, bronze, 0, -2.73, -2.48);
        put(boss, brass, gilt, 0, -2.73, -2.54, .15, .15, .07);
        for (let i = -7; i <= 7; i++) {
            put(boss, brass, bronze, i * .33, -5.61, 2.18, .05, .05, .035);
            for (const end of ends)
                put(boss, brass, gilt, end * 2.255, -2.78 + i * .277, -1.8, .047, .047, .032);
        }
        for (let i = -2; i <= 2; i++) {
            for (let j = -2; j <= 2; j++) {
                if ((i + j) % 2 === 0)
                    put(boss, brass, bronze, i * .675, -2.78 + j * .655, -1.74, .072, .072, .065);
            }
        }
    }

    for (const [material, batch] of batches) {
        const geometry = new THREE.BufferGeometry();
        geometry.setAttribute('position', new THREE.Float32BufferAttribute(batch.positions, 3));
        geometry.setAttribute('normal', new THREE.Float32BufferAttribute(batch.normals, 3));
        geometry.setAttribute('color', new THREE.Float32BufferAttribute(batch.colors, 3));
        if (material.map) geometry.setAttribute('uv', new THREE.Float32BufferAttribute(batch.uv, 2));
        geometry.setIndex(batch.indices);
        const mesh = new THREE.Mesh(geometry, material);
        mesh.castShadow = mesh.receiveShadow = true;
        group.add(mesh);
    }
    return group;
}
