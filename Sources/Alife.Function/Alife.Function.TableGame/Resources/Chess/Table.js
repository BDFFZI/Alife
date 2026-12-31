function createChessTable(THREE, flipped) {
    const group = new THREE.Group();
    let seed = 1729;
    function random() {
        seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
        return seed / 4294967296;
    }

    const field = Float32Array.from({ length: 65536 }, () => random() - .5);
    function noise(x, y) {
        const left = Math.floor(x), top = Math.floor(y);
        const index = (top << 8) + left;
        x -= left;
        y -= top;
        x *= x * (3 - 2 * x);
        y *= y * (3 - 2 * y);
        const a = field[index & 65535], b = field[(index + 256) & 65535];
        return (a + (field[(index + 1) & 65535] - a) * x) * (1 - y)
            + (b + (field[(index + 257) & 65535] - b) * x) * y;
    }

    function texture(pixels, width, height) {
        const map = new THREE.DataTexture(new Uint8Array(pixels.buffer), width, height);
        map.generateMipmaps = true;
        map.minFilter = THREE.LinearMipmapLinearFilter;
        map.magFilter = THREE.LinearFilter;
        map.anisotropy = 4;
        map.needsUpdate = true;
        return map;
    }

    // 同一张线性贴图的 RGB 分别存高度、粗糙度和金属度。
    function surface(width, height, bumpScale, paint) {
        const color = new Uint8ClampedArray(width * height * 4);
        const finish = new Uint8ClampedArray(color.length);
        paint(color, finish);
        const map = texture(color, width, height);
        map.colorSpace = THREE.SRGBColorSpace;
        const detail = texture(finish, width, height);
        return new THREE.MeshStandardMaterial({
            map, bumpMap: detail, bumpScale, roughnessMap: detail, metalnessMap: detail, metalness: 1
        });
    }

    function marble() {
        const size = 1152;
        return surface(size, size, .003, (color, finish) => {
            for (let row = 0, index = 0; row < size; row++) {
                for (let column = 0; column < size; column++, index += 4) {
                    const x = column / 144, z = row / 144;
                    const file = x | 0, rank = z | 0;
                    const dark = (file + rank) & 1;
                    const u = x + 31 * rank, v = z + 17 * file;
                    const cloud = noise(u * 3, v * 3);
                    const dust = noise(u * 63, v * 63);
                    const folds = .55 * noise(u * 6, v * 6) + .21 * noise(u * 15, v * 15)
                        + .08 * noise(u * 32, v * 32) + .045 * dust;
                    const stone = noise(1.6 * u + folds, v * 2.8 - u * 1.7 + folds) + .24 * cloud;
                    const vein = 1 / (1 + 1400 * stone * stone);
                    const grain = random() - .5;
                    const light = cloud * 27 + folds * 18 + dust * 10 + grain * 8 + field[rank * 8 + file] * 13;
                    const edge = Math.min(x - file, file + 1 - x, z - rank, rank + 1 - z);
                    const polish = .78 + .22 * Math.min(1, edge * 80);
                    const tint = dark ? light + vein * (31 + 36 * cloud) : light - vein * 32;
                    color[index] = (dark ? 27 + tint : 223 + tint * .73) * polish;
                    color[index + 1] = (dark ? 64 + tint * .96 : 204 + tint * .92) * polish;
                    color[index + 2] = (dark ? 56 + tint * .82 : 168 + tint) * polish;
                    color[index + 3] = 255;
                    finish[index] = 128 + dust * 11 + grain * 8 - vein * 9;
                    finish[index + 1] = 76 + light * .55 + vein * 18;
                    finish[index + 3] = 255;
                }
            }
        });
    }

    const railWidth = 2304, railHeight = 192;
    function inlay() {
        const canvas = document.createElement('canvas');
        canvas.width = railWidth;
        canvas.height = railHeight * 4;
        const brush = canvas.getContext('2d');
        brush.fillStyle = brush.strokeStyle = 'white';
        brush.font = 'bold 84px Georgia, "Times New Roman", serif';
        brush.textAlign = 'center';
        brush.lineWidth = 2.4;
        const leaf = new Path2D('M0 0 Q-11 -12 0 -28 Q11 -12 0 0 M-2 -2 C-19 -20 -26 -3 -17 -3 C-22 -10 -10 -9 -2 -2');
        const tendril = new Path2D('M0 0 C22 -26 54 22 74 0 C85 -16 54 -20 57 -6 Q60 1 65 -6');
        const bud = new Path2D('M17 0 Q29 -13 44 0 Q29 13 17 0 M43 0 L49 -3 L56 0 L49 3 Z');
        for (let side = 0; side < 4; side++) {
            brush.save();
            brush.translate(railWidth / 2, side * railHeight);
            for (const [y, width] of [[7, 9], [18, 2], [100, 2], [105, 5], [120, 6], [137, 2], [165, 3], [177, 5]]) {
                brush.fillRect(-1152, y, 2304, width);
            }
            brush.translate(0, 60);
            for (let i = 0; i < 8; i++) {
                const reversed = (side === 1 || side === 2) !== flipped;
                const label = (side % 2 ? '12345678' : 'abcdefgh')[reversed ? 7 - i : i];
                brush.save();
                brush.translate((i - 3.5) * 256, 0);
                brush.rotate(-side * Math.PI / 2);
                const bounds = brush.measureText(label);
                brush.fillText(label, 0, (bounds.actualBoundingBoxAscent - bounds.actualBoundingBoxDescent) / 2);
                brush.restore();
            }
            for (let i = -3; i <= 3; i++) {
                brush.save();
                brush.translate(i * 256, 0);
                for (let turn = 0; turn < 2; turn++) {
                    brush.fill(leaf);
                    brush.stroke(tendril);
                    brush.fill(bud);
                    brush.rotate(Math.PI);
                }
                brush.restore();
            }
            for (const end of [-1, 1]) {
                brush.save();
                brush.translate(end * 1080, 0);
                for (let petal = 0; petal < 8; petal++) {
                    brush.rotate(Math.PI / 4);
                    brush.save();
                    brush.translate(0, -9);
                    brush.fill(leaf);
                    brush.restore();
                }
                brush.beginPath();
                brush.arc(0, 0, 39, 0, Math.PI * 2);
                brush.stroke();
                brush.beginPath();
                brush.arc(0, 0, 6, 0, Math.PI * 2);
                brush.fill();
                brush.restore();
            }
            brush.restore();
        }
        return brush.getImageData(0, 0, canvas.width, canvas.height).data;
    }

    // 各块橡木独立取材，沿树结弯曲。边框贴面沿长边取同一批木纹。
    const oakWidth = 1152, oakHeight = 864;
    const lumber = new Float32Array(oakWidth * oakHeight);
    for (let row = 0; row < oakHeight; row++) {
        const plank = Math.floor(row / 108);
        const z = row / 72;
        const knot = 8 + field[plank + 30] * 14;
        const dz = z - (plank + .5) * 1.5 - field[plank + 20];
        for (let column = 0; column < oakWidth; column++) {
            const x = column / 72, u = x + 47 * plank;
            const dx = x - knot;
            const radius = dx * dx * .28 + dz * dz;
            const warp = noise(u * .55, z * 2);
            const grain = z + .1 * warp + .18 * noise(u * .21, z * .9)
                + .025 * dz / (.018 + radius) + .006 * noise(u * 5, z * 17);
            const rings = Math.sin(grain * 87 + noise(u * .75, z * 6) * 3);
            const fiber = noise(u * 3, grain * 80);
            const pore = Math.max(0, noise(u * 11, grain * 160) - .22) * 135;
            lumber[row * oakWidth + column] = 18 * (random() - .5) + warp * 25 + 36 * fiber
                + 26 * noise(u, grain * 16) + 11 * rings - pore - 46 / (1 + 95 * radius);
        }
    }

    function timber(rails) {
        const width = rails ? railWidth : oakWidth, height = rails ? railHeight * 4 : oakHeight;
        const gold = rails ? inlay() : null;
        return surface(width, height, rails ? .006 : .014, (color, finish) => {
            for (let row = 0, index = 0; row < height; row++) {
                const seam = Math.min(row % 108, 107 - row % 108);
                const plankShade = 1 + field[Math.floor(row / 108)] * .22 - .55 / (1 + seam * seam);
                const dz = Math.max(0, Math.abs(row / 72 - 6) - 4.42);
                for (let column = 0; column < width; column++, index += 4) {
                    const grain = lumber[row * oakWidth + (rails ? column >> 1 : column)];
                    const metal = rails ? gold[index + 3] / 255 : 0;
                    const patina = field[(row * width + column) & 65535] * 32;
                    const tone = grain * (1 - metal) + patina * metal;
                    let shade = 1;
                    if (rails === false) {
                        const dx = Math.max(0, Math.abs(column / 72 - 8) - 4.42);
                        const distance = Math.sqrt(dx * dx + dz * dz);
                        shade = plankShade * (1 - .8 / (1 + 6 * distance + 23 * distance * distance));
                    }
                    const wood = shade * (1 - metal);
                    color[index] = ((rails ? 85 : 82) + grain) * wood + (236 + patina) * metal;
                    color[index + 1] = ((rails ? 35 : 48) + grain * .65) * wood + (183 + patina) * metal;
                    color[index + 2] = ((rails ? 22 : 28) + grain * .43) * wood + (95 + patina) * metal;
                    color[index + 3] = 255;
                    finish[index] = 100 + .72 * tone + 104 * metal;
                    finish[index + 1] = (rails ? 105 : 158) - tone * .65 - metal * 28;
                    finish[index + 2] = metal * 178;
                    finish[index + 3] = 255;
                }
            }
        });
    }

    const positions = [], uvs = [], indices = [];
    function quad(...corners) {
        const start = positions.length / 3;
        for (const [x, y, z, u, v] of corners) {
            positions.push(x, y, z);
            uvs.push(u, v);
        }
        indices.push(start, start + 1, start + 2, start, start + 2, start + 3);
    }

    function addMesh(material) {
        const geometry = new THREE.BufferGeometry();
        geometry.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
        geometry.setAttribute('uv', new THREE.Float32BufferAttribute(uvs, 2));
        geometry.setIndex(indices.slice());
        geometry.computeVertexNormals();
        const mesh = new THREE.Mesh(geometry, material);
        mesh.receiveShadow = true;
        mesh.castShadow = true;
        group.add(mesh);
        positions.length = uvs.length = indices.length = 0;
    }

    // 从 +Z 起绕四边扫出截面，拼角处两条木纹各自沿边延伸。
    function molding(profile, vertex) {
        for (let side = 0; side < 4; side++) {
            for (let i = 1; i < profile.length; i++) {
                const inner = profile[i - 1], outer = profile[i];
                quad(vertex(side, -1, inner), vertex(side, -1, outer),
                    vertex(side, 1, outer), vertex(side, 1, inner));
            }
        }
    }

    function rotate(side, x, z) {
        return [[x, z], [-z, x], [-x, -z], [z, -x]][side];
    }

    for (let row = 0; row < 8; row++) {
        for (let column = 0; column < 8; column++) {
            function tile(x, y, z) {
                const u = column + .5 + x, v = row + .5 + z;
                return [u - 4, y, v - 4, u / 8, v / 8];
            }
            const edge = .49;
            quad(tile(-edge, 0, -edge), tile(-edge, 0, edge), tile(edge, 0, edge), tile(edge, 0, -edge));
            molding([[edge, 0], [.5, -.009]], (side, end, [radius, y]) => {
                const [x, z] = rotate(side, end * radius, radius);
                return tile(x, y, z);
            });
        }
    }
    addMesh(marble());

    // 半径、高度、嵌丝纹理行。上下唇边突出，中间腰线内收。
    molding([
        [4, -.009, 4], [4.012, .009, 7], [4.022, .014, 10], [4.043, .014, 15],
        [4.056, .005, 18], [4.375, .005, 100], [4.396, .018, 105], [4.414, .018, 110],
        [4.468, .003, 115], [4.5, -.044, 120], [4.5, -.075, 126], [4.487, -.092, 129],
        [4.443, -.125, 134], [4.424, -.149, 137], [4.424, -.32, 165], [4.447, -.345, 168],
        [4.447, -.365, 171], [4.475, -.39, 177], [4.488, -.415, 181], [4.488, -.45, 185],
        [4.439, -.5, 190]
    ], (side, end, [radius, y, line]) => {
        const tangent = end * radius;
        const [x, z] = rotate(side, tangent, radius);
        return [x, y, z, .5 + tangent / 9, (side + line / railHeight) / 4];
    });
    addMesh(timber(true));

    function oak(x, y, z) {
        return [x, y, z, .5 + x / 16, .5 + z / 12];
    }
    quad(oak(-7.94, -.5, -5.94), oak(-7.94, -.5, 5.94), oak(7.94, -.5, 5.94), oak(7.94, -.5, -5.94));
    molding([[5.94, -.5], [5.98, -.514], [6, -.552], [6, -.95], [5.955, -1]], (side, end, [radius, y]) => {
        const tangent = end * (side % 2 ? radius : radius + 2);
        const [x, z] = rotate(side, tangent, side % 2 ? radius + 2 : radius);
        return [x, y, z, .5 + tangent / 16, .02 + (-y - .5) / 12];
    });
    quad(oak(-7.955, -1, -5.955), oak(7.955, -1, -5.955), oak(7.955, -1, 5.955), oak(-7.955, -1, 5.955));
    addMesh(timber(false));
    return group;
}
