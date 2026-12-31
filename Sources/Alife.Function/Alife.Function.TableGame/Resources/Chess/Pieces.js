function createChessPieces(THREE) {
    const tau = Math.PI * 2;
    const { sin, cos } = Math;

    // Periodic grain keeps the veins continuous across the turner's seam.
    function stone(white) {
        const size = 256;
        const pixels = new Uint8Array(size * size * 4);
        let seed = 107;
        for (let y = 0; y < size; y++) {
            for (let x = 0; x < size; x++) {
                const u = x * tau / size, v = y * tau / size;
                const warp = sin(3 * u + 2 * v) + .35 * sin(7 * u - 5 * v) + .12 * sin(21 * u + v);
                const phase = white ? 18 * u + 2 * v + 4 * warp : 3 * u - 5 * v + 1.7 * warp;
                const vein = Math.pow(.5 + .5 * sin(phase), white ? 6 : 24);
                seed = (Math.imul(1664525, seed) + 1013904223) >>> 0;
                const grain = seed / 4294967296;
                const value = white ? 232 - 18 * vein + 9 * warp + 8 * grain : 23 + 23 * vein + 5 * warp + 5 * grain;
                const i = (y * size + x) * 4;
                pixels[i] = value;
                pixels[i + 1] = white ? value * .91 : value + 3;
                pixels[i + 2] = white ? value * .74 : value * 1.25 + 8;
                pixels[i + 3] = 255;
            }
        }
        const map = new THREE.DataTexture(pixels, size, size);
        map.colorSpace = THREE.SRGBColorSpace;
        map.wrapS = map.wrapT = THREE.RepeatWrapping;
        map.generateMipmaps = true;
        map.minFilter = THREE.LinearMipmapLinearFilter;
        map.magFilter = THREE.LinearFilter;
        map.needsUpdate = true;
        return new THREE.MeshPhysicalMaterial({
            map, vertexColors: true, roughness: white ? .34 : .22, metalness: white ? .02 : .13,
            clearcoat: white ? .23 : .48, clearcoatRoughness: .21
        });
    }

    const gilt = new THREE.MeshStandardMaterial({ color: 0xf5bc63, vertexColors: true, metalness: .79, roughness: .25 });
    function jewel(color) {
        return new THREE.MeshPhysicalMaterial({
            color, emissive: color, emissiveIntensity: .17, metalness: .32, roughness: .14, clearcoat: 1
        });
    }
    const white = [stone(true), gilt, jewel(0xcb183f)];
    const black = [stone(false), gilt, jewel(0x21bddd)];

    // Bake local transforms once, preserving indexed vertices and the three material batches.
    function merge(parts) {
        const positions = [], normals = [], uvs = [], colors = [], indices = [];
        for (const [geometry, tone] of parts) {
            const offset = positions.length / 3;
            const { position, normal, uv } = geometry.attributes;
            for (let i = 0; i < position.count; i++) {
                positions.push(position.getX(i), position.getY(i), position.getZ(i));
                normals.push(normal.getX(i), normal.getY(i), normal.getZ(i));
                uvs.push(uv.getX(i), uv.getY(i));
                colors.push(tone, tone, tone);
            }
            if (geometry.index) {
                for (const index of geometry.index.array) indices.push(offset + index);
            } else {
                for (let i = 0; i < position.count; i++) indices.push(offset + i);
            }
        }
        const mesh = new THREE.BufferGeometry();
        mesh.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
        mesh.setAttribute('normal', new THREE.Float32BufferAttribute(normals, 3));
        mesh.setAttribute('uv', new THREE.Float32BufferAttribute(uvs, 2));
        mesh.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
        mesh.setIndex(indices);
        return mesh;
    }

    function model(symbol) {
        const body = [], metal = [], gems = [];
        const add = (batch, geometry, tone = 1) => batch.push([geometry, tone]);
        function turn(batch, profile, segments = 40, tone = 1) {
            const points = profile.map(([radius, y]) => new THREE.Vector2(radius, y));
            const geometry = new THREE.LatheGeometry(points, segments);
            add(batch, geometry, tone);
            return geometry;
        }
        function band(y, radius, thickness, tone = 1) {
            add(metal, new THREE.TorusGeometry(radius, thickness, 6, 40).rotateX(Math.PI / 2).translate(0, y, 0), tone);
        }
        function bead(batch, x, y, z, radius, segments = 10) {
            add(batch, new THREE.SphereGeometry(radius, segments, Math.ceil(segments * .65)).translate(x, y, z));
        }
        function wire(points, radius, tone = 1) {
            const curve = new THREE.CatmullRomCurve3(points.map(point => new THREE.Vector3(...point)));
            add(metal, new THREE.TubeGeometry(curve, points.length * 3, radius, 6), tone);
        }
        function relief(batch, outline, thickness, bevel) {
            const shape = new THREE.Shape(outline.map(([x, y]) => new THREE.Vector2(x, y)));
            const geometry = new THREE.ExtrudeGeometry(shape, {
                depth: thickness, bevelSize: bevel, bevelThickness: bevel, bevelSegments: 2
            });
            add(batch, geometry);
            return geometry;
        }

        const width = { K: .39, Q: .38, R: .368, B: .35, N: .363, P: .33 }[symbol];
        const foot = symbol === 'P' ? .185 : .233;
        turn(body, [[0,0],[.9,0],[.96,.03],[.997,.12],[1,.2],[.984,.28],[.93,.33],
            [.91,.4],[.93,.44],[.91,.54],[.86,.65],[.77,.72],[.74,.78],[.77,.84],[.74,.94],
            [.66,1],[0,1]].map(([r,h]) => [r * width, h * foot]));
        band(foot * .18, width, .009, .7);
        band(foot * .355, width * .938, .016);
        band(foot * .77, width * .757, .009);

        // Axial fluting on the turned neck, tapering out at the collars.
        function stem(top) {
            const lathe = turn(body, [[0,0],[.69,0],[.62,.06],[.5,.16],[.414,.31],[.355,.53],
                [.351,.71],[.383,.86],[.444,.94],[.49,1],[0,1]].map(([r,h]) => [r * width, foot + (top - foot) * h]), 48);
            const vertices = lathe.attributes.position;
            for (let i = 0; i < vertices.count; i++) {
                const x = vertices.getX(i), y = vertices.getY(i), z = vertices.getZ(i);
                const factor = 1 + .057 * cos(12 * Math.atan2(x,z)) * sin(Math.PI * (y - foot) / (top - foot));
                vertices.setXYZ(i, x * factor, y, z * factor);
            }
            lathe.computeVertexNormals();
            const collar = width * .60;
            turn(body, [[0,top-.02],[collar*.77,top-.02],[collar,top+.008],[collar,top+.035],
                [collar*.88,top+.054],[0,top+.054]]);
            band(top+.01, collar, .012);
            band(top-.031, width*.443, .01, .72);
        }

        if (symbol === 'P') {
            stem(.354);
            bead(body, 0, .555, 0, .185, 24);
        }
        if (symbol === 'K') {
            stem(.799);
            turn(body, [[0,.838],[.169,.838],[.19,.88],[.241,.935],[.253,.992],[.244,1.032],
                [.208,1.053],[.126,1.077],[.116,1.118],[0,1.118]]);
            band(.916,.231,.013,.68);
            band(1.04,.23,.015);
            band(1.105,.118,.015);
            for (let i = 0; i < 8; i++) {
                const a = i * tau / 8;
                bead(gems, .252*sin(a), .981, .252*cos(a), .033);
            }
            relief(metal, [[-.039,1.106],[.039,1.106],[.036,1.229],[.13,1.215],[.13,1.298],[.036,1.284],
                [.049,1.411],[-.049,1.411],[-.036,1.284],[-.13,1.298],[-.13,1.215],[-.036,1.229]],
                .059,.01).translate(0,0,-.0295);
            for (const side of [-1,1]) bead(gems,0,1.257,side*.041,.032);
        }
        if (symbol === 'Q') {
            stem(.753);
            turn(body, [[0,.79],[.17,.79],[.211,.873],[.23,.948],[.23,1.008],[.201,1.027],[0,1.027]]);
            band(.898,.22,.012,.7);
            band(.969,.239,.016);
            bead(body,0,1.084,0,.146,24);
            bead(metal,0,1.235,0,.045);
            bead(gems,0,1.278,0,.034);
            for (let i = 0; i < 10; i++) {
                const a = i * tau / 10;
                relief(body, [[-.057,.958],[.057,.958],[.068,1.035],[0,1.229],[-.068,1.035]],.032,.009)
                    .translate(0,-.96,.20).rotateX(.32).translate(0,1.019,0).rotateY(a);
                bead(metal,.275*sin(a),1.21,.275*cos(a),.033);
                bead(gems,.22*sin(a),1.017,.22*cos(a),.022);
            }
        }
        if (symbol === 'R') {
            turn(body, [[0,.228],[.249,.228],[.237,.292],[.209,.437],[.203,.64],[.213,.692],
                [.258,.734],[.288,.75],[.295,.784],[.295,.845],[.282,.855],[0,.855]]);
            band(.28,.241,.013,.66);
            band(.703,.229,.017);
            band(.794,.294,.013);
            band(.854,.161,.01,.72);
            for (let i = 0; i < 8; i++) {
                const a = i * tau / 8;
                relief(body, [[-.064,.284],[.064,.284],[.048,.182],[-.048,.182]],.116,.009)
                    .rotateX(-Math.PI/2).translate(0,.851,0).rotateY(a);
                relief(metal, [[-.027,.414],[.027,.414],[.025,.533],[0,.568],[-.025,.533]],.019,.003)
                    .translate(0,0,.195).rotateY(a);
                relief(gems, [[-.012,.43],[.012,.43],[.012,.527],[0,.543],[-.012,.527]],.006,.002)
                    .translate(0,0,.216).rotateY(a);
            }
        }

        // Join horizontal sculpting sections, with a continuous UV seam.
        function loft(rows, segments, sample) {
            const positions = [], uvs = [], indices = [];
            for (let i = 0; i < rows.length; i++) {
                for (let j = 0; j <= segments; j++) {
                    positions.push(...sample(rows[i], j / segments));
                    uvs.push(j / segments, i / (rows.length - 1));
                    if (i && j) {
                        const k = i * (segments + 1) + j, prev = k - segments - 1;
                        indices.push(prev-1, prev, k, prev-1, k, k-1);
                    }
                }
            }
            const geometry = new THREE.BufferGeometry();
            geometry.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
            geometry.setAttribute('uv', new THREE.Float32BufferAttribute(uvs, 2));
            geometry.setIndex(indices);
            geometry.computeVertexNormals();
            add(body, geometry);
            return geometry;
        }

        if (symbol === 'B') {
            stem(.648);
            turn(body, [[0,.68],[.146,.68],[.192,.737],[.21,.795],[.211,.83],[0,.83]]);
            // Split the mitre along a slanted plane and close both cut surfaces.
            for (const side of [-1,1]) {
                const rows = [[.828,.211],[.875,.207],[.936,.182],[1.02,.128]];
                const slope = (.128-.049)/(1.112-1.02);
                const dy = (.128 - .71*(1.02-.83) + .098 - side*.019) / (slope+.71);
                rows.push([1.02+dy,.128-slope*dy]);
                const cut = rows.map(([y,r]) => {
                    const x = (y-.83)*.71-.098 + side*.019;
                    return [x,y,Math.sqrt(Math.max(0,r*r-x*x))];
                });
                if (side < 0) rows.push([1.112,.049],[1.126,.001]);
                loft(rows, 32, ([y,r], t) => {
                    const edge = Math.min(1, Math.max(-1, (side * ((y-.83)*.71-.098) + .019) / r));
                    const arc = Math.acos(edge);
                    const a = (2*t-1)*arc;
                    return [side*r*cos(a),y,-side*r*sin(a)];
                });
                loft(cut, 1, ([x,y,d],t) => [x,y,side*(2*t-1)*d]);
                if (side < 0) {
                    const rim = cut.concat(cut.slice(0,-1).reverse().map(([x,y,d]) => [x,y,-d]));
                    wire(rim,.008);
                }
            }
            band(.778,.205,.012);
            bead(metal,0,1.134,0,.054);
            bead(gems,0,1.177,0,.028);
        }

        if (symbol === 'N') {
            turn(body, [[0,.225],[.271,.225],[.293,.27],[.282,.303],[0,.303]]);
            band(.276,.29,.012);
            const section = ([y,x,front,back],t) => [x*sin(t*tau), y, (back+front+(back-front)*cos(t*tau))*.5];
            loft([[.294,.201,-.217,.222],[.335,.211,-.225,.241],[.425,.193,-.158,.254],
                [.56,.152,-.037,.261],[.672,.135,-.023,.252],[.791,.143,-.115,.209],
                [.908,.131,-.156,.129],[.982,.093,-.141,.061],[1,.002,-.064,-.062]], 24, section);
            loft([[.541,.009,-.32,-.31],[.552,.061,-.379,-.268],[.584,.085,-.418,-.234],
                [.639,.089,-.429,-.171],[.704,.091,-.392,-.046],[.758,.116,-.341,.038],
                [.824,.147,-.292,.083],[.878,.149,-.247,.069],[.945,.129,-.198,.041],
                [.981,.092,-.153,.012],[1,.002,-.078,-.076]], 24, section);
            for (const side of [-1,1]) {
                loft([[.903,.057,-.143,-.011],[1.006,.049,-.168,-.048],[1.087,.026,-.178,-.122],[1.124,.002,-.177,-.17]],
                    12, section).translate(side*.085,0,0);
                bead(metal,side*.126,.854,-.181,.038);
                bead(gems,side*.15,.854,-.188,.022);
                bead(metal,side*.071,.644,-.383,.018);
                wire([[side*.071,.67,-.388],[side*.096,.63,-.319],[side*.074,.56,-.268]],.013);
                wire([[side*.095,.618,-.31],[side*.121,.716,-.194],[side*.161,.776,-.066],
                    [side*.155,.864,-.022],[side*.113,.965,.005]],.012);
                bead(metal,side*.164,.776,-.066,.032);
                wire([[side*.158,.773,-.063],[side*.15,.63,.024],[side*.184,.475,.045],[side*.202,.387,-.032]],.009,.74);
                bead(metal,side*.198,.387,-.032,.021);
            }
            for (let i = 0; i < 8; i++) {
                const a = i*.218;
                relief(metal, [[0,-.011],[.043,.092],[.163,.019],[.136,-.01],[.207,-.106],[.092,-.063]],.085,.012)
                    .translate(0,0,-.0425).rotateZ(-a*.72).rotateY(-Math.PI/2)
                    .translate(0,.58+.374*cos(a)-.012*i,.005+.215*sin(a));
            }
        }

        return [body,metal,gems].filter(batch => batch.length).map(merge);
    }

    const pieces = {};
    for (const symbol of 'KQRBNP') pieces[symbol] = model(symbol);
    return symbol => {
        const kind = symbol.toUpperCase();
        const materials = kind === symbol ? white : black;
        const piece = new THREE.Group();
        pieces[kind].forEach((geometry, index) => {
            const mesh = new THREE.Mesh(geometry, materials[index]);
            mesh.castShadow = mesh.receiveShadow = true;
            piece.add(mesh);
        });
        if (kind === 'N') piece.rotation.y = (kind === symbol ? 0 : Math.PI) - .34;
        return piece;
    };
}
