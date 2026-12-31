function createWorld(THREE, scene, root, kit) {
    const T = THREE, pi = Math.PI, tau = 2 * pi;
    const {sin, cos} = Math, {smoothstep, clamp} = T.MathUtils;
    const vector = (x, y, z) => new T.Vector3(x, y, z);
    const canvas = root.querySelector('.tg-canvas');
    const finish = (color, roughness, metalness = 0, extra = {}) =>
        new T.MeshStandardMaterial({color, roughness, metalness, ...extra});
    const brass = finish(0xf5af51, .25, .78);
    const bronze = finish(0xb96d30, .37, .72);
    const black = finish(0x170e16, .31, .28);
    const silver = finish(0xe3ded0, .25, .73);
    const red = finish(0x8d1123, .37, .1);
    const bulb = new T.MeshBasicMaterial({color: new T.Color(5, 2.5, .75)});
    const neon = new T.MeshBasicMaterial({color: new T.Color(5, 1.2, .24)});
    const lit = finish(0xfdb247, .3, .4, {emissive: 0xff9726, emissiveIntensity: 1.2});
    let seed = 1927;
    const random = () => (seed = Math.imul(1664525, seed) + 1013904223 >>> 0) / 4294967296;

    function add(parent, object, x, y, z) {
        parent.add(object);
        object.position.set(x, y, z);
        return object;
    }
    const group = (parent, x = 0, y = 0, z = 0) => add(parent, new T.Group(), x, y, z);
    const mesh = (parent, geo, mat, x, y, z) => add(parent, new T.Mesh(geo, mat), x, y, z);
    const box = (p, m, x, y, z, w, h, d) => mesh(p, new T.BoxGeometry(w, h, d), m, x, y, z);
    const drum = (p, m, x, y, z, r, height, top = r, sides = 32) =>
        mesh(p, new T.CylinderGeometry(top, r, height, sides), m, x, y, z);
    function bead(p, m, x, y, z, w, h = w, d = w) {
        const obj = mesh(p, new T.SphereGeometry(1, w > .25 ? 10 : 7, 5), m, x, y, z);
        obj.scale.set(w, h, d);
        return obj;
    }
    function rim(p, m, x, y, z, r, width, segments = 48) {
        const obj = mesh(p, new T.TorusGeometry(r, width, 6, segments), m, x, y, z);
        obj.rotation.x = pi / 2;
        return obj;
    }
    function lathe(p, m, x, y, z, profile, segments = 48) {
        return mesh(p, new T.LatheGeometry(profile.map(([r, h]) => new T.Vector2(r, h)), segments), m, x, y, z);
    }
    function line(p, m, radius, ...points) {
        const start = vector(...points[0]), end = vector(...points[1]);
        if (points.length === 2) {
            const center = start.clone().lerp(end, .5);
            const rod = drum(p, m, center.x, center.y, center.z, radius, start.distanceTo(end), radius, 8);
            rod.quaternion.setFromUnitVectors(vector(0, 1, 0), end.sub(start).normalize());
            return rod;
        }
        const curve = new T.CatmullRomCurve3(points.map(point => vector(...point)));
        return mesh(p, new T.TubeGeometry(curve, 4 * points.length, radius, 7), m, 0, 0, 0);
    }
    function grain(wood) {
        const map = kit.texture(256, 256, (ctx, w, h) => {
            const pixels = ctx.createImageData(w, h);
            for (let y = 0, i = 0; y < h; y++) for (let x = 0; x < w; x++, i += 4) {
                const wave = y + 4 * sin(tau * x / w + sin(y * .15)) + 1.5 * sin(tau * x / 64);
                const value = wood ? 182 + 29 * sin(wave * .5) + 18 * cos(wave * 2.2) + 25 * random()
                    : 165 + 86 * random() + 9 * sin((x + y) * pi / 2);
                pixels.data.fill(value, i, i + 3);
                pixels.data[i + 3] = 255;
            }
            ctx.putImageData(pixels, 0, 0);
        });
        map.wrapS = map.wrapT = T.RepeatWrapping;
        map.repeat.set(wood ? 3 : 6, wood ? 1 : 6);
        return map;
    }
    const oak = grain(true), weave = grain(false);
    const timber = finish(0x853521, .33, .06, {map: oak});
    const velvet = finish(0xb70d2c, .87, 0, {map: weave});
    const felt = finish(0x136664, .92, 0, {map: weave});
    const leather = finish(0x48101c, .42, 0, {map: weave});
    const shadowMap = kit.texture(128, 128, ctx => {
        const gradient = ctx.createRadialGradient(64, 64, 0, 64, 64, 64);
        gradient.addColorStop(0, '#13070ed0');
        gradient.addColorStop(.62, '#140711a0');
        gradient.addColorStop(1, '#14071100');
        ctx.fillStyle = gradient;
        ctx.fillRect(0, 0, 128, 128);
    });
    const contact = new T.MeshBasicMaterial({map: shadowMap, depthWrite: false, transparent: true});
    function shade(parent, x, y, z, size) {
        const obj = mesh(parent, new T.PlaneGeometry(size, size), contact, x, y, z);
        obj.rotation.x = -pi / 2;
        return obj;
    }

    // Polished rail, recessed baize and scalloped inlay.
    const table = group(scene);
    drum(table, felt, 0, -.08, 0, 4.86, .16, 4.86, 112).receiveShadow = true;
    drum(table, timber, 0, -.45, 0, 5.09, .66, 5.27, 112);
    drum(table, black, 0, -1.95, 0, 1.07, 2.45, 1.55);
    rim(table, brass, 0, -.68, 0, 5.12, .05, 112);
    rim(table, leather, 0, -.06, 0, 5.035, .203, 112);
    for (const [r, h, width] of [[5.26,-.09,.042],[4.85,.028,.032],[4.68,0,.019],[4.57,0,.009],[4.25,0,.011]])
        rim(table, brass, 0, h, 0, r, width, 112);
    for (let i = 0; i < 48; i++) {
        const turn = group(table);
        turn.rotation.y = tau * i / 48;
        bead(turn, brass, 0, .14, 5.04, .043, .022, .043);
        box(turn, bronze, 0, .002, 4.4, .129, .007, .129).rotation.y = pi / 4;
        for (const sign of [-1,1])
            line(turn, bronze, .009, [sign * .095,.002,4.53], [sign * .29,.002,4.31]);
    }
    for (const sign of [-1,1]) {
        for (let stack = 0; stack < 3; stack++) {
            const x = sign * (2.02 + stack * .5), z = 2.86 - stack * .43;
            shade(table, x, .008, z, .92);
            const chips = group(table, x, 0, z);
            const enamel = [red, black, felt][stack];
            for (let i = 0; i <= [2,5,1][stack]; i++) {
                const chip = group(chips, random() * .035, .044 + i * .087, random() * .03);
                chip.rotation.y = random();
                drum(chip, enamel, 0, 0, 0, .295, .084, .295, 24).castShadow = true;
                for (let j = 0; j < 6; j++) {
                    const stripe = group(chip);
                    stripe.rotation.y = j * pi / 3;
                    box(stripe, brass, 0, 0, .255, .089, .086, .079);
                }
            }
            rim(chips, brass, 0, chips.children.at(-1).position.y + .042, 0, .175, .012, 24);
        }
    }
    kit.batch(table);

    function cup(index) {
        const shell = group(scene);
        const enamel = finish([0x164f87, 0xad1426, 0x087061][index], .31, .2, {
            map: weave
        });
        lathe(shell, enamel, 0, 0, 0, [[1,.045],[1,.125],[.77,1.89],[.747,1.966],[.68,2.005],[0,2.005]]);
        lathe(shell, black, 0, 0, 0, [[0,1.84],[.655,1.84],[.892,.045],[1,.045]]);
        lathe(shell, brass, 0, 0, 0, [[.888,.067],[.888,.015],[.92,0],[1.005,.005],[1.028,.054],[1.028,.122],[1,.157],[.98,.157]]);
        for (const [radius,y,width] of [[.988,.19,.021],[.957,.39,.014],[.801,1.64,.019],[.785,1.77,.034],
            [.77,1.905,.052],[.733,1.992,.03],[.635,2.01,.012],[.365,2.02,.022]])
            rim(shell, brass, 0, y, 0, radius, width);
        drum(shell, black, 0, 2.021, 0, .353, .035);
        for (let i = 0; i < 24; i++) {
            const panel = group(shell);
            panel.rotation.y = tau * (i + .5) / 24;
            bead(panel, brass, 0, .287, .983, .036);
            line(panel, brass, .014, [0,.39,.973], [.104,.63,.929]);
            line(panel, brass, .014, [0,.39,.973], [-.104,.63,.929]);
            const ray = box(panel, brass, 0, 2.01, .49, i % 2 ? .023 : .048, .021, i % 2 ? .142 : .235);
            ray.rotation.y = .15;
            if (Math.abs(cos(panel.rotation.y)) < .8) {
                box(panel, bronze, 0, 1.01, .89, .04, 1.23, .032).rotation.x = -.13;
                bead(panel, brass, 0, 1.35, .846, .056, .143, .043).rotation.x = -.13;
            }
        }
        function numeral(p, scale) {
            for (let i = 0; i <= index; i++) {
                const x = (i - index / 2) * .155;
                box(p, brass, x * scale, 0, .01, .069 * scale, .416 * scale, .047);
                for (const sign of [-1,1])
                    box(p, brass, x * scale, sign * .207 * scale, .01, .129 * scale, .038 * scale, .047);
            }
        }
        const lid = group(shell, 0, 2.045, 0);
        lid.rotation.x = -pi / 2;
        numeral(lid, .81);
        for (const side of [-1,1]) {
            const badge = group(shell, 0, 1.035, side * .884);
            badge.rotation.set(-side * .13, side < 0 ? pi : 0, 0);
            const frame = box(badge, brass, 0, 0, -.034, .765, .765, .072);
            frame.rotation.z = pi / 4;
            drum(badge, black, 0, 0, .003, .432, .078).rotation.x = pi / 2;
            rim(badge, brass, 0, 0, .04, .412, .031, 32).rotation.x = 0;
            rim(badge, bronze, 0, 0, .041, .352, .011, 32).rotation.x = 0;
            numeral(group(badge, 0, 0, .051), 1);
            for (const sign of [-1,1]) {
                bead(badge, enamel, 0, sign * .48, .014, .042);
                bead(badge, brass, sign * .5, 0, .014, .04);
            }
        }
        kit.batch(shell);
        for (const part of shell.children) part.castShadow = part.receiveShadow = true;
        return shell;
    }

    // Each face is a grid of nine cells. Round the cube edges and recess the pip wells.
    const sides = [[0,1,0],[0,0,1],[1,0,0],[-1,0,0],[0,0,-1],[0,-1,0]];
    const up = vector(0, 1, 0);
    const rotations = sides.map(axis => new T.Quaternion().setFromUnitVectors(vector(...axis), up));
    function ivoryDie() {
        const spots = [[4],[0,8],[0,4,8],[0,2,6,8],[0,2,4,6,8],[0,2,3,5,6,8]];
        const positions = [], normals = [], colors = [], indices = [];
        const ivory = new T.Color(0xfff3d6), ruby = new T.Color(0xb00014), ink = new T.Color(0x110a10);
        for (const [face, axis] of sides.entries()) {
            const rotation = new T.Quaternion().setFromUnitVectors(vector(0,0,1), vector(...axis));
            function vertex(x, y, depth, color) {
                const point = vector(x, y, .5);
                const inner = point.clone().clampScalar(-.394,.394);
                const normal = point.sub(inner).normalize();
                inner.addScaledVector(normal, .106 - depth).applyQuaternion(rotation).toArray(positions, positions.length);
                normal.applyQuaternion(rotation).toArray(normals, normals.length);
                color.toArray(colors, colors.length);
                return positions.length / 3 - 1;
            }
            const edges = [-.5,-.469,-.424,-.375,-.125,.125,.375,.424,.469,.5];
            for (let i = 0; i < 9; i++) for (let j = 0; j < 9; j++) {
                const x = edges[i], y = edges[j], endX = edges[i+1], endY = edges[j+1];
                const col = i-3, row = j-3;
                if (col < 0 || col > 2 || row < 0 || row > 2 || !spots[face].includes(row * 3 + col)) {
                    const a = vertex(x,y,0,ivory);
                    vertex(endX,y,0,ivory);
                    vertex(endX,endY,0,ivory);
                    vertex(x,endY,0,ivory);
                    indices.push(a,a+1,a+2,a,a+2,a+3);
                    continue;
                }
                const cx = x+.125, cy = y+.125, radius = face === 0 ? .119 : .088;
                const color = face === 0 || face === 3 ? ruby : ink;
                const center = vertex(cx,cy,.038,color);
                for (let n = 0; n < 16; n++) {
                    const dx = cos(n*pi/8), dy = sin(n*pi/8);
                    const edge = .125 / Math.max(Math.abs(dx),Math.abs(dy));
                    const a = vertex(cx+dx*radius*.89,cy+dy*radius*.89,.017,color);
                    vertex(cx+dx*radius,cy+dy*radius,0,ivory);
                    vertex(cx+dx*edge,cy+dy*edge,0,ivory);
                    const b = n === 15 ? center+1 : a+3;
                    indices.push(center,a,b,a,a+1,b,b,a+1,b+1,a+1,a+2,b+1,b+1,a+2,b+2);
                }
            }
        }
        const geometry = new T.BufferGeometry();
        geometry.setAttribute('position',new T.Float32BufferAttribute(positions,3));
        geometry.setAttribute('normal',new T.Float32BufferAttribute(normals,3));
        geometry.setAttribute('color',new T.Float32BufferAttribute(colors,3));
        geometry.setIndex(indices);
        return geometry;
    }
    const dice = new T.InstancedMesh(ivoryDie(), finish(0xffffff,.29,0,{vertexColors:true}), 15);
    dice.castShadow = dice.receiveShadow = true;
    scene.add(dice);
    const diceShade = new T.InstancedMesh(new T.PlaneGeometry(1,1).rotateX(-pi/2),contact,15);
    scene.add(diceShade);
    // A saved reflection of the table must never retain the previous player's hand.
    kit.camera.layers.enable(1);
    dice.layers.set(1);
    diceShade.layers.set(1);
    const transform = new T.Object3D(), spin = new T.Euler();
    const gold = new T.Color(1,.52,.075), cream = new T.Color(1,1,1);
    const seats = [0,1,2].map(index => {
        const tray = group(scene);
        rim(tray, bronze, 0, .01, 0, 1.154, .018, 56);
        rim(tray, brass, 0, .01, 0, 1.098, .012, 56);
        const halo = rim(tray, lit, 0, .018, 0, 1.127, .029, 56);
        const vessel = cup(index);
        const occlusion = shade(scene, 0,.012,0,2.9);
        return {tray, halo, vessel, occlusion, faces: [], age: 0, index};
    });
    let preview, finished, active, bid, compact;
    const scatter = [[-.661,.865,.08],[.027,.902,-.06],[.722,.8,.14],[-.38,.19,-.11],[.346,.111,.07]];
    function positionPieces() {
        let count = 0;
        for (const seat of seats) {
            const {tray, vessel, occlusion, age, index, faces} = seat;
            const x = (index-1) * (compact ? 1.72 : 2.57);
            const z = index === 1 ? (compact ? 1.56 : .69) : (compact ? -1.12 : -.56);
            tray.position.set(x,0,z);
            const open = faces.length > 0 && !preview;
            const lift = open ? sin(pi * smoothstep(age, 0, .75)) : 0;
            const shake = !open ? sin(age*29) * (1-smoothstep(age,0,.82)) : 0;
            const walk = open ? smoothstep(age,.16,.68) : 0;
            const wobble = shake * .107;
            vessel.position.set(x+wobble, .008+lift*1.35+Math.abs(wobble)*1.48, z-walk*1.38);
            vessel.rotation.set(-lift*.29, (1-index)*.21+lift*.28, -wobble*1.25+lift*.135);
            occlusion.position.set(vessel.position.x,.012,vessel.position.z);
            occlusion.scale.setScalar(1-lift*.54);
            for (let j = 0; j < faces.length; j++, count++) {
                const [dx,dz,angle] = scatter[j];
                const phase = clamp((age-.185-j*.036)/.69,0,1);
                const roll = 1-(1-phase)**2;
                const bounce = phase < .54 ? .55 * sin(pi * phase/.54)
                    : phase < .81 ? .153 * sin(pi*(phase-.54)/.27) : .041 * sin(pi*(phase-.81)/.19);
                const px = x + dx * (.66+.34*roll) + (preview ? (j-2)*.12 : 0);
                const pz = z + (dz-.58)*.7 + roll * (.3*dz+.406+(preview ? 1.32 : 0));
                transform.position.set(px, .308 + bounce, pz);
                spin.set((roll-1)*tau*1.33, angle+(j%2-.5)*(1-roll)*4, (1-roll)*(2-j)*1.84,'YXZ');
                transform.quaternion.setFromEuler(spin).multiply(rotations[faces[j]-1]);
                transform.scale.setScalar(.61);
                transform.updateMatrix();
                dice.setMatrixAt(count,transform.matrix);
                dice.setColorAt(count, finished && faces[j] === bid ? gold : cream);
                transform.quaternion.identity();
                transform.position.y = .014;
                transform.scale.setScalar(1.15-bounce*.6);
                transform.updateMatrix();
                diceShade.setMatrixAt(count,transform.matrix);
            }
        }
        for (const instances of [dice, diceShade]) {
            instances.count = count;
            instances.instanceMatrix.needsUpdate = true;
            instances.boundingSphere = null;
        }
        if (count) dice.instanceColor.needsUpdate = true;
        kit.invalidateShadow();
    }
    function update() {
        const board = root.querySelector('.bd-board');
        const setup = root.dataset.preview === 'true';
        const over = board?.dataset.finished === 'true';
        const reset = preview !== setup || finished && !over;
        preview = setup;
        finished = over;
        active = Number(board?.querySelector('.bd-current')?.dataset.seat ?? -1);
        bid = Number(board?.dataset.bid);
        const hands = preview ? [] : root.querySelectorAll('.bd-hand, .bd-seat:has(.bd-open)');
        let changed = reset;
        for (const seat of seats) {
            const hand = Array.from(hands).find(node => Number(node.dataset.seat) === seat.index);
            const faces = preview && seat.index === 1 ? [5,1,4,6,3] :
                hand ? Array.from(hand.querySelectorAll('.bd-die'), die => Number(die.dataset.face)) : [];
            seat.halo.visible = active === seat.index;
            if (!reset && faces.join() === seat.faces.join()) continue;
            seat.faces = faces;
            seat.age = kit.reduced || preview ? 2 : finished || reset ? -seat.index*.135 : 0;
            if (faces.length && !preview && !finished && !reset)
                kit.focus([seat.tray.position.x,.62,seat.tray.position.z], compact ? 11 : 7);
            changed = true;
        }
        canvas.style.cursor = 'grab';
        if (changed) {
            dice.instanceMatrix.array.fill(0);
            positionPieces();
        }
    }

    function action(ray) {
        if (!ray || preview || finished) return;
        const pass = root.querySelector('.bd-pass');
        if (pass && active >= 0 && ray.intersectObject(seats[active].vessel).length) return pass;
        const hit = ray.intersectObject(dice)[0];
        if (hit) {
            const seat = seats.find(item => item.faces.length);
            return root.querySelector('.bd-faces button[data-face="' + seat.faces[hit.instanceId] + '"]:enabled');
        }
    }
    function pick(ray) { action(ray)?.click(); }
    function hover(ray) { canvas.style.cursor = action(ray) ? 'pointer' : 'grab'; }
    function view(aspect, setup, top) {
        const narrow = aspect < .93;
        if (compact !== narrow) {
            compact = narrow;
            positionPieces();
        }
        if (setup) {
            if (narrow) return {eye:[0,4.25,11.8],target:[0,-1.22,0],fov:55};
            return {eye:[-1.7,3.65,11.45],target:[-2.12,1.57,0],fov:39};
        }
        const distance = Math.max(12.9, (narrow ? 10.05 : 13.4) / aspect);
        const target = top ? -.03 : .43;
        const tilt = top ? .001 : narrow ? .79 : .975;
        return {eye:[0,target+distance*cos(tilt),distance*sin(tilt)],target:[0,target,0],fov:35};
    }

    // A shell of paneled walls with a raised bandstand at the far end.
    const club = group(scene);
    const panel = finish(0x361321, .58);
    for (let i = -13; i <= 13; i++) {
        box(club, timber, 0,-3.28,i*1.4,38,.18,1.39);
    }
    for (let i = 0; i < 16; i++) {
        const wall = group(club);
        wall.rotation.y = tau*i/16;
        box(wall,panel,0,3,-18,7.22,14,.24);
        box(wall,timber,0,-1.48,-17.75,7.22,3.4,.25);
        for (const y of [-2.94,.14,.35,6.2,6.52]) box(wall,bronze,0,y,-17.57,7.23,.093,.18);
        for (const sign of [-1,1]) {
            box(wall,black,sign*3.38,2.68,-17.55,.33,12,.39);
            box(wall,brass,sign*3.27,2.68,-17.3,.055,12,.088);
            for (let j = 1; j <= 3; j++) {
                const offset = j*.72;
                line(wall,bronze,.035,[0,.38,-17.78],[sign*offset,3.24,-17.78],[0,6.2,-17.78]);
            }
        }
        drum(wall,brass,0,2.32,-17.21,.19,1.2,.49,10);
        drum(wall,bulb,0,3.55,-17.21,.41,1.28,.61,10);
        rim(wall,brass,0,4.19,-17.21,.61,.055,20);
        if (i < 3 || i > 13) continue;
        // Red leather banquettes and small brass cocktail tables.
        box(wall,leather,0,-1.49,-15.4,6.88,2.7,.91);
        box(wall,leather,0,-2,-14.44,6.88,.64,1.35);
        for (let j = -4; j <= 4; j++)
            bead(wall,red,j*.75,-.96,-14.96,.4,1.04,.28);
        drum(wall,black,0,-1.9,-12.5,.26,2.54,.185);
        drum(wall,timber,0,-.56,-12.5,1.75,.22);
        rim(wall,bronze,0,-.5,-12.5,1.75,.045,28);
        lamp(wall,0,-.44,-12.5);
    }
    function lamp(p,x,y,z) {
        const light = group(p,x,y,z);
        lathe(light,brass,0,0,0,[[.4,0],[.39,.07],[.16,.14],[.07,.33],[.046,1.46],[.11,1.55]],20);
        bead(light,bronze,0,.39,0,.127,.19,.127);
        const shade = new T.CylinderGeometry(.315,.608,.65,48,1,true);
        const attr = shade.attributes.position;
        for (let i = 0; i < attr.count; i++) {
            const k = (i % 49) % 2 ? .87 : 1;
            attr.setXYZ(i,attr.getX(i)*k,attr.getY(i),attr.getZ(i)*k);
        }
        shade.computeVertexNormals();
        mesh(light,shade,lit,0,1.34,0);
        drum(light,bulb,0,1.014,0,.566,.03);
        rim(light,brass,0,1.01,0,.588,.042,32);
        rim(light,brass,0,1.67,0,.294,.036,24);
        bead(light,brass,0,1.74,0,.061,.1,.061);
        for (let j = 0; j < 12; j++) {
            const a = j*tau/12;
            line(light,bronze,.014,[.61*sin(a),1.01,.61*cos(a)],[.316*sin(a),1.67,.316*cos(a)]);
            bead(light,bulb,.564*sin(a),.927,.564*cos(a),.027,.087,.027);
        }
    }
    const stage = group(club,0,-.73,-10.5);
    box(stage,timber,0,-1.25,-1,24,2.5,9.4);
    for (let i = 0; i < 3; i++)
        box(stage,brass,0,-.13-.23*i,3.73,23.8,.054,.088);
    for (let i = -21; i <= 21; i++)
        bead(stage,bulb,i*.53,-.36,3.79,.069);
    function curtain(x, z, width, folds, side) {
        const geo = new T.PlaneGeometry(width,12,folds*9,14);
        const pos = geo.attributes.position;
        for (let i = 0; i < pos.count; i++) {
            const u = pos.getX(i)/width+.5, y = pos.getY(i)+6;
            const phase = u*folds*tau+.35*sin(y*.76+u*6);
            const gather = side * (1-Math.exp(-((y-3.1)**2)/11));
            pos.setXYZ(i,pos.getX(i)-gather*(2.2-side*(u-.5)*3),y-.06+.068*cos(phase),
                (.23+.06*cos(y+u)) * sin(phase) + .081*sin(2*phase)+.09*sin(u*19));
        }
        geo.computeVertexNormals();
        mesh(stage,geo,velvet,x,0,z);
    }
    curtain(0,-3.17,22,29,0);
    for (const side of [-1,1]) {
        curtain(side*9,1.46,4.2,7,side);
        for (let i = 0; i < 3; i++)
            line(stage,brass,.051,[side*6.91,3.43+i*.099,1.6],[side*8.92,2.89+i*.099,1.95],[side*11.08,3.16+i*.099,1.6]);
        line(stage,brass,.042,[side*7.34,3.27,1.85],[side*7.58,2.1,1.96]);
        drum(stage,brass,side*7.58,1.82,1.96,.217,.6,.08,12);
        for (let i = 0; i < 3; i++) {
            const x = side*(11.35+i*.35);
            box(stage,bronze,x,4.2,1.6,.24,11,.42);
            box(stage,lit,x,4.2,1.84,.064,11,.1);
        }
    }

    // Art Deco sunburst and a bent neon tube marquee.
    const marquee = group(stage,0,6.39,-2.54);
    for (let i = -14; i <= 14; i++) {
        const ray = group(marquee);
        ray.rotation.z = i*.16;
        box(ray,brass,0,2.08,0,.065,i%2 ? 1.27 : 2.21,.12);
    }
    for (const r of [1.48,1.67,1.8]) rim(marquee,r===1.67 ? neon : brass,0,0,.14,r,.036,72).rotation.x=0;
    for (const sign of [-1,1]) {
        for (let i=0; i<4; i++) {
            box(marquee,brass,sign*(3.63-i*.15),.59-i*.36,.1,2.46-i*.3,.073,.09);
            bead(marquee,bulb,sign*(4.91-i*.31),.59-i*.36,.16,.067);
        }
    }
    const letters = [
        [[-2.06,-.32],[-2.01,-.55],[-1.78,-.68],[-1.41,-.65],[-1.24,-.39],[-1.24,.69]],
        [[-.974,-.65],[-.523,.69],[-.06,-.65]], [[-.786,-.15],[-.28,-.15]],
        [[-1.78,.69],[-1.05,.69]]
    ];
    for (const x of [.19,1.31]) letters.push([[x,.66],[x+.84,.66],[x,-.66],[x+.84,-.66]]);
    for (const [i, letter] of letters.entries()) {
        const points = letter.map(([x,y])=>[x,y,.3]);
        if (i===0) line(marquee,bulb,.056,...points);
        else for (let j=1; j<points.length; j++) line(marquee,bulb,.056,points[j-1],points[j]);
    }

    // Ribbon microphone in a brass yoke, flanked by a kit and a large brass horn.
    const mic = group(stage,0,0,2.43);
    mic.rotation.y = -.24;
    lathe(mic,brass,0,0,0,[[.77,0],[.76,.1],[.51,.19],[.15,.24],[.078,.39],[.06,3.25],[.15,3.3]]);
    for (const h of [.46,1.86,3.25]) drum(mic,black,0,h,0,.116,.16);
    line(mic,brass,.073,[-.551,4.15,0],[-.55,3.6,0],[0,3.29,0],[.55,3.6,0],[.55,4.15,0]);
    const head = group(mic,0,4.15,0);
    head.rotation.x = -.163;
    lathe(head,black,0,0,0,[[0,-.68],[.25,-.647],[.383,-.484],[.39,.43],[.33,.59],[.16,.673],[0,.69]],28);
    for (let i = -6; i <= 6; i++)
        rim(head,silver,0,i*.096,0,Math.min(.392,.853-Math.abs(i)*.086),.027,24);
    box(head,brass,0,0,.403,.126,1.035,.052);
    for (const sign of [-1,1]) {
        drum(head,brass,sign*.491,0,0,.133,.285).rotation.z=pi/2;
        bead(head,silver,0,sign*.601,0,.302,.108,.302);
    }
    line(stage,black,.032,[0,.028,2.43],[.4,.028,3],[1.73,.028,3.34],[2.93,.028,2.68],[5.22,.028,2.78]);

    const band = group(stage,-3.61,0,.36);
    band.rotation.y = .32;
    function drumShell(x,y,z,r,h,angle) {
        const shell = group(band,x,y,z);
        shell.rotation.x = angle;
        drum(shell,red,0,0,0,r,h);
        for (const s of [-1,1]) {
            drum(shell,silver,0,s*h*.5,0,r,.017);
            rim(shell,brass,0,s*h*.5,0,r,.047,32);
        }
        for (let i = 0; i < 10; i++)
            drum(shell,silver,r*sin(i*tau/10),0,r*cos(i*tau/10),.033,h,.033,8);
    }
    drumShell(0,1,0,1,1.26,pi/2);
    drumShell(-.46,2.24,0,.54,.68,.29);
    drumShell(.66,2.07,0,.49,.68,.27);
    for (const s of [-1,1]) {
        const height = s<0 ? 3.37 : 2.84;
        drum(band,silver,s*1.61,height*.5,0,.04,height);
        for (let i=0; i<3; i++) line(band,silver,.036,[s*1.61,.72,0],[s*1.61+cos(i*tau/3)*.53,0,sin(i*tau/3)*.53]);
        lathe(band,brass,s*1.61,height,0,[[.945,-.17],[.956,-.145],[.26,0],[.124,.097],[0,.098]],32).rotation.z=s*.16;
    }
    const horn = group(stage,3.42,0,.45);
    horn.rotation.y = -.38;
    for (let i = 0; i < 2; i++) {
        const w = 1.02-i*.34;
        line(horn,brass,.111,[-w,2.99,0],[-w,.95,0],[-.76*w,.37+i*.29,0],[.65*w,.37+i*.29,0],[w,.99,0],[w,2.74,0]);
    }
    for (let i=0; i<3; i++) {
        const x = (i-1)*.31;
        drum(horn,brass,x,2.05,.22,.138,1.38);
        drum(horn,silver,x,2.89,.22,.045,.32);
        drum(horn,silver,x,3.065,.22,.117,.051);
        line(horn,brass,.079,[x,1.6,.25],[x-.19,1.24,.43],[x+.083,1.07,.45],[x+.12,1.87,.24]);
    }
    const bell = group(horn,1.018,2.66,0);
    bell.rotation.x = .86;
    lathe(bell,brass,0,0,0,[[.095,-.23],[.17,.48],[.26,.84],[.43,1.22],[.69,1.48],[1.02,1.63],[1.16,1.645],
        [1.16,1.691],[1,1.68],[.653,1.519],[.396,1.24],[.21,.84],[.115,.49],[.093,-.23]]);
    rim(bell,brass,0,1.664,0,1.16,.046);
    line(horn,brass,.095,[-1.02,2.85,0],[-.89,3.29,0],[-.3,3.4,0]);
    for (const s of [-1,1]) line(horn,black,.061,[0,1.06,0],[s*.81,0,.56]);
    kit.batch(club);


    scene.background = new T.Color(0x160b14);
    scene.fog = new T.FogExp2(0x240818,.024);
    scene.add(new T.HemisphereLight(0xffe2c1,0xb77285,.89));
    const key = add(scene,new T.SpotLight(0xffe3b8,210,26,.86,.7,2),-3.1,8,3.45);
    key.castShadow = true;
    key.shadow.mapSize.set(1024,1024);
    key.shadow.camera.near = 3;
    key.shadow.camera.far = 18;
    key.shadow.bias = -.00032;
    key.shadow.normalBias = .017;
    add(scene,new T.DirectionalLight(0x9acffa,1.33),4,3,-5);
    add(scene,new T.PointLight(0xff7d34,49,12),0,4.75,-8.25);
    const beams = [];
    for (const sign of [-1,1]) {
        const source = vector(sign*6.64,8.51,-7.32);
        const light = add(scene,new T.SpotLight(sign>0 ? 0xffd998 : 0xffae6d,245,20,.344,.85),...source.toArray());
        add(scene,light.target,-sign*2,0,-10);
        const lightCone = mesh(scene,new T.CylinderGeometry(.12,2.82,1,48,1,true),new T.ShaderMaterial({
            transparent:true,depthWrite:false,blending:T.AdditiveBlending,
            vertexShader:`varying float height;
                varying float facing;
                void main(){
                    vec4 pos = modelViewMatrix * vec4(position,1.);
                    height = uv.y;
                    facing = dot(normalize(normalMatrix*normal),normalize(-pos.xyz));
                    gl_Position = projectionMatrix * pos;
                }`,
            fragmentShader:`varying float height;
                varying float facing;
                void main(){
                    float a = smoothstep(0.,.24,height)*(.055+.23*height)*pow(max(0.,facing),1.7);
                    gl_FragColor=vec4(1.,.69,.36,a);
                }`
        }),0,0,0);
        beams.push({light,lightCone,sign,axis:vector(0,0,0)});
    }
    const flecks = new T.BufferGeometry();
    const points = [];
    for (let i=0; i<280; i++) points.push(random()*19-9.5,random()*9,random()*12-12);
    flecks.setAttribute('position',new T.Float32BufferAttribute(points,3));
    const dust = new T.Points(flecks,new T.PointsMaterial({
        size:.034,color:0xffd686,transparent:true,opacity:.52,depthWrite:false,blending:T.AdditiveBlending
    }));
    scene.add(dust);
    function frame(time,dt) {
        let moving = false;
        for (const seat of seats) {
            if (seat.age < 1.1) {
                seat.age += dt;
                moving = true;
            }
        }
        if (moving) positionPieces();
        if (kit.reduced) time = 0;
        lit.emissiveIntensity = 1.43 + .32*sin(time*3.15);
        dust.rotation.y = .047*sin(time*.37);
        dust.position.y = .23*sin(time*.58);
        for (const {light,lightCone,sign,axis} of beams) {
            light.target.position.x = -sign*(2.6 + 1.6*sin(time*.41+sign));
            axis.subVectors(light.position,light.target.position);
            lightCone.scale.y = axis.length();
            lightCone.position.copy(light.position).lerp(light.target.position,.5);
            lightCone.quaternion.setFromUnitVectors(up,axis.normalize());
        }
    }
    return {update,frame,view,pick,hover};
}
