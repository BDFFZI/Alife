function createWorld(THREE, scene, root, kit) {
    const T = THREE, pi = Math.PI, tau = 2 * pi;
    const {sin, cos, max, min, abs} = Math;
    const sides = [-1, 1];
    let seed = 934;
    function random() {
        seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
        return seed / 4294967296;
    }
    function finish(color, roughness = .65, metalness = 0, map = null) {
        return new T.MeshStandardMaterial({color, roughness, metalness, map});
    }
    function add(parent, part, x, y, z) {
        parent.add(part);
        part.position.set(x, y, z);
        return part;
    }
    function group(parent, x = 0, y = 0, z = 0, yaw = 0) {
        const g = add(parent, new T.Group(), x, y, z);
        g.rotation.y = yaw;
        return g;
    }
    function mesh(parent, geometry, material, x, y, z) {
        const part = add(parent, new T.Mesh(geometry, material), x, y, z);
        part.castShadow = part.receiveShadow = parent === desk;
        return part;
    }
    const cube = new T.BoxGeometry();
    function box(parent, material, x, y, z, w, h, d) {
        const part = mesh(parent, cube, material, x, y, z);
        part.scale.set(w, h, d);
        return part;
    }
    function round(parent, material, x, y, z, radius, height, top = radius, segments = 12) {
        return mesh(parent, new T.CylinderGeometry(top, radius, height, segments), material, x, y, z);
    }
    function beam(parent, material, start, end, radius, tip = radius, segments = 8) {
        const a = new T.Vector3(...start), b = new T.Vector3(...end);
        const p = a.clone().lerp(b, .5);
        const rod = round(parent, material, p.x, p.y, p.z, radius, a.distanceTo(b), tip, segments);
        rod.quaternion.setFromUnitVectors(new T.Vector3(0, 1, 0), b.sub(a).normalize());
        return rod;
    }
    function turned(profile, count) {
        return new T.LatheGeometry(profile.map(([r, y]) => new T.Vector2(r, y)), count);
    }
    function surface(cols, rows, point) {
        const g = new T.PlaneGeometry(1, 1, cols, rows);
        const {uv, position} = g.attributes;
        for (let i = 0; i < position.count; i++)
            position.setXYZ(i, ...point(uv.getX(i), uv.getY(i)));
        g.computeVertexNormals();
        return g;
    }
    function stroke(c, color, width, ...points) {
        c.beginPath();
        c.strokeStyle = color;
        c.lineWidth = width;
        for (const p of points) c.lineTo(...p);
        c.stroke();
    }
    function circle(c, x, y, r, color, width) {
        c.beginPath();
        c.arc(x, y, r, 0, tau);
        c.strokeStyle = color;
        c.lineWidth = width;
        c.stroke();
    }
    function grain(c, width, height, density) {
        for (let i = 0; i < density; i++) {
            const y = height * random(), bend = random() * height * .017;
            c.beginPath();
            c.moveTo(0, y);
            c.bezierCurveTo(width * .45, y - bend, width * .58, y + bend, width, y);
            c.strokeStyle = i % 2 ? 'rgba(255,209,133,.09)' : 'rgba(67,18,9,.09)';
            c.lineWidth = .3 + random() ** 3 * 2.2;
            c.stroke();
        }
    }
    function silk(c, w, h, base, edge) {
        c.fillStyle = base;
        c.fillRect(0, 0, w, h);
        c.strokeStyle = edge;
        for (const n of [5, 11, 26, 29]) {
            c.lineWidth = n === 11 ? 4 : 1.3;
            c.strokeRect(n, n, w - n * 2, h - n * 2);
        }
        for (let i = 16; i < w - 16; i += 12)
            for (const y of [19, h - 19]) stroke(c, edge, 1.5, [i, y], [i+5, y-4], [i+10, y], [i+5, y+4], [i, y]);
        for (let i = 26; i < h - 26; i += 12)
            for (const x of [19, w - 19]) stroke(c, edge, 1.5, [x, i], [x+4, i+5], [x, i+10], [x-4, i+5], [x, i]);
    }
    const desk = group(scene), camp = group(scene);
    const wood = finish(0xffffff, .42, .06, kit.texture(768, 256, (c, w, h) => {
        const gradient = c.createLinearGradient(0, 0, 0, h);
        gradient.addColorStop(0, '#391712');
        gradient.addColorStop(.4, '#712e1b');
        gradient.addColorStop(.9, '#50251a');
        gradient.addColorStop(1, '#2b110e');
        c.fillStyle = gradient;
        c.fillRect(0, 0, w, h);
        grain(c, w, h, 850);
    }));
    const lacquer = finish(0x371514, .32, .1), ink = finish(0x15232a, .44, .24);
    const gold = finish(0xffc767, .3, .72), bronze = finish(0xb2763a, .48, .64);
    const vermilion = finish(0x9a1f13, .55), steel = finish(0xb0c9cc, .24, .75);
    const light = new T.MeshBasicMaterial({color: 0xffb753});
    const brush = '"STKaiti","KaiTi","Noto Serif CJK SC",serif';

    // Nine files, ten ranks. One world unit is one intersection.
    function boardMap(c, w, h) {
        const base = c.createLinearGradient(0, 0, w, h);
        base.addColorStop(0, '#af6637');
        base.addColorStop(.32, '#edbc78');
        base.addColorStop(.63, '#d8a462');
        base.addColorStop(1, '#b4703b');
        c.fillStyle = base;
        c.fillRect(0, 0, w, h);
        grain(c, w, h, 3300);
        const shade = c.createRadialGradient(w/2, h/2, w*.31, w/2, h/2, w*.72);
        shade.addColorStop(0, '#fff1b20b');
        shade.addColorStop(1, '#481b08a8');
        c.fillStyle = shade;
        c.fillRect(0, 0, w, h);
        c.translate(w/2, h/2);
        c.scale(w/9, h/10);
        c.save();
        c.beginPath();
        c.rect(-4, -.5, 8, 1);
        c.clip();
        const water = c.createLinearGradient(0,-.5,0,.5);
        water.addColorStop(0, '#112328');
        water.addColorStop(.47, '#285255');
        water.addColorStop(1, '#0e222b');
        c.fillStyle = water;
        c.fillRect(-4, -.5, 8, 1);
        for (let row = 0; row < 8; row++) {
            for (let x = -4.2 + row % 2 * .17; x < 4.3; x += .34) {
                for (let r = .08; r < .24; r += .04) {
                    c.beginPath();
                    c.arc(x, .65 - row * .15, r, 3.95, 5.48);
                    c.strokeStyle = '#f5da8c48';
                    c.lineWidth = .006;
                    c.stroke();
                }
            }
        }
        const foil = c.createLinearGradient(0, -.36, .05, .36);
        for (const [v, color] of [[0,'#e5a138'],[.38,'#ffffbb'],[.78,'#fbc051'],[1,'#fff6a6']]) foil.addColorStop(v, color);
        c.font = 'bold .76px "STXingkai",' + brush;
        c.textAlign = 'center';
        c.textBaseline = 'middle';
        for (const [i, ch] of [...'楚河汉界'].entries()) {
            const x = [-2.64,-1.55,1.55,2.64][i];
            c.lineWidth = .043;
            c.strokeStyle = '#291704';
            c.strokeText(ch, x, .054);
            c.fillStyle = foil;
            c.fillText(ch, x, .032);
        }
        circle(c,0,0,.228,foil,.018);
        for (const s of sides) {
            for (const t of sides) {
                stroke(c, foil, .009, [.27*s,.04*t],[.68*s,.04*t],[.78*s,0]);
                stroke(c, foil, .01, [0,.18*t],[.16*s,0],[0,.08*t]);
            }
        }
        c.restore();
        for (const offset of [.012,0]) {
            c.save();
            c.translate(0, offset);
            const color = offset ? '#fff1ad' : '#4c210f';
            c.strokeStyle = color;
            c.lineWidth = .04;
            c.strokeRect(-4, -4.5, 8, 9);
            c.lineWidth = .013;
            c.strokeRect(-4.075, -4.575, 8.15, 9.15);
            for (let i = 1; i <= 8; i++) stroke(c, color, .024, [-4,i-4.5],[4,i-4.5]);
            for (const s of sides) {
                for (let x = -3; x <= 3; x++) stroke(c, color, .024, [x,.5*s],[x,4.5*s]);
                for (const a of sides) stroke(c, color, .023, [a,4.5*s],[-a,2.5*s]);
                for (const [x, z] of [[-3,2.5],[3,2.5],[-4,1.5],[-2,1.5],[0,1.5],[2,1.5],[4,1.5]]) {
                    for (const a of sides) for (const b of sides) {
                        if (abs(x + a) > 4) continue;
                        stroke(c, color, .027, [x+.21*a,z*s+.07*b],[x+.07*a,z*s+.07*b],[x+.07*a,z*s+.21*b]);
                    }
                }
            }
            c.restore();
        }
        c.font = 'bold .203px Georgia,serif';
        c.textAlign = 'center';
        c.textBaseline = 'middle';
        c.fillStyle = '#532715';
        for (const s of sides) {
            for (let i = 0; i < 9; i++) c.fillText('abcdefghi'[i], i-4, 4.82*s);
            for (let i = 0; i < 10; i++) c.fillText(i, 4.32*s, 4.5-i);
        }
    }

    function makeTable() {
        for (let i = 0; i < 12; i++) box(desk, wood, 0,-.64,i-5.5, 15.6,.4,.986);
        for (const s of sides) {
            box(desk, lacquer, 0,-.87,5.83*s, 15.54,.74,.3);
            box(desk, bronze, 0,-.67,5.995*s, 15.6,.055,.04);
            box(desk, gold, 0,-.432,5.87*s, 15.38,.022,.035);
            box(desk, gold, 7.67*s,-.432,0, .035,.022,11.74);
            for (const t of sides) {
                box(desk, wood, s*7,-2.35,t*5.3, .78,3,.74);
                box(desk, bronze, s*7,-1.39,t*5.3, .87,.2,.83);
                box(desk, lacquer, s*7,-3.54,t*5.3, 1,.44,.97);
            }
        }
        box(desk, lacquer, 0,-.26,0, 9.54,.36,10.54);
        box(desk, bronze, 0,-.3,0, 9.59,.048,10.59);
        box(desk, ink, 0,-.105,0, 9.45,.15,10.45);
        const field = finish(0xffffff, .56, .03, kit.texture(1440,1600,boardMap));
        const board = mesh(desk, new T.PlaneGeometry(9,10), field, 0,0,0);
        board.rotation.x = -pi/2;
        board.castShadow = false;
        for (const s of sides) {
            box(desk, ink, 0,-.047,s*5.113, 9.46,.12,.226);
            box(desk, ink, s*4.613,-.047,0, .226,.12,10);
            for (const edge of [.018,.175]) {
                box(desk, gold, 0,.016,s*(5+edge), 9.36,.016,.024);
                box(desk, gold, s*(4.5+edge),.016,0, .024,.016,10.36);
            }
            box(desk, gold, 0,.003,.464*s, 7.92,.006,.013);
            for (const t of sides) {
                box(desk, bronze, s*4.38,.024,t*5.13, .84,.04,.185);
                box(desk, bronze, s*4.63,.024,t*4.86, .186,.04,.72);
                for (let i = 0; i < 4; i++) {
                    box(desk, gold, s*(4.63-i*.19),.05,t*5.13, .092,.024,.092).rotation.y = pi/4;
                    if (i) box(desk, gold, s*4.63,.05,t*(5.13-i*.19), .092,.024,.092).rotation.y = pi/4;
                }
                for (let i = 0; i < 3; i++) {
                    box(desk, bronze, s*(4.48-i*.145),.034,t*(4.98-i*.145), .16,.035,.16).rotation.y = pi/4;
                    round(desk, gold, s*(4.48-i*.145),.058,t*(4.98-i*.145), .074,.02,.04);
                }
            }
        }
    }

    // The face and the two turned edges share an atlas. The second map cuts
    // into the ivory under the ink, so the rim and strokes catch grazing light.
    const names = '帅仕相马车炮兵将士象马车炮卒';
    function paintMen(c, depth) {
        for (let i = 0; i < 16; i++) {
            const red = i < 7 || i === 14;
            c.save();
            c.translate(i%4*256, Math.floor(i/4)*256);
            if (i >= 14) {
                c.fillStyle = depth ? '#aaa' : red ? '#8e160f' : '#131b21';
                c.fillRect(0,0,256,256);
                if (!depth) grain(c,256,256,280);
                for (const y of [32,62,194,224]) {
                    c.fillStyle = depth ? '#666' : '#f7ba53';
                    c.fillRect(0,y-7,256,14);
                }
            } else {
                c.translate(128,128);
                const color = red ? '#ad100d' : '#101923';
                const glaze = c.createRadialGradient(-16,-26,16,0,0,123);
                glaze.addColorStop(0,'#fff6d8');
                glaze.addColorStop(.75,'#f7deb2');
                glaze.addColorStop(1,'#bc7630');
                c.fillStyle = depth ? '#ddd' : glaze;
                c.fillRect(-128,-128,256,256);
                if (!depth) {
                    c.translate(-128,-128);
                    grain(c,256,256,120);
                    c.translate(128,128);
                }
                circle(c,0,0,110,depth ? '#aaa' : color,20);
                circle(c,0,0,110,depth ? '#ddd' : '#f1b750',5);
                circle(c,0,0,96,depth ? '#777' : color,3);
                c.font = 'bold 153px ' + brush;
                c.textAlign = 'center';
                c.textBaseline = 'middle';
                c.lineJoin = 'round';
                c.lineWidth = 3;
                const ch = names[i];
                if (!depth) {
                    c.fillStyle = '#fff6d9';
                    c.fillText(ch,1,10);
                    c.strokeStyle = red ? '#650900' : '#19110e';
                    c.strokeText(ch,0,5);
                }
                c.fillStyle = depth ? '#222' : color;
                c.fillText(ch,0,6);
            }
            c.restore();
        }
    }
    const enamel = finish(0xffffff,.42,.055,kit.texture(1024,1024,c => paintMen(c,false)));
    enamel.bumpMap = kit.texture(1024,1024,c => paintMen(c,true));
    enamel.bumpMap.colorSpace = T.NoColorSpace;
    enamel.bumpScale = .018;
    const men = [];
    for (let type = 0; type < 14; type++) {
        const profile = [[0,0],[.367,0],[.4,.014],[.427,.046],[.427,.068],[.416,.08],
            [.416,.177],[.427,.187],[.427,.207],[.414,.235],[.398,.251],[.381,.26],
            [.362,.248],[.354,.227],[.344,.234],[.335,.24],[.312,.24],[0,.24]];
        const g = turned(profile, 40);
        const {position, uv} = g.attributes;
        for (let i = 0; i < uv.count; i++) {
            const face = i%profile.length >= 9;
            const tile = face ? type : type < 7 ? 14 : 15;
            const u = face ? .5 + position.getX(i)*1.13 : .02 + uv.getX(i)*.96;
            const v = face ? .5 + position.getZ(i)*1.13 : 1 - position.getY(i)*3.78;
            uv.setXY(i, (tile%4+u)*.25, 1-(Math.floor(tile/4)+v)*.25);
        }
        const part = new T.InstancedMesh(g, enamel, [1,2,2,2,2,2,5][type%7]);
        part.castShadow = part.receiveShadow = true;
        part.userData.squares = [];
        men.push(part);
        scene.add(part);
    }

    const stamp = new T.Object3D();
    const contact = new T.InstancedMesh(new T.PlaneGeometry(1.23,1.23).rotateX(-pi/2),
        new T.MeshBasicMaterial({transparent:true, depthWrite:false, map:kit.texture(96,96,c => {
            const gradient = c.createRadialGradient(48,48,20,48,48,48);
            gradient.addColorStop(0,'#130606d9');
            gradient.addColorStop(.47,'#1c09089c');
            gradient.addColorStop(1,'#38150000');
            c.fillStyle = gradient;
            c.fillRect(0,0,96,96);
        })}),32);
    scene.add(contact);

    const xOf = i => Math.floor(i/10)-4, zOf = i => 4.5-i%10;
    const indexOf = (notation, offset) => (notation.charCodeAt(offset)-97)*10 + Number(notation[offset+1]);
    function marker(geometry, color, opacity = 1) {
        const material = new T.MeshBasicMaterial({color, transparent:true, opacity, depthWrite:false, toneMapped:false});
        const m = mesh(scene, geometry, material, 0,0,0);
        m.visible = false;
        return m;
    }
    const hoop = new T.RingGeometry(.445,.49,48).rotateX(-pi/2);
    const cursor = marker(hoop,0xfff4ae,.84);
    const chosen = marker(hoop,0x4affc6);
    const check = marker(hoop,0xff3722);
    const origin = marker(new T.RingGeometry(.24,.285,36).rotateX(-pi/2),0xffed81);
    const landing = marker(hoop,0xffe56a);
    const shock = marker(hoop,0xffe893);
    const targets = new T.InstancedMesh(new T.TorusGeometry(.438,.042,6,36).rotateX(-pi/2),
        new T.MeshBasicMaterial({color:0x49ffd9, toneMapped:false}), 17);
    const dots = new T.InstancedMesh(new T.SphereGeometry(.115,12,6),finish(0x016852,.26,.3),17);
    scene.add(targets,dots);
    function show(mark, square, height) {
        mark.visible = square >= 0;
        if (mark.visible) mark.position.set(xOf(square),height,zOf(square));
    }
    const impact = new T.InstancedMesh(new T.OctahedronGeometry(.045),shock.material,22);
    impact.visible = false;
    impact.frustumCulled = false;
    scene.add(impact);

    const cells = [];
    let board = [], last, selected = -1, travel, area;
    function transform(part, x, y, z, scale, roll = 0, pitch = 0) {
        stamp.position.set(x,y,z);
        stamp.scale.setScalar(scale);
        stamp.rotation.set(pitch,0,roll);
        stamp.updateMatrix();
        part.setMatrixAt(part.count++, stamp.matrix);
    }
    function flush(part) {
        part.instanceMatrix.needsUpdate = true;
        part.computeBoundingSphere();
    }
    function placeMen() {
        contact.count = 0;
        for (const part of men) part.count = 0;
        function put(type, square, x, y, z, scale, roll = 0, pitch = 0) {
            const part = men[type];
            part.userData.squares[part.count] = square;
            transform(part,x,y,z,scale,roll,pitch);
            transform(contact,x,.014,z,scale*max(0,1-y*.94));
        }
        for (let i = 0; i < 90; i++) {
            if (!(board[i] >= 0)) continue;
            if (travel && i === travel.to) {
                const {from, taken, age} = travel;
                const p = min(1,age/travel.duration), f = p*p*(3-2*p);
                const jump = sin(pi*p);
                const x = xOf(from)*(1-f) + xOf(i)*f;
                const z = zOf(from)*(1-f) + zOf(i)*f;
                put(board[i],i,x,jump*.78+.012,z,1,jump*.11,jump*.19);
                if (taken >= 0 && p < .84) {
                    const k = T.MathUtils.smoothstep(p,.52,.84);
                    put(taken,i,xOf(i),.012+.16*sin(k*pi),zOf(i),1-k,k*1.65);
                }
            } else {
                put(board[i],i,xOf(i),i===selected ? .145 : .012,zOf(i),1);
            }
        }
        for (const part of men) flush(part);
        flush(contact);
        kit.invalidateShadow();
    }
    function update() {
        area = root.querySelector('.xq-board-area');
        const panel = root.querySelector('.xq-board-top');
        const move = panel?.dataset.move;
        const next = Array(90).fill(-1);
        let picked = -1, danger = -1;
        cells.length = 0;
        dots.count = targets.count = 0;
        if (root.dataset.preview === 'true') {
            for (let file = 0; file < 9; file++) {
                const kind = [4,3,2,1,0,1,2,3,4][file];
                for (const side of [0,1]) {
                    const home = file*10+side*9;
                    const dir = side ? -1 : 1;
                    next[home] = kind + side*7;
                    if (file%2 === 0) next[home+3*dir] = 6 + side*7;
                    if (file===1 || file===7) next[home+2*dir] = 5 + side*7;
                }
            }
        } else if (panel) {
            for (const el of panel.querySelectorAll('.xq-point3d')) {
                const i = el.dataset.file*10 + Number(el.dataset.rank);
                cells[i] = el;
                const piece = el.querySelector('.xq-piece3d');
                if (piece) {
                    next[i] = names.indexOf(piece.textContent.trim(), piece.classList.contains('red') ? 0 : 7);
                    if (piece.classList.contains('check')) danger = i;
                }
                if (el.classList.contains('selected')) picked = i;
                if (el.querySelector('.xq-target3d')) {
                    transform(targets,xOf(i),.07,zOf(i),piece ? 1.06 : .48);
                    if (!piece) transform(dots,xOf(i),.07,zOf(i),1);
                }
            }
        }
        flush(dots);
        flush(targets);
        const from = move ? indexOf(move,0) : -1, to = move ? indexOf(move,2) : -1;
        if (last !== move) {
            travel = move && !kit.reduced && board[from] >= 0 && board[from] === next[to]
                ? {from, to, taken:board[to], age:0, duration:.32+.027*Math.hypot(xOf(to)-xOf(from),zOf(to)-zOf(from))}
                : null;
            shock.visible = impact.visible = false;
            last = move;
        }
        show(origin,from,.035);
        show(landing,to,.046);
        show(check,danger,.224);
        show(chosen,picked,.16);
        cursor.visible = false;
        if (selected !== picked || next.some((type,i) => board[i] !== type)) {
            selected = picked;
            board = next;
            placeMen();
        }
    }
    const tablePlane = new T.Plane(new T.Vector3(0,1,0),0), hit = new T.Vector3();
    function squareAt(ray) {
        if (!ray || !cells.length || cells[0].disabled) return -1;
        const piece = ray.intersectObjects(men,false)[0];
        if (piece) return piece.object.userData.squares[piece.instanceId];
        if (!ray.ray.intersectPlane(tablePlane,hit) || abs(hit.x)>=4.5 || abs(hit.z)>=5) return -1;
        return Math.round(hit.x+4)*10 + Math.round(4.5-hit.z);
    }
    function pick(ray) {
        cells[squareAt(ray)]?.click();
    }
    function hover(ray) {
        const i = squareAt(ray);
        show(cursor,i,.11);
        ray?.camera && (root.querySelector('.tg-canvas').style.cursor = i<0 ? 'grab' : 'pointer');
    }
    function animateMove(dt) {
        travel.age += dt;
        const after = travel.age - travel.duration;
        if (after <= dt) placeMen();
        if (after < 0) return;
        const k = min(1,after/.4), capture = travel.taken >= 0;
        shock.visible = impact.visible = k < 1;
        shock.position.copy(landing.position);
        shock.position.y = .075;
        shock.material.opacity = 1-k;
        shock.material.color.set(capture ? 0xff8733 : 0xffed93);
        shock.scale.setScalar(1+k*(capture ? 2.3 : 1.5));
        impact.count = 0;
        for (let i = 0; i < (capture ? 22 : 10); i++) {
            const a = i*2.4, r = .39 + k*(.69+.31*sin(i*14))*(capture ? 1.7 : 1);
            transform(impact,xOf(travel.to)+cos(a)*r,.14+sin(k*pi)*(.47+.3*cos(i)),zOf(travel.to)+sin(a)*r,1-k,a+k*4);
        }
        impact.instanceMatrix.needsUpdate = true;
        if (k === 1) travel = null;
    }

    const sky = new T.HemisphereLight(0xffeed8,0x89605a,1.02);
    const sun = add(scene,new T.DirectionalLight(0xffe1b9,2.18), -6,13,-5);
    sun.castShadow = true;
    sun.shadow.mapSize.set(1536,1536);
    Object.assign(sun.shadow.camera,{left:-9,right:9,top:9,bottom:-9,near:1,far:30});
    sun.shadow.normalBias = .014;
    sun.shadow.bias = -.00025;
    add(scene,new T.DirectionalLight(0x92c9ff,1.2),4,4,8);
    scene.add(sky);
    scene.fog = new T.FogExp2(0x38455f,.0125);
    const lights = [], banners = [];
    const lit = new T.MeshBasicMaterial({map:kit.texture(64,128,(c,w,h) => {
            const glow = c.createLinearGradient(0,0,0,h);
            for (const [f,color] of [[0,'#9f1406'],[.28,'#ff5210'],[.52,'#fff7ac'],[.76,'#ff6916'],[1,'#971002']])
                glow.addColorStop(f,color);
            c.fillStyle = glow;
            c.fillRect(0,0,w,h);
            for (let i = 4; i < h; i+=8) stroke(c,'#8c170a55',1,[0,i],[w,i]);
        })});
    function lantern(parent,x,y,z,size) {
        const g = group(parent,x,y,z);
        g.scale.setScalar(size);
        const body = [[.28,-.55],[.43,-.47],[.55,-.25],[.58,0],[.55,.25],[.43,.47],[.28,.55]];
        mesh(g,turned(body,24),lit,0,0,0);
        for (let i = 0; i < 8; i++) {
            const a = tau*i/8;
            for (let j = 1; j < body.length; j++) {
                const p = k => [(body[k][0]+.005)*cos(a),body[k][1],(body[k][0]+.005)*sin(a)];
                beam(g,bronze,p(j-1),p(j),.012,.012,5);
            }
        }
        for (const s of sides) {
            round(g,lacquer,0,s*.59,0,.32,.12);
            round(g,gold,0,s*.55,0,.34,.042);
        }
        round(g,gold,0,-.73,0,.1,.16,.055);
        round(g,vermilion,0,-1.05,0,.105,.52,.06);
        round(g,bronze,0,.97,0,.022,.75);
    }
    function equip() {
        const paper = finish(0xffffff,.8,0,kit.texture(384,640,(c,w,h) => {
            silk(c,w,h,'#cfa86f','#6a4626');
            grain(c,w,h,850);
            for (let i = 0; i < 114; i++) {
                const x = 53+random()*260, y = 80+random()*486;
                const rise = 10+random()*25;
                for (let j = 0; j < 4; j++)
                    stroke(c,'#51280888',1,[x-17+j*3,y],[x,y-rise+j*4],[x+16-j*3,y-2]);
            }
            c.font = 'bold 32px '+brush;
            c.fillStyle = '#431a10';
            [...'行軍圖'].forEach((ch,i)=>c.fillText(ch,304,75+36*i));
            stroke(c,'#3c7682',9,[70,32],[107,140],[198,229],[114,330],[158,425],[200,474],[152,601]);
            c.setLineDash([7,5]);
            stroke(c,'#881c0d',5,[281,547],[225,441],[284,350],[180,266],[230,114]);
            c.setLineDash([]);
            for (const p of [[281,547],[284,350],[230,114]]) circle(c,...p,16,'#97160b',4);
            c.strokeStyle = '#97160b';
            c.lineWidth = 4;
            c.strokeRect(49,524,53,56);
            c.fillStyle = '#97160b';
            c.font = 'bold 43px '+brush;
            c.fillText('令',54,565);
        }));
        const map = group(desk,6.18,-.424,-.58,-.14);
        mesh(map,new T.PlaneGeometry(2.22,3.56),paper,0,0,0).rotation.x = -pi/2;
        const bamboo = finish(0xdcb781);
        for (const s of sides) {
            beam(map,bronze,[-1.35,.09,s*1.78],[1.35,.09,s*1.78],.061);
            beam(map,bamboo,[-1.11,.09,s*1.78],[1.11,.09,s*1.78],.13,.13,20);
        }
        const sword = group(desk,6.18,-.29,3.12,.33);
        box(sword,ink,0,0,-.46,.37,.21,3.28);
        for (const z of [-2.03,-1.68,.65,1.01]) box(sword,bronze,0,0,z,.416,.24,.117);
        box(sword,gold,0,0,1.19,.82,.26,.092);
        beam(sword,vermilion,[0,0,1.17],[0,0,2.31],.129,.115);
        for (let i = 0; i < 8; i++) box(sword,bronze,0,0,1.32+.12*i,.225,.225,.045).rotation.y = .42;
        mesh(sword,new T.TorusGeometry(.153,.051,8,16),gold,0,0,2.4).rotation.x = pi/2;
        beam(sword,vermilion,[0,0,2.53],[.72,-.06,2.04],.041,.105);
        const tray = group(desk,-6.2,-.43,-.43,.057);
        box(tray,bronze,0,.104,0,2.49,.21,4.6);
        for (const s of sides) {
            box(tray,lacquer,s*1.205,.22,0,.09,.24,4.6);
            box(tray,lacquer,0,.22,s*2.26,2.49,.24,.09);
        }
        const river = z => .35*sin(z*2.34) + .14*cos(z*5);
        const heights = (x,z) => .23 + .52*max(0,abs(x-river(z))-.18)*(.62+.27*cos(4*z+2*x)+.15*sin(x*8-z));
        const hills = surface(32,64,(u,v) => {
            const x = (u-.5)*2.34, z = (.5-v)*4.45;
            return [x,heights(x,z)+random()*.071,z];
        });
        const sand = finish(0xcc9c54,.9);
        sand.flatShading = true;
        mesh(tray,hills,sand,0,0,0);
        mesh(tray,surface(1,42,(u,v) => [(u-.5)*.148+river((.5-v)*4.45),.303,(.5-v)*4.45]),
            finish(0x2b8786,.31,.3),0,0,0);
        for (const s of sides) {
            for (let i = 0; i < 7; i++) {
                const z = (i-3)*.57, x = river(z)+s*.43, y = heights(x,z);
                round(tray,gold,x,y+.15,z,.015,.32);
                box(tray,s>0 ? vermilion : ink,x+s*.103,y+.29,z,.212,.135,.032).rotation.y = s*.25;
                for (const a of sides)
                    round(tray,s>0 ? vermilion : ink,x,y+.052,z+a*.13,.073,.14,.05,6);
            }
        }
        const quiver = group(desk,-6.6,-.44,-4.23);
        round(quiver,lacquer,0,.52,0,.35,1.07,.48,20);
        for (const y of [.11,.19,.89,1.04]) round(quiver,bronze,0,y,0,.36+y*.13,.054);
        for (let i = 0; i < 11; i++) {
            const a = i*2.4;
            const arrow = group(quiver,.24*cos(a),.89,.24*sin(a),a);
            arrow.rotation.z = -.28 + random()*.17;
            const h = .94+random()*.49;
            round(arrow,bamboo,0,h/2,0,.023,h,.023,6);
            box(arrow,i%2 ? vermilion : ink,0,h-.185,0,.146,.32,.025).rotation.z = .135;
            round(arrow,gold,0,h,0,.034,.066);
        }

        for (const s of sides) {
            const x = s*6.46, z = s>0 ? -4.25 : 3.83;
            const g = group(desk,x,-.44,z);
            round(g,lacquer,0,.105,0,.65,.21,.57,8);
            round(g,gold,0,.218,0,.54,.063,.52,8);
            round(g,bronze,0,.35,0,.33,.24,.18);
            round(g,gold,0,.49,0,.37,.08);
            lantern(g,0,.96,0,.81);
            round(g,ink,0,1.57,0,.51,.2,.2,8);
            round(g,gold,0,1.73,0,.12,.18,.02);
            lights.push(add(scene,new T.PointLight(0xff651f,11,6),x,.6,z));
        }
        desk.traverse(part => {
            if (part.isMesh && part.geometry.type !== 'PlaneGeometry')
                part.castShadow = part.receiveShadow = true;
        });
        kit.batch(desk);
    }

    function landscape() {
        const dome = new T.SphereGeometry(155,48,32);
        const colors = [], position = dome.attributes.position;
        const horizon = new T.Color(0xf49051), night = new T.Color(0x24476c);
        for (let i = 0; i < position.count; i++) {
            const y = position.getY(i)/155;
            const tint = horizon.clone().lerp(night,T.MathUtils.smoothstep(y,-.03,.23));
            tint.multiplyScalar(1-.86*T.MathUtils.smoothstep(y,.14,.56));
            colors.push(...tint.toArray());
        }
        dome.setAttribute('color',new T.Float32BufferAttribute(colors,3));
        mesh(camp,dome,new T.MeshBasicMaterial({vertexColors:true,fog:false,side:T.BackSide}),0,0,0);
        mesh(camp,new T.SphereGeometry(3.6,32,18),new T.MeshBasicMaterial({color:0xffeac5,fog:false,toneMapped:false}),-12,12,-69);
        const rock = finish(0x233245);
        for (let i = 0; i < 86; i++) {
            const a = i*2.4, r = 42+random()*34, h = 11+random()*18;
            const peak = mesh(camp,new T.DodecahedronGeometry(1),rock,r*cos(a),-6,r*sin(a));
            peak.scale.set(7+random()*8,h*(.45+.55*abs(sin(a+.5))),8);
            peak.rotation.y = a;
            peak.rotation.z = random()*.6;
        }
        const paving = kit.texture(512,512,(c,w,h) => {
            c.fillStyle = '#181718';
            c.fillRect(0,0,w,h);
            for (let row = 0; row < 8; row++) {
                const y = row*64;
                for (let x = -64*(row%2); x<w; x+=128) {
                    c.fillStyle = ['#393438','#463e3b','#433d42','#39353b'][Math.floor(random()*4)];
                    c.fillRect(x+1,y+1,126,62);
                    stroke(c,'#867462',1,[x+1,y+62],[x+1,y+1],[x+126,y+1]);
                }
            }
            for (let i=0; i<18000; i++) {
                c.fillStyle = i%2 ? '#e5ceab19' : '#15132344';
                c.fillRect(random()*w,random()*h,random()*4,random()*2);
            }
        });
        paving.wrapS = paving.wrapT = T.RepeatWrapping;
        paving.repeat.set(14,14);
        const yard = finish(0xffffff,.84,0,paving);
        yard.bumpMap = paving;
        yard.bumpScale = .035;
        const ground = mesh(camp,new T.PlaneGeometry(165,165),yard,0,-3.84,0);
        ground.rotation.x = -pi/2;
        ground.receiveShadow = true;
        const rug = finish(0xffffff,.95,0,kit.texture(768,640,(c,w,h) => {
            silk(c,w,h,'#5b1214','#b38043');
            for (let x = 56; x < w-48; x+=48) for (let y = 56; y < h-46; y+=48) {
                for (const s of sides)
                    stroke(c,'#952e1c',3,[x-21,y],[x,y-21*s],[x+21,y],[x,y+10*s],[x-21,y]);
                circle(c,x,y,6,'#b1763e',2);
            }
            grain(c,w,h,1000);
        }));
        const carpet = mesh(camp,new T.PlaneGeometry(21,17),rug,0,-3.8,0);
        carpet.rotation.x = -pi/2;
        carpet.receiveShadow = true;

        const stone = finish(0x44404a), tiles = finish(0x163444);
        function watchtower(parent,x,y,z,size) {
            const building = group(parent,x,y,z);
            building.scale.setScalar(size);
            round(building,stone,0,-1.7,0,4.72,3.6,4,4).rotation.y = pi/4;
            for (let floor = 0; floor < 3; floor++) {
                const level = group(building,0,floor*2.75,0);
                const w = 3.89-floor*.57;
                box(level,lacquer,0,.24,0,w*1.6,.46,w*1.6);
                box(level,light,0,1.29,0,w*1.18,1.67,w*1.18);
                for (let side = 0; side < 4; side++) {
                    const wall = group(level,0,0,0,side*pi/2);
                    for (let i = -6; i <= 6; i++) {
                        const x = w*.098*i;
                        box(wall,vermilion,x,1.3,w*.6,i%3 ? .083 : .205,1.78,.2);
                    }
                    for (const y of [.69,1.71,2.01])
                        box(wall,wood,0,y,w*.62,w*1.33,.14,.24);
                    const roof = (u,v) => [(u-.5)*2*w*(1-.77*v),2.22+v*v*1.17+.65*(2*u-1)**4*(1-v),w*(1-.77*v)];
                    mesh(wall,surface(16,4,roof),tiles,0,0,0);
                    for (let i = 0; i < 12; i++) {
                        beam(wall,bronze,roof(i/12,0),roof((i+1)/12,0),.064);
                        beam(wall,ink,roof(i/12,0),roof(i/12,.46),.084);
                    }
                    beam(wall,bronze,roof(1,0),[w*1.11,3.39,w*1.11],.115,.015);
                    beam(wall,bronze,roof(1,0),roof(1,1),.12);
                }
            }
            round(building,gold,0,9.39,0,.32,1.55,.02);
        }
        for (let i = 0; i < 4; i++) {
            const edge = group(camp,0,0,0,i*pi/2);
            box(edge,stone,0,-1.8,-31,63,4.2,2.8);
            for (let x = -31; x <= 31; x+=1.25) box(edge,stone,x,.62,-29.85,.82,.71,.62);
            watchtower(edge,0,.39,-30,i ? .87 : .72);
            watchtower(edge,19,.24,-30,.59);
            for (let x = -21; x < 23; x+=6) {
                const tent = group(edge,x,-3.8,-21-random()*3);
                round(tent,wood,0,1.1,0,2.55,2.2,2.34,8);
                round(tent,tiles,0,3.11,0,3.24,2.12,.36,8);
                round(tent,bronze,0,4.42,0,.11,.87,.01);
                box(tent,light,0,.94,2.27,.62,1.63,.07);
                for (const s of sides) box(tent,vermilion,s*.59,.93,2.23,.38,1.8,.17).rotation.z = s*.22;
            }
        }
        kit.batch(camp);
    }
    const firelight = new T.ShaderMaterial({
        uniforms:{time:{value:0}},
        transparent:true, depthWrite:false, blending:T.AdditiveBlending,
        vertexShader:`
            uniform float time;
            varying float level, facing;
            void main() {
                level = position.y;
                float phase = float(gl_InstanceID) * 2.4 + modelMatrix[3].x;
                float wave = phase + time * (6. + cos(phase)) - level * 6.;
                vec3 p = (instanceMatrix * vec4(position,1.)).xyz;
                p.xz += level * vec2(.18 * sin(wave) + .2 * level, .12 * cos(wave));
                p.y *= 1. + .21 * sin(time * 8. + phase) + .09 * sin(wave);
                vec4 eye = modelViewMatrix * vec4(p,1.);
                facing = dot(normalMatrix * normal,normalize(-eye.xyz));
                gl_Position = projectionMatrix * eye;
            }`,
        fragmentShader:`
            varying float level, facing;
            void main() {
                float hot = smoothstep(.04,.92,facing) * (1.-level);
                vec3 color = mix(vec3(1.,.11,.008),vec3(1.,.95,.41),hot * hot);
                gl_FragColor = vec4(color,(1.-smoothstep(.22,1.,level)) * smoothstep(0.,.37,facing));
            }`
    });
    const tongue = turned([[.2,0],[.32,.12],[.31,.24],[.26,.36],[.18,.5],[.15,.6],[.09,.73],[.06,.85],[0,1]],12);
    function brazier(parent,x,z) {
        const g = group(parent,x,-3.8,z);
        for (let j = 0; j < 3; j++) {
            const a = j*tau/3;
            beam(g,bronze,[1.02*cos(a),0,1.02*sin(a)],[.52*cos(a),2.95,.52*sin(a)],.099);
        }
        round(g,ink,0,2.43,0,.38,.57,1.13);
        round(g,bronze,0,2.73,0,1.19,.12);
        round(g,light,0,2.81,0,1,.06);
        const flames = add(parent.parent,new T.InstancedMesh(tongue,firelight,19),x,-.98,z);
        for (let i = 0; i < flames.count; i++) {
            const r = .76*Math.sqrt(i/flames.count), a = i*2.4;
            flames.setMatrixAt(i,new T.Matrix4().makeScale(1,2.16-1.54*r+.35*cos(a*3),1)
                .setPosition(r*cos(a),0,r*sin(a)));
        }
    }
    const flags = sides.map(s => finish(0xffffff,.84,0,kit.texture(384,704,(c,w,h) => {
            silk(c,w,h,s < 0 ? '#a2100c' : '#101c28','#f0b654');
            grain(c,w,h,1000);
            c.translate(w/2,h*.42);
            for (const r of [139,146,156]) circle(c,0,0,r,'#f2bb66',r===146?6:2);
            for (let i = 0; i < 16; i++) {
                c.rotate(tau/16);
                stroke(c,'#f0cc74',3,[-9,157],[0,166],[9,157]);
            }
            c.font = 'bold 241px '+brush;
            c.fillStyle = '#ffe395';
            c.textAlign = 'center';
            c.textBaseline = 'middle';
            c.fillText(s < 0 ? '帥' : '將',0,8);
            for (const side of sides) {
                stroke(c,'#f1b456',5,[-76,243],[0,284+side*39],[76,243]);
                stroke(c,'#f1b456',4,[0,-173],[41*side,-215],[0,-247]);
            }
        })));
    function standard(parent,s) {
        const mat = flags[s < 0 ? 0 : 1];
        mat.side = T.DoubleSide;
        const cloth = surface(26,20,(u,v) => [(u-.5)*3.28, -5.88*(1-v)+.75*abs(2*u-1)**2*(1-v),
            .105*sin(u*21+v*3)+.13*cos(u*9-v*5)]);
        const x = 6.38*s;
        const flag = mesh(parent.parent,cloth,mat,x,6.48,0);
        banners.push(flag);
        round(parent,wood,x,1.28,-.86,.103,10.3);
        round(parent,gold,x,7.07,-.86,.24,1.27,.008,6);
        beam(parent,bronze,[x,6.48,-.86],[x,6.48,0],.09);
        beam(parent,bronze,[x-1.95,6.48,0],[x+1.95,6.48,0],.08);
        for (const t of sides) {
            beam(parent,gold,[x+t*1.78,6.48,0],[x+t*2.14,6.48,0],.135,.02);
            beam(parent,vermilion,[x+t*1.81,6.42,0],[x+t*1.85,5.12,0],.068,.119);
        }
    }
    const pavilion = [], curtains = finish(0x66161c,.92);
    curtains.side = T.DoubleSide;
    function encampment() {
        for (let i = 0; i < 4; i++) {
            const angle = pi*i/2;
            const wall = group(scene,-sin(angle)*12.7,0,-cos(angle)*12.7,angle);
            const frame = group(wall);
            pavilion.push(wall);
            box(frame,wood,0,7.68,0,26,.52,.58);
            box(frame,gold,0,7.45,.35,26,.072,.048);
            for (const s of sides) {
                for (const x of [9.78,12.27]) {
                    round(frame,wood,x*s,2.24,0,.24,12.2);
                    for (const y of [-3.51,-.7,6.45,7.11,7.4,8.04])
                        round(frame,bronze,x*s,y,0,.313,.18);
                }
                beam(frame,wood,[s*9.78,5.1,0],[s*7.42,7.6,0],.15);
                mesh(frame,surface(28,24,(u,v) => {
                    const spread = 1.14+17*(v-.36)**2;
                    return [s*(10.42+spread*(u-.66)),v*11.29-3.74,.29+.31*cos(30*u+v*4)+.18*sin(21*u-4*v)];
                }),curtains,0,0,0);
                round(frame,gold,s*10.24,.44,.31,.82,.19);
                lantern(frame,s*8.94,5.36,1,1.58);
                if (i%2===0) {
                    standard(frame,s);
                    brazier(frame,s*5.1,2.43);
                } else {
                    for (const y of [-3.52,-1.42,.6]) box(frame,wood,s*4,y,.1,6.15,.19,.48);
                    for (const x of [1.29,6.7]) box(frame,lacquer,s*x,-2,.1,.25,3.6,.31);
                    for (let j = 0; j < 6; j++) {
                        const x = (j*.85+1.88)*s, y = 2.7+.61*sin(j*2);
                        round(frame,wood,x,y/2-1.85,.45,.065,y+3.7);
                        round(frame,vermilion,x,y-.26,.45,.152,.62,.069);
                        round(frame,steel,x,y+.61,.45,.19,1.22,.012,5);
                        if (j%2) box(frame,gold,x,y+.19,.45,.77,.079,.093);
                    }
                    lantern(frame,0,5.82,.23,1.24);
                }
            }
            kit.batch(frame);
        }
    }

    makeTable();
    equip();
    landscape();
    encampment();
    function frame(t, dt) {
        const eye = kit.camera.position;
        for (const wall of pavilion) {
            const distance = wall.position.dot(eye)/12.7;
            wall.visible = distance < 11.3 || eye.y > distance*1.32;
        }
        if (kit.reduced) return;
        for (let i = 0; i < banners.length; i++) {
            const flag = banners[i];
            flag.rotation.x = .057*sin(1.7*t+i)+.019*cos(4.3*t+i);
            flag.rotation.z = .022*sin(1.2*t+i);
        }
        firelight.uniforms.time.value = t;
        for (let i = 0; i < lights.length; i++) lights[i].intensity = 11+sin(6*t+i)+.8*cos(9*t-i);
        check.scale.setScalar(1.03+.06*sin(7*t));
        chosen.position.y = .16+.08*sin(4*t);
        if (travel) animateMove(dt);
    }
    function view(aspect, preview, top) {
        if (preview || !area) {
            if (aspect <= 1.2) return {eye:[-.6,4.4,17], target:[0,-1.8,0], fov:49};
            return {eye:[.55,5.67,14.5], target:[3.22,1.04,-.5], fov:46};
        }
        const width = root.clientWidth, height = root.clientHeight;
        const bounds = area.getBoundingClientRect();
        const fov = 31, angle = top ? .001 : .315;
        const span = max((top ? 9.78 : 10.6)*height/bounds.width,(top ? 10.94 : 10.76)*height/bounds.height);
        const distance = span/(2*Math.tan(fov*pi/360));
        const x = (width/2-bounds.left-bounds.width/2)*span/height;
        const z = (height/2-bounds.top-bounds.height/2)*span/height/cos(angle)+sin(angle)*1.29;
        return {eye:[x,distance*cos(angle),z+distance*sin(angle)],target:[x,0,z],fov};
    }
    return {update,frame,pick,hover,view};
}
