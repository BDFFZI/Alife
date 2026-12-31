function createLibrary(THREE) {
    const group = new THREE.Group();
    const { PI, sin, cos } = Math;
    let seed = 1187;
    function random() {
        seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
        return seed / 4294967296;
    }

    function canvas(width, height) {
        const sheet = document.createElement('canvas');
        sheet.width = width;
        sheet.height = height;
        return sheet.getContext('2d');
    }

    function texture(context) {
        const map = new THREE.CanvasTexture(context.canvas);
        map.colorSpace = THREE.SRGBColorSpace;
        map.anisotropy = 4;
        return map;
    }

    const timber = canvas(128, 256);
    timber.fillStyle = '#e9ddcd';
    timber.fillRect(0, 0, 128, 256);
    for (let i = 0; i < 900; i++) {
        const x = random() * 128, y = random() * 256;
        timber.strokeStyle = random() < .4 ? '#ffefd044' : '#351a0a26';
        timber.beginPath();
        timber.moveTo(x, y - 75);
        timber.quadraticCurveTo(x + random() * 6, y, x, y + 75);
        timber.stroke();
    }
    const wood = new THREE.MeshStandardMaterial({ vertexColors: true, map: texture(timber), roughness: .6 });
    const brass = new THREE.MeshStandardMaterial({ vertexColors: true, metalness: .74, roughness: .38 });
    const oak = 0x6a3821, heartwood = 0x492417, bevel = 0x93512b, recess = 0x281612;
    const bronze = 0xa36631, gilt = 0xe1ae60;
    const cabinets = [
        new THREE.Matrix4().makeTranslation(-13, 0, -19.96).scale(new THREE.Vector3(1.08, 1, 1)),
        new THREE.Matrix4().makeTranslation(13, 0, -19.96).scale(new THREE.Vector3(1.08, 1, 1)),
        new THREE.Matrix4().makeRotationY(-PI / 2).setPosition(19.96, 0, 12.5)
    ];

    // 柜体按材质合批后实例化，陈设单独排布并合批。
    const batches = new Map();
    const frame = new THREE.Matrix4();
    const local = new THREE.Matrix4();
    const point = new THREE.Vector3();
    const normalMatrix = new THREE.Matrix3();
    const color = new THREE.Color();
    function add(shape, material, tint, x, y, z, width = 1, height = 1, depth = 1, angle = 0) {
        if (!batches.has(material)) batches.set(material, { positions: [], normals: [], colors: [], uvs: [], indices: [] });
        const { positions, normals, colors, uvs, indices } = batches.get(material);
        const offset = positions.length / 3;
        local.makeRotationZ(angle).scale(point.set(width, height, depth)).setPosition(x, y, z).premultiply(frame);
        normalMatrix.getNormalMatrix(local);
        color.set(tint);
        const { position, normal, uv } = shape.attributes;
        for (let i = 0; i < position.count; i++) {
            point.fromBufferAttribute(position, i).applyMatrix4(local);
            positions.push(point.x, point.y, point.z);
            point.fromBufferAttribute(normal, i).applyNormalMatrix(normalMatrix);
            normals.push(point.x, point.y, point.z);
            colors.push(color.r, color.g, color.b);
            if (material.map) uvs.push(uv.getX(i), uv.getY(i));
        }
        if (shape.index) {
            for (const index of shape.index.array) indices.push(offset + index);
        } else {
            for (let i = 0; i < position.count; i++) indices.push(offset + i);
        }
    }

    function assemble(instanced) {
        for (const [material, batch] of batches) {
            const geometry = new THREE.BufferGeometry();
            geometry.setAttribute('position', new THREE.Float32BufferAttribute(batch.positions, 3));
            geometry.setAttribute('normal', new THREE.Float32BufferAttribute(batch.normals, 3));
            geometry.setAttribute('color', new THREE.Float32BufferAttribute(batch.colors, 3));
            if (material.map) geometry.setAttribute('uv', new THREE.Float32BufferAttribute(batch.uvs, 2));
            geometry.setIndex(batch.indices);
            const mesh = instanced ? new THREE.InstancedMesh(geometry, material, cabinets.length)
                : new THREE.Mesh(geometry, material);
            if (instanced) cabinets.forEach((matrix, i) => mesh.setMatrixAt(i, matrix));
            mesh.castShadow = mesh.receiveShadow = true;
            group.add(mesh);
        }
        batches.clear();
    }

    const cube = new THREE.BoxGeometry();
    function plank(x, y, z, width, height, depth, tint, angle = 0) {
        add(cube, wood, tint, x, y, z, width, height, depth, angle);
    }
    function trim(x, y, z, width, height, depth, tint = bronze, angle = 0) {
        add(cube, brass, tint, x, y, z, width, height, depth, angle);
    }
    function turned(profile, segments = 12) {
        return new THREE.LatheGeometry(profile.map(([r, y]) => new THREE.Vector2(r, y)), segments);
    }

    const bead = new THREE.SphereGeometry(1, 8, 5);
    const rosette = new THREE.TorusGeometry(.31, .045, 5, 16);
    const drop = new THREE.TorusGeometry(.135, .033, 5, 12);
    const post = turned([[.27, 0], [.27, .16], [.21, .24], [.235, .32], [.235, .39], [.17, .48],
        [.156, 12.9], [.199, 13], [.176, 13.1], [.28, 13.3], [.28, 13.46]]);
    const reed = new THREE.CylinderGeometry(.034, .04, 12.47, 5);
    const levels = [-7.35, -4.55, -1.75, 1.05, 3.85];

    plank(0, -.5, .135, 10.56, 20.96, .23, recess);
    for (const [y, height, width, depth, tint] of [
        [-10.83, .34, 10.94, 2.91, heartwood], [-10.59, .14, 10.77, 2.79, bevel],
        [-9.07, 2.9, 10.48, 2.43, oak], [-7.65, .2, 10.85, 2.85, bevel],
        [8.97, .26, 10.62, 2.64, heartwood], [9.35, .54, 10.69, 2.73, oak],
        [9.67, .16, 10.83, 2.82, bevel], [9.87, .24, 10.96, 2.93, heartwood]
    ]) plank(0, y, depth / 2, width, height, depth, tint);
    for (const y of [-10.66, -7.75, 9.11, 9.57]) trim(0, y, 2.756, 10.7, .054, .07);
    for (let i = -16; i <= 16; i++) plank(i * .319, 9.39, 2.78, .165, .31, .14, bevel);
    for (const y of levels) {
        plank(0, y - .105, 1.36, 10.5, .21, 2.46, oak);
        plank(0, y - .145, 2.61, 10.54, .094, .12, heartwood);
        trim(0, y - .047, 2.6, 10.48, .03, .035);
    }
    for (const x of [-5.1, 0, 5.1]) {
        plank(x, .7, 1.38, .39, 18.05, 2.46, heartwood);
        plank(x, -9.1, 2.54, .52, 2.75, .34, oak);
        plank(x, 7.66, 2.45, .51, 2.47, .46, oak);
        add(post, wood, bevel, x, -7.35, 2.62);
        for (const a of [-1, 0, 1]) add(reed, wood, oak, x + .14 * a, -.65, 2.79 - .08 * a * a);
        for (const y of [-7.03, 5.68, 6.05]) trim(x, y, 2.635, .52, .075, .47);
    }

    // 尖拱券面与两道嵌线共享同一拱心，拱下完全敞开。
    function arch(radius, top, depth) {
        const shape = new THREE.Shape();
        shape.moveTo(-radius, 0);
        shape.quadraticCurveTo(-radius, 1.43, 0, radius + .09);
        shape.quadraticCurveTo(radius, 1.43, radius, 0);
        if (top) {
            shape.lineTo(radius, 2.79);
            shape.lineTo(-radius, 2.79);
        } else {
            const outer = radius + .07;
            shape.lineTo(outer, 0);
            shape.quadraticCurveTo(outer, 1.47, 0, outer + .09);
            shape.quadraticCurveTo(-outer, 1.47, -outer, 0);
        }
        shape.closePath();
        return new THREE.ExtrudeGeometry(shape, { depth, curveSegments: 9, bevelEnabled: false });
    }
    const vault = arch(2.31, true, .38), rim = arch(2.31, false, .08), fillet = arch(2.47, false, .05);
    for (const x of [-2.55, 2.55]) {
        add(vault, wood, oak, x, 6.1, 2.29);
        add(rim, brass, bronze, x, 6.1, 2.67);
        add(fillet, wood, bevel, x, 6.1, 2.68);
        for (const side of [-1, 1]) {
            const center = x + side * 1.79;
            add(rosette, brass, bronze, center, 8.27, 2.72);
            for (let petal = 0; petal < 6; petal++) {
                const a = petal * PI / 3;
                add(bead, wood, bevel, center + .175 * cos(a), 8.27 + .175 * sin(a), 2.71, .119, .065, .085, a);
            }
            add(bead, brass, gilt, center, 8.27, 2.72, .092, .092, .095);
            const door = x + side * 1.136;
            plank(door, -9.13, 2.47, 2.24, 2.65, .18, heartwood);
            plank(door, -9.13, 2.575, 1.97, 2.37, .075, bevel);
            plank(door, -9.13, 2.62, 1.83, 2.22, .065, oak);
            for (const i of [-1, 1]) {
                for (const j of [-1, 1]) {
                    plank(door + .38 * i, -9.13 + .455 * j, 2.68, .08, 1.24, .09, bevel, .697 * i * j);
                }
                trim(door + side * .75, -9.13 + .75 * i, 2.715, .405, .082, .07);
            }
            const handle = door - side * .61;
            trim(handle, -9, 2.74, .205, .205, .055, bronze, PI / 4);
            add(bead, brass, gilt, handle, -9, 2.8, .075, .075, .08);
            add(drop, brass, bronze, handle, -9.14, 2.83);
        }
    }
    assemble(true);

    // 每列书皮右侧留一条纸张切口纹理，封面与书芯分开建模。
    const hides = ['#692819', '#4b281c', '#284642', '#76351f', '#352424', '#273448', '#8b542b', '#916f49'];
    const leather = canvas(128 * hides.length, 512);
    for (let i = 0; i < hides.length; i++) {
        leather.save();
        leather.translate(i * 128, 0);
        leather.fillStyle = hides[i];
        leather.fillRect(0, 0, 128, 512);
        leather.fillStyle = '#d7b980';
        leather.fillRect(103, 0, 25, 512);
        for (let line = 0; line < 25; line++) {
            leather.fillStyle = random() < .5 ? '#43230955' : '#fff7c633';
            leather.fillRect(103 + line, 0, 1, 512);
        }
        const gilding = i % 3 === 0 ? '#d6a653' : '#bf904d';
        leather.strokeStyle = gilding;
        leather.lineWidth = 2;
        leather.strokeRect(15, 29, 66, 454);
        leather.fillStyle = i % 2 ? '#441912' : '#191811';
        leather.fillRect(12, 117, 72, 82);
        leather.strokeRect(12, 117, 72, 82);
        leather.fillStyle = gilding;
        leather.textAlign = 'center';
        leather.font = 'bold 22px Georgia, serif';
        leather.fillText(['I', 'II', 'IV', 'IX', 'V', 'III', 'VI', 'X'][i], 48, 166);
        for (const y of [28, 98, 220, 397, 476]) {
            leather.fillStyle = '#170c0999';
            leather.fillRect(0, y, 96, 17);
            leather.fillStyle = gilding;
            leather.fillRect(0, y, 96, 4);
            leather.fillRect(0, y + 10, 96, 2);
        }
        for (const y of [66, 306, 443]) {
            leather.save();
            leather.translate(48, y);
            if (y === 306) leather.scale(1.55, 2.4);
            const lobes = 3 + i % 4;
            for (let petal = 0; petal < lobes; petal++) {
                leather.rotate(2 * PI / lobes);
                leather.beginPath();
                if (i % 2) {
                    leather.moveTo(0, 2);
                    leather.lineTo(4, 10);
                    leather.lineTo(0, 20);
                    leather.lineTo(-4, 10);
                    leather.closePath();
                } else {
                    leather.ellipse(0, 9, 4, 9, 0, 0, PI * 2);
                }
                leather.stroke();
            }
            leather.restore();
        }
        const round = leather.createLinearGradient(0, 0, 96, 0);
        round.addColorStop(0, '#190c09ad');
        round.addColorStop(.18, '#fcbd6e22');
        round.addColorStop(.65, '#35180c00');
        round.addColorStop(1, '#1c0c09b0');
        leather.fillStyle = round;
        leather.fillRect(0, 0, 96, 512);
        leather.restore();
    }
    const specks = leather.getImageData(0, 0, leather.canvas.width, 512);
    for (let i = 0; i < specks.data.length; i += 4) {
        const wear = 24 * (random() - .5);
        for (let channel = 0; channel < 3; channel++) specks.data[i + channel] += wear;
    }
    leather.putImageData(specks, 0, 0);
    const binding = new THREE.MeshStandardMaterial({ vertexColors: true, map: texture(leather), roughness: .53 });

    const editions = hides.map((_, style) => {
        const book = new THREE.BufferGeometry();
        const vertices = [], coords = [], faces = [];
        const u = pixel => (style * 128 + pixel) / leather.canvas.width;
        for (const [x, z, pixel] of [[-.5, -.08, 2], [-.405, -.014, 14], [0, 0, 48], [.405, -.014, 82], [.5, -.08, 94]]) {
            const index = vertices.length / 3;
            vertices.push(x, 0, z, x, 1, z);
            coords.push(u(pixel), .005, u(pixel), .995);
            if (index) faces.push(index - 2, index, index + 1, index - 2, index + 1, index - 1);
        }
        const { position, uv } = cube.attributes;
        for (const side of [-1, 0, 1]) {
            const index = vertices.length / 3;
            for (let i = 0; i < position.count; i++) {
                const x = position.getX(i), y = position.getY(i), z = position.getZ(i);
                if (side) {
                    vertices.push(.465 * side + .07 * x, .5 + y, -.54 + .92 * z);
                    coords.push(u(3 + 7 * uv.getX(i)), .32 + .34 * uv.getY(i));
                } else {
                    vertices.push(.86 * x, .5 + .954 * y, -.517 + .889 * z);
                    coords.push(u(106 + 19 * uv.getX(i)), uv.getY(i));
                }
            }
            for (const i of cube.index.array) faces.push(index + i);
        }
        book.setAttribute('position', new THREE.Float32BufferAttribute(vertices, 3));
        book.setAttribute('uv', new THREE.Float32BufferAttribute(coords, 2));
        book.setIndex(faces);
        book.computeVertexNormals();
        return book;
    });

    function volume(x, y, width, height, style, angle) {
        const shade = .62 + random() * .38;
        add(editions[style], binding, color.setScalar(shade), x, y, 2.1 + .31 * random(), width, height,
            1.38 + .35 * random(), angle);
    }

    function row(left, right, y, leaning) {
        let x = left;
        const end = right - (leaning ? .89 : 0);
        while (end - x > .25) {
            const style = Math.floor(random() * hides.length);
            const width = .25 + .32 * random();
            const height = 1.53 + .91 * random();
            const count = 1 + Math.floor(random() * 4);
            for (let i = 0; i < count && end - x > .25; i++) {
                const w = Math.min(end - x, width);
                volume(x + w / 2, y, w, height + .08 * random(), style, 0);
                x += w + .022;
            }
        }
        if (leaning) volume(x + .565, y + .2 * sin(.245), .4, 1.61, Math.floor(random() * hides.length), .245);
    }

    function stack(x, y, count) {
        for (let i = 0; i < count; i++) {
            const length = 2.01 - i * .125;
            volume(x - length / 2 + random() * .06, y + .177, .354, length, (i * 3 + count) % hides.length, -PI / 2);
            y += .354;
        }
        return y;
    }

    const stand = turned([[0, 0], [.67, 0], [.67, .12], [.54, .18], [.51, .25], [.16, .32],
        [.12, .46], [.23, .54], [.14, .68], [.09, .72], [.09, 1.11]], 16);
    const meridian = new THREE.TorusGeometry(1, .052, 5, 32);
    const equator = meridian.clone().rotateX(1.25);
    const orbit = meridian.clone().rotateY(1.04);
    function armillary(x, y) {
        add(stand, brass, bronze, x, y, 1.52);
        const center = y + 1.74;
        add(meridian, brass, bronze, x, center, 1.52);
        add(equator, brass, gilt, x, center, 1.52, .96, .96, .96, -.39);
        add(orbit, brass, gilt, x, center, 1.52, .88, .88, .88, -.39);
        trim(x, center, 1.52, .063, 2.43, .063, bronze, -.39);
        add(bead, brass, gilt, x, center, 1.52, .385, .385, .385);
        for (const end of [-1, 1]) add(bead, brass, gilt, x + .455 * end, center + 1.106 * end, 1.52, .118, .118, .118);
    }

    const vessel = turned([[0, 0], [.54, 0], [.56, .14], [.39, .23], [.31, .38], [.72, .86],
        [.83, 1.29], [.78, 1.53], [.6, 1.78], [.36, 1.94], [.31, 2.39], [.44, 2.48],
        [.45, 2.58], [.37, 2.59], [.25, 2.39], [.24, 1.97]], 20);
    const collar = new THREE.TorusGeometry(.79, .054, 5, 20).rotateX(PI / 2);
    function urn(x, y) {
        add(vessel, brass, bronze, x, y, 1.47);
        add(collar, brass, gilt, x, y + 1.54, 1.47);
        for (const end of [-1, 1]) add(meridian, brass, gilt, x + end * .66, y + 1.83, 1.47, .4, .49, .73, -.48 * end);
        add(bead, brass, gilt, x, y + 1.23, 2.301, .155, .24, .062);
    }

    const scroll = new THREE.CylinderGeometry(.246, .246, 1.76, 14).rotateX(PI / 2);
    const tie = new THREE.CylinderGeometry(.259, .259, .16, 14).rotateX(PI / 2);
    const curl = new THREE.TorusGeometry(.153, .025, 4, 12);
    function scrolls(x, y) {
        for (let tier = 0; tier < 3; tier++) {
            for (let i = 0; i < 3 - tier; i++) {
                const u = x + (i - 1 + tier / 2) * .5;
                const v = y + .246 + tier * .43;
                const z = 1.34 + random() * .26;
                add(scroll, wood, 0xf2d39b, u, v, z);
                add(tie, wood, 0x803229, u, v, z + .45);
                add(curl, wood, 0x966533, u, v, z + .88);
                add(bead, wood, recess, u, v, z + .88, .093, .093, .019);
            }
        }
    }

    for (let i = 0; i < cabinets.length; i++) {
        frame.copy(cabinets[i]);
        for (const side of [-1, 1]) {
            const x = side * 2.55;
            const bay = i * 2 + (side + 1) / 2;
            for (let j = 0; j < 4; j++) {
                const y = levels[j];
                if (j === bay % 4) {
                    const top = stack(x - 1.14, y, 2 + bay % 2);
                    scrolls(x - 1.14, top);
                    row(x + .01, x + 2.31, y, false);
                } else if (j === (bay + 2) % 4) {
                    row(x - 2.31, x + .02, y, false);
                    stack(x + 1.15, y, 4 + bay % 3);
                } else {
                    row(x - 2.31, x + 2.31, y, j % 2 === 1);
                }
            }
            const top = stack(x, levels[4], 2 + (i % 2));
            if ((bay + i) % 2 === 0) armillary(x, top);
            else urn(x, top);
        }
    }
    assemble(false);
    return group;
}
