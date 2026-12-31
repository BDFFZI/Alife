function createHall(THREE) {
    const hall = new THREE.Group();
    let seed = 734;
    const sample = () => (seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0) / 4294967296;
    const tau = Math.PI * 2;

    // 周期噪声只用于材质细节，石缝、倒角、线脚和织物褶皱都有实体轮廓。
    function grain(wood) {
        const size = 256;
        const pixels = new Uint8ClampedArray(size * size * 4);
        const field = Float32Array.from({ length: size * size }, () => sample() - .5);
        function noise(u, v, width, height = width) {
            const at = (x, y) => field[(x % width) + size * (y % height)];
            const x = Math.floor(u), y = Math.floor(v);
            const a = u - x, b = v - y;
            return (at(x, y) * (1 - a) + at(x + 1, y) * a) * (1 - b)
                + (at(x, y + 1) * (1 - a) + at(x + 1, y + 1) * a) * b;
        }
        for (let i = 0; i < field.length; i++) {
            const u = (i % size) / size, v = Math.floor(i / size) / size;
            const cloud = noise(4 * u, 4 * v, 4);
            const warp = 5 * cloud + noise(16 * u, 16 * v, 16);
            const value = wood
                ? 182 + 55 * cloud + 54 * noise(8 * u, 128 * v + warp + 128, 8, 128)
                    - 43 * Math.pow(.5 + .5 * Math.cos(36 * tau * v + warp), 5)
                : 199 + 49 * cloud + 39 * noise(16 * u, 16 * v, 16)
                    + 36 * noise(64 * u, 64 * v, 64) + 41 * field[i];
            pixels.fill(value, i * 4, i * 4 + 3);
            pixels[i * 4 + 3] = 255;
        }
        const map = new THREE.DataTexture(new Uint8Array(pixels.buffer), size, size);
        map.wrapS = map.wrapT = THREE.RepeatWrapping;
        map.minFilter = THREE.LinearMipmapLinearFilter;
        map.magFilter = THREE.LinearFilter;
        map.generateMipmaps = map.needsUpdate = true;
        return map;
    }

    const batches = [];
    function batch(roughness, metalness, map = null, bumpScale = 0) {
        const material = new THREE.MeshStandardMaterial({
            vertexColors: true, roughness, metalness, map, bumpMap: map, bumpScale
        });
        const data = { material, positions: [], colors: [], uv: [], indices: [] };
        batches.push(data);
        return data;
    }
    const stone = batch(.87, 0, grain(false), .085);
    const wood = batch(.56, 0, grain(true), .036);
    const metal = batch(.41, .73);
    const velvet = batch(.96, 0);
    const oak = 0x583521, walnut = 0x372219, molding = 0x77472a;
    const brass = 0xc09452, bronze = 0x88633a, iron = 0x3b3330;
    const limestone = 0xb09b7e, ashlar = 0x8e7e69, mortar = 0x54493c;

    // 墙体局部坐标以室内为正深度。所有构件直接写入按材质合并的索引网格。
    const back = (x, y, d) => [x, y, d - 20];
    const front = (x, y, d) => [-x, y, 20 - d];
    const east = (x, y, d) => [20 - d, y, x];
    const west = (x, y, d) => [d - 20, y, -x];
    const floor = (x, y, d) => [x, d - 11, -y];
    const ceiling = (x, y, d) => [x, 22 - d, y];
    let frame = floor;
    const tint = new THREE.Color();
    function face(data, points, shade = 1, vertical = false, u = 0, v = 0) {
        const start = data.positions.length / 3;
        for (const [x, y, d] of points) {
            data.positions.push(...frame(x, y, d));
            data.colors.push(tint.r * shade, tint.g * shade, tint.b * shade);
            if (data.material.map) {
                const a = vertical ? y : x, b = vertical ? x : y;
                data.uv.push(u + (a + d) / 6, v + (b + d) / (data === wood ? 2.4 : 6));
            }
        }
        for (let i = 2; i < points.length; i++) data.indices.push(start, start + i - 1, start + i);
    }
    function solid(data, color, outline, rear, depth, bevel = 0, vertical = false) {
        tint.setHex(color).multiplyScalar(.88 + .22 * sample());
        const base = outline.map(([x, y]) => [x, y, rear]);
        const rim = outline.map(([x, y]) => [x, y, depth - bevel]);
        const u = sample(), v = sample();
        const top = bevel ? outline.map(([x, y], i) => {
            const [ax, ay] = outline[(i + outline.length - 1) % outline.length];
            const [bx, by] = outline[(i + 1) % outline.length];
            const a = bevel / Math.hypot(ax - x, ay - y), b = bevel / Math.hypot(bx - x, by - y);
            return [x + (ax - x) * a + (bx - x) * b, y + (ay - y) * a + (by - y) * b, depth];
        }) : rim;
        face(data, top, 1, vertical, u, v);
        for (let i = 0; i < base.length; i++) {
            const j = (i + 1) % base.length;
            face(data, [base[i], base[j], rim[j], rim[i]], .68, vertical, u, v);
            if (bevel) face(data, [rim[i], rim[j], top[j], top[i]], .91, vertical, u, v);
        }
        face(data, base.reverse(), .7, vertical, u, v);
    }
    function block(data, color, x, y, w, h, rear, depth, bevel = 0) {
        const l = x - w / 2, r = x + w / 2, b = y - h / 2, t = y + h / 2;
        solid(data, color, [[l, b], [r, b], [r, t], [l, t]], rear, depth, bevel, h > w);
    }
    function diamond(data, color, x, y, w, h, rear, depth) {
        solid(data, color, [[x, y - h], [x + w, y], [x, y + h], [x - w, y]], rear, depth, w * .18);
    }
    function round(data, color, mesh, x, y, d, w, h, length) {
        tint.setHex(color);
        const start = data.positions.length / 3, position = mesh.attributes.position;
        for (let i = 0; i < position.count; i++) {
            data.positions.push(...frame(x + position.getX(i) * w, y + position.getY(i) * h, d + position.getZ(i) * length));
            data.colors.push(tint.r, tint.g, tint.b);
            if (data.material.map) data.uv.push(mesh.attributes.uv.getX(i), mesh.attributes.uv.getY(i) * h / 6);
        }
        for (const index of mesh.index.array) data.indices.push(start + index);
    }
    const shaft = new THREE.CylinderGeometry(1, 1, 1, 10);
    const boss = new THREE.SphereGeometry(1, 6, 4);
    const ring = new THREE.TorusGeometry(1, .105, 5, 20);

    block(stone, mortar, 0, 0, 43, 43, -1, -.1);
    const paving = [0x837566, 0x74695d, 0x8b7e6d, 0x796c5c, 0x8c806e];
    for (let x = -18; x <= 18; x += 4) {
        for (let y = -18; y <= 18; y += 4) {
            const size = 1.979, cut = 1.56;
            const tile = [[-cut,-size],[cut,-size],[size,-cut],[size,cut],
                [cut,size],[-cut,size],[-size,cut],[-size,-cut]];
            solid(stone, paving[Math.floor(sample() * paving.length)],
                tile.map(([a, b]) => [x + a, y + b]), -.15, 0, .044);
            if (x < 18 && y < 18) diamond(stone, 0x453e37, x + 2, y + 2, .404, .404, -.15, 0);
        }
    }

    function masonry(left, right, bottom, top) {
        block(stone, mortar, (left + right) / 2, (bottom + top) / 2, right - left, top - bottom, -1.2, -.14);
        const rows = Math.round((top - bottom) / 1.5), rise = (top - bottom) / rows;
        const colors = [0x9a8870, 0x95836e, 0x928574, 0xa28e74, 0x8c7c68];
        for (let row = 0; row < rows; row++) {
            let x = left;
            while (x < right) {
                const span = x === left && row % 2 ? 1.4 : 2.7 + sample() * 1.15;
                const width = right - x < span + 1.1 ? right - x : span;
                block(stone, colors[Math.floor(sample() * colors.length)], x + width / 2,
                    bottom + rise * (row + .5), width - .034, rise - .034, -.2, -.045 * sample(), .047);
                x += width;
            }
        }
    }
    for (frame of [back, front, east]) masonry(-20.5, 20.5, -11.4, 22.4);
    frame = west;
    masonry(-20.5, 3, -11.4, 22.4);
    masonry(15, 20.5, -11.4, 22.4);
    masonry(3, 15, -11.4, -5);
    masonry(3, 15, 19, 22.4);

    // 两段圆弧在拱顶相交。各层拱券共用圆心，拱石按径向分缝。
    function arch(center, spring, width, band, rear, depth, count, color) {
        const offset = width * .42;
        for (const side of [-1, 1]) {
            function point(radius, t) {
                const angle = Math.acos(offset / radius) * t;
                return [center + side * (Math.cos(angle) * radius - offset), spring + Math.sin(angle) * radius];
            }
            const r = width + offset;
            for (let i = 0; i < count; i++) {
                const a = i / count, b = (i + 1) / count;
                const wedge = [point(r, a), point(r + band, a), point(r + band, b), point(r, b)];
                solid(stone, color, side > 0 ? wedge : wedge.reverse(), rear, depth, Math.min(.042, band * .18));
            }
        }
    }
    function pillar(x, bottom, spring) {
        const height = spring - bottom;
        block(stone, ashlar, x, bottom + height / 2, 1.04, height, -.08, .46, .1);
        for (const side of [-1, 1])
            round(stone, limestone, shaft, x + side * .39, bottom + height / 2, .44, .165, height, .165);
        round(stone, 0x9f8d74, shaft, x, bottom + height / 2, .55, .315, height, .315);
        for (const side of [-1, 1]) {
            const end = side > 0 ? spring : bottom;
            block(stone, limestone, x, end - side * .16, 1.48, .32, -.08, 1, .068);
            block(stone, ashlar, x, end - side * .48, 1.24, .35, -.08, .89, .06);
            block(metal, bronze, x, end - side * .69, 1.15, .096, .18, .9, .025);
        }
    }
    function panels(left, right) {
        const span = right - left, center = (left + right) / 2, count = Math.round(span / 2.45);
        block(wood, walnut, center, -7.3, span, 7.4, -.07, .18);
        for (let i = 0; i < count; i++) {
            const width = span / count, x = left + (i + .5) * width;
            block(wood, molding, x, -7.34, width - .28, 6.05, .17, .28, .05);
            block(wood, walnut, x, -7.34, width - .47, 5.86, .27, .3);
            block(wood, oak, x, -7.34, width - .66, 5.66, .28, .42, .13);
            diamond(wood, molding, x, -7.34, .47, 1.95, .41, .5);
            diamond(wood, walnut, x, -7.34, .35, 1.53, .49, .53);
            round(metal, bronze, boss, x, -7.34, .52, .135, .135, .092);
        }
        for (const y of [-10.66, -3.99]) {
            block(wood, oak, center, y, span, .61, .16, .55, .072);
            block(metal, bronze, center, y, span, .06, .54, .57);
        }
        block(wood, molding, center, -3.57, span, .22, -.08, .7, .045);
    }
    function crest(x, y, d) {
        const outline = [[0,-2.34],[1.09,-1.45],[1.58,-.42],[1.72,1.68],[-1.72,1.68],[-1.58,-.42],[-1.09,-1.45]];
        for (const [scale, material, tone, relief] of [[1,wood,walnut,.23],[.963,metal,brass,.31],[.883,wood,0x263833,.38]]) {
            solid(material, tone, outline.map(([a,b]) => [x+a*scale,y+b*scale]), d, d+relief, .055);
        }
        for (let i = 0; i < 8; i++) {
            const angle = i * tau / 8, r = i % 2 ? .89 : 1.36;
            const point = (u,v) => [x + u*Math.cos(angle) - v*Math.sin(angle), y + u*Math.sin(angle) + v*Math.cos(angle)];
            solid(metal, brass, [point(.18,0),point(.44,-.17),point(r,0),point(.44,.17)], d+.36, d+.49, .056);
        }
        round(metal, bronze, ring, x, y, d+.48, .445, .445, .55);
        round(metal, brass, boss, x, y, d+.44, .31, .31, .21);
    }

    function standard(x, y, color) {
        block(wood, walnut, x, y+.3, 6.28, .22, .36, .68, .05);
        for (const side of [-1, 1]) {
            block(metal, bronze, x+side*2.78, y+.3, .23, .45, -.05, .77, .04);
            round(metal, brass, boss, x+side*3.17, y+.3, .52, .245, .245, .245);
        }
        // 下摆向中央垂落。织边和金线与布面共享同一条折线。
        const folds = 40;
        function edge(i, t, offset) {
            const u = i / folds, a = (u - .5) * 4.96;
            const wave = .135 * Math.sin(5*tau*u + t*.8) + .052 * Math.sin(10*tau*u);
            return [x+a, y+.36 - t * (y+3.54 - Math.abs(a)*.86), .59 + wave + t*.1 + offset];
        }
        for (let i = 0; i < folds; i++) {
            for (const [t,b] of [[0,.036],[.036,.937],[.937,.955],[.955,1]]) {
                const trim = i === 1 || i === folds-2 || t === .937 || t === 0;
                tint.setHex(trim ? 0xb58a4a : color);
                const a = edge(i,b,0), c = edge(i+1,b,0), e = edge(i+1,t,0), f = edge(i,t,0);
                const g = edge(i,b,-.05), h = edge(i+1,b,-.05), j = edge(i+1,t,-.05), k = edge(i,t,-.05);
                face(velvet, [a,c,e,f]);
                face(velvet, [h,g,k,j]);
                if (i === 0) face(velvet, [g,a,f,k]);
                if (i === folds-1) face(velvet, [c,h,j,e]);
                if (t === 0) face(velvet, [f,e,j,k]);
                if (b === 1) face(velvet, [g,h,c,a]);
            }
        }
        block(wood, walnut, x, y-4.68, .52, .54, -.05, .97);
        crest(x, y-4.68, .94);
    }

    function arcade(axes, spring, bottom, cloth) {
        for (const x of axes) pillar(x, bottom, spring);
        for (let i = 1; i < axes.length; i++) {
            const left = axes[i-1], right = axes[i], x = (left + right) / 2, width = (right - left) / 2;
            arch(x, spring, width-.53, .88, -.075, .53, 11, ashlar);
            arch(x, spring, width-.38, .23, .51, .78, 11, limestone);
            if (cloth) {
                panels(left+.46, right-.46);
                standard(x, spring+1.55, cloth);
            }
        }
    }
    frame = back;
    arcade([-19.1,-6.45,6.45,19.1], 11.92, 10.2);
    frame = east;
    arcade([-19.08,-6.7,5.86], 9.84, -11, 0x702632);
    arcade([6.4,18.6], 11.92, 10.2);
    frame = west;
    arcade([-19.08,-9.29,.5], 10.15, -11, 0x254748);
    frame = front;
    arcade([-19.08,-6.28], 9.84, -11, 0x722230);
    arcade([6.28,19.08], 9.84, -11, 0x722230);

    const spring = 1.06, radius = 6.39;
    const lintel = x => spring + Math.sqrt(radius * radius - (x + 1.89) ** 2);
    const door = [[-4.5,-11],[4.5,-11]];
    for (let i = 6; i >= -6; i--) door.push([i*.75,lintel(Math.abs(i*.75))]);
    solid(wood, walnut, door, -.06, .14, 0, true);
    for (const side of [-1, 1]) {
        pillar(side * 5.05, -11, spring);
        for (let i = 0; i < 6; i++) {
            const l = i * .75 + .013, r = l + .724;
            const plank = [[side*l,-11],[side*r,-11],[side*r,lintel(r)],[side*l,lintel(l)]];
            solid(wood, i % 2 ? 0x653b21 : oak, side > 0 ? plank : plank.reverse(), .04, .39, .039, true);
        }
        block(wood, walnut, side*.114, -2.02, .184, 17.77, .38, .51, .03);
        for (const y of [-9.32,-4.24,.72]) {
            block(metal, iron, side*2.79, y, 3.44, .37, .38, .545, .048);
            round(metal, bronze, shaft, side*4.32, y, .56, .15, .78, .15);
            diamond(metal, iron, side*1.3, y, .68, .38, .4, .57);
            for (let i = 0; i < 5; i++)
                round(metal, brass, boss, side*(1.34+.66*i), y, .56, .084, .084, .071);
            for (const sign of [-1,1]) {
                const spur = [[1.87,.07],[2.7,.11],[3.58,.94],[3.39,.98]];
                if (side * sign < 0) spur.reverse();
                solid(metal, iron, spur.map(([a,b]) => [a*side,y+b*sign]), .39, .53);
                diamond(metal, bronze, side*3.46, y+sign*.94, .19, .21, .5, .58);
            }
        }
        diamond(metal, iron, side*.8, -2.29, .53, 1.04, .39, .59);
        round(metal, brass, boss, side*.8, -2.11, .62, .215, .215, .24);
        round(metal, brass, ring, side*.8, -2.55, .78, .475, .475, .84);
        for (const y of [-10.23,-7.04,-1.07,2.03])
            for (let i = 0; i < 5; i++)
                round(metal, bronze, boss, side*(.375+.75*i), y, .39, .074, .074, .058);
    }
    arch(0, spring, 4.44, 1.23, -.09, .63, 12, limestone);
    arch(0, spring, 4.56, .21, .61, .85, 12, ashlar);
    arch(0, spring, 5.24, .27, .61, .84, 12, ashlar);
    diamond(stone, limestone, 0, 7.77, .64, 1.28, .53, .98);
    diamond(metal, brass, 0, 7.77, .28, .69, .96, 1.045);
    round(stone, ashlar, ring, 0, 13.72, .11, 3.59, 3.59, 3.55);
    round(metal, bronze, ring, 0, 13.72, .24, 3.13, 3.13, 1.02);
    for (let i = 0; i < 8; i++) {
        const angle = (i + .5) * tau / 8;
        round(stone, limestone, ring, Math.cos(angle)*2.13, 13.72+Math.sin(angle)*2.13, .18, .82, .82, 1.13);
    }
    round(stone, limestone, ring, 0, 13.72, .16, 1.14, 1.14, 1.38);
    round(metal, brass, boss, 0, 13.72, .09, .76, .76, .44);

    frame = ceiling;
    block(wood, walnut, 0, 0, 43, 43, -1, -.125);
    for (let i = 0; i < 32; i++)
        block(wood, oak, 0, i*1.25-19.375, 40.25, 1.235, -.2, 0, .04);
    for (const x of [-19.45,-9.72,0,9.72,19.45]) {
        block(wood, walnut, x, 0, .92, 40.25, -.075, .78, .095);
        for (const side of [-1,1]) block(wood, molding, x+side*.52, 0, .19, 40.25, -.05, .36, .04);
    }
    for (const y of [-19.18,-12.79,-6.4,0,6.4,12.79,19.18]) {
        block(wood, oak, 0, y, 40.25, 1.12, -.04, 1.32, .098);
        block(wood, walnut, 0, y, 40.15, .78, 1.3, 1.51, .04);
        for (const x of [-18.67,-9.72,0,9.72,18.67]) {
            block(metal, iron, x, y, .41, 1.16, .09, 1.55, .037);
            round(metal, bronze, boss, x, y, 1.54, .138, .138, .122);
        }
    }
    for (frame of [front, back, east, west]) {
        block(wood, walnut, 0, 20.65, 40, .94, -.075, .94, .08);
        block(wood, molding, 0, 20.12, 40, .21, -.085, 1.09, .05);
        block(metal, bronze, 0, 19.98, 40, .084, -.08, .94, .018);
    }

    for (const { material, positions, colors, uv, indices } of batches) {
        const geometry = new THREE.BufferGeometry();
        geometry.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
        geometry.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
        if (uv.length) geometry.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2));
        geometry.setIndex(indices);
        geometry.computeVertexNormals();
        const mesh = new THREE.Mesh(geometry, material);
        mesh.castShadow = mesh.receiveShadow = true;
        hall.add(mesh);
    }
    return hall;
}
