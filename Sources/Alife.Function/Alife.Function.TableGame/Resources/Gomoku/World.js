function createWorld(THREE, scene, root, kit) {
    const T = THREE, {sin, cos, PI, hypot} = Math, tau = PI * 2;
    const vector = (x, y, z) => new T.Vector3(x, y, z);
    const surface = .52, pitch = .5, waterLevel = -2.15;
    const point = n => (n - 7) * pitch;
    const small = Math.min(root.clientWidth, root.clientHeight) < 560;
    let seed = 781;
    function random() {
        seed = Math.imul(seed, 1664525) + 1013904223 | 0;
        return (seed >>> 0) / 4294967296;
    }

    function group(parent, x = 0, y = 0, z = 0) {
        const object = new T.Group();
        parent.add(object);
        object.position.set(x, y, z);
        return object;
    }
    function material(color, roughness = .74, metalness = 0, map = null) {
        return new T.MeshStandardMaterial({color, roughness, metalness, map});
    }
    function mesh(parent, geometry, finish, x, y, z, cast = false) {
        const object = new T.Mesh(geometry, finish);
        object.position.set(x, y, z);
        object.castShadow = cast;
        object.receiveShadow = true;
        parent.add(object);
        return object;
    }
    const cube = new T.BoxGeometry(), up = vector(0, 1, 0);
    function box(parent, finish, x, y, z, w, h, d, cast) {
        const object = mesh(parent, cube, finish, x, y, z, cast);
        object.scale.set(w, h, d);
        return object;
    }
    function ring(parent, finish, x, y, z, radius, thickness, segments = 48) {
        const shape = new T.TorusGeometry(radius, thickness, 6, segments);
        const object = mesh(parent, shape, finish, x, y, z);
        object.rotation.x = PI / 2;
        return object;
    }
    function turned(parent, finish, x, y, z, profile, sides = 48) {
        return mesh(parent, new T.LatheGeometry(profile.map(p => new T.Vector2(...p)), sides), finish, x, y, z, true);
    }
    function beam(parent, finish, start, end, width, depth = width) {
        const mid = start.clone().lerp(end, .5), delta = end.clone().sub(start);
        const object = box(parent, finish, mid.x, mid.y, mid.z, width, delta.length() + .015, depth);
        object.quaternion.setFromUnitVectors(up, delta.normalize());
        return object;
    }

    const sun = new T.DirectionalLight(0xffd39b, 3.1);
    sun.position.set(-8, 12, -14);
    sun.castShadow = true;
    Object.assign(sun.shadow.camera, {left:-10, right:10, top:9, bottom:-9, near:2, far:40});
    sun.shadow.camera.updateProjectionMatrix();
    sun.shadow.mapSize.setScalar(small ? 1024 : 2048);
    sun.shadow.bias = -.00022;
    sun.shadow.normalBias = .008;
    const fill = new T.DirectionalLight(0xdcdfff, 1.06);
    fill.position.set(5, 7, 6);
    scene.add(sun, sun.target, fill, new T.HemisphereLight(0xffede5, 0x9f5371, .75));
    scene.environmentIntensity = .58;
    scene.fog = new T.FogExp2(0xe8836d, .0155);
    const garden = group(scene), table = group(scene);
    // Keep nearby crowns and eaves out of the orbit path. Cull whole structures before drawing their finishes.
    const scenery = [], frustum = new T.Frustum(), projection = new T.Matrix4();
    function landscape(object, x, z) {
        kit.batch(object);
        for (const part of object.children) part.castShadow = false;
        const bounds = new T.Box3().setFromObject(object, true);
        scenery.push({object, bounds, x, z, limit:.66*hypot(x,z)});
    }
    const gold = material(0xe6a14c, .3, .67), ink = material(0x23141d, .48);
    const vermilion = material(0xae2a14, .46), bronze = material(0x5f2819, .45);
    const slate = material(0x262333), granite = material(0x52515a), moss = material(0x505324);
    const black = material(0x11111b, .23, .23), white = material(0xf8f3df, .32, .05);

    // The board drawing and the physical surface share the same metric spacing.
    function grain(ctx, w, h, light, dark) {
        const grad = ctx.createLinearGradient(0, 0, w, h * .25);
        for (let i = 0; i <= 6; i++) grad.addColorStop(i / 6, i % 2 ? dark : light);
        ctx.fillStyle = grad;
        ctx.fillRect(0, 0, w, h);
        for (let i = 0; i < w * 1.45; i++) {
            const a = random() * w;
            ctx.lineWidth = .4 + random() ** 5 * 5;
            ctx.strokeStyle = random() < .55 ? '#51190911' : '#ffe4b317';
            ctx.beginPath();
            for (let j = 0; j <= 60; j++) {
                const y = h * j / 60;
                const bend = 4 * sin(y * .009 + a * .022) + 7 * sin(y * .003 - a * .013);
                const knot = 26 * sin(a * .04) * Math.exp(-((y / h - .61) ** 2) * 50);
                ctx.lineTo(a + bend + knot + random(), y);
            }
            ctx.stroke();
        }
    }
    function maplePath(ctx) {
        ctx.beginPath();
        ctx.moveTo(0, .14);
        for (let i = -3; i <= 3; i++) {
            const angle = i * .61, length = 1 - i * i * .054;
            for (const [a, r] of [[-.3,.31],[-.18,.66],[-.1,.62],[0,1],[.1,.62],[.18,.66],[.3,.31]])
                ctx.lineTo(sin(angle + a) * length * r, -cos(angle + a) * length * r);
        }
        ctx.lineTo(.025, .17);
        ctx.lineTo(-.05, .58);
        ctx.lineTo(-.08, .58);
        ctx.fill();
    }
    const boardMap = kit.texture(1680, 1680, (ctx, w, h) => {
        grain(ctx, w, h, '#e7b675', '#d39a58');
        ctx.fillStyle = ctx.strokeStyle = '#46200e';
        ctx.lineWidth = 4;
        ctx.strokeRect(140, 140, 1400, 1400);
        ctx.lineWidth = 2;
        ctx.strokeRect(22, 22, 1636, 1636);
        ctx.font = 'bold 43px Georgia, serif';
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        for (let i = 0; i < 15; i++) {
            const p = w / 2 + point(i) * w / 8.4;
            if (i > 0 && i < 14) {
                ctx.fillRect(p - 1.8, 140, 3.6, 1400);
                ctx.fillRect(140, p - 1.8, 1400, 3.6);
            }
            for (const edge of [70, 1610]) {
                ctx.fillText(String.fromCharCode(97 + i), p, edge);
                ctx.fillText(i + 1, edge, p + 2);
            }
        }
        for (const [x,z] of [[4,4],[12,4],[4,12],[12,12],[8,8]]) {
            ctx.beginPath();
            ctx.arc(40 + x * 100, 40 + z * 100, x === 8 ? 12 : 10, 0, tau);
            ctx.fill();
        }
        for (let i = 0; i < 4; i++) {
            ctx.save();
            ctx.translate(73, 73);
            ctx.rotate(-.72);
            ctx.scale(43, 43);
            ctx.fillStyle = '#942f17';
            maplePath(ctx);
            ctx.restore();
            ctx.translate(w, 0);
            ctx.rotate(PI / 2);
        }
    });
    const wood = material(0xffffff, .48, 0, kit.texture(768, 1024, (ctx,w,h) => grain(ctx,w,h,'#813a22','#49181a')));
    const edge = material(0xffffff, .44, 0, kit.texture(1024, 128, (ctx,w,h) => {
        ctx.translate(w, 0);
        ctx.rotate(PI / 2);
        grain(ctx, h, w, '#d48b45', '#ac5b27');
    }));
    const cloth = material(0xffffff, .93, 0, kit.texture(384, 1536, (ctx,w,h) => {
        ctx.fillStyle = '#372039';
        ctx.fillRect(0, 0, w, h);
        ctx.lineWidth = 1.6;
        for (let j = 0; j < 66; j++) {
            for (let i = -1; i <= 4; i++) {
                const x = i * 96 + j % 2 * 48, y = j * 24;
                ctx.fillStyle = '#312039';
                ctx.strokeStyle = '#a66144';
                for (let r = 46; r > 2; r -= 8) {
                    ctx.beginPath();
                    ctx.arc(x, y, r, PI, tau);
                    ctx.fill();
                    ctx.stroke();
                }
            }
        }
        for (const x of [0, w - 23]) {
            ctx.fillStyle = '#67211d';
            ctx.fillRect(x, 0, 23, h);
            ctx.fillStyle = '#d79b58';
            for (const dx of [2, 7, 18]) ctx.fillRect(x + dx, 0, 2, h);
        }
    }));
    for (let i = -6; i <= 6; i++) box(table, wood, i * 1.14, -.16, 0, 1.132, .32, 10.8);
    box(table, ink, 0, -.43, 0, 14.63, .24, 10.61, true);
    box(table, gold, 0, -.36, 0, 14.76, .034, 10.7);
    for (const x of [-1, 1]) {
        box(table, cloth, x * 5.79, .009, 0, 2.81, .018, 10.8);
        for (const z of [-1, 1]) {
            box(table, cloth, x * 5.79, -.39, z * 5.407, 2.81, .8, .02);
            box(table, wood, x * 6.37, -1.2, z * 4.5, .68, 1.8, .68);
            box(table, gold, x * 6.37, -.74, z * 4.5, .72, .09, .72);
            box(table, ink, x * 3.55, .089, z * 3.55, .53, .18, .53, true);
        }
    }
    box(table, bronze, 0, .164, 0, 8.35, .095, 8.35, true);
    box(table, gold, 0, .212, 0, 8.39, .028, 8.39);
    box(table, edge, 0, .355, 0, 8.44, .26, 8.44, true);
    box(table, bronze, 0, .5, 0, 8.42, .035, 8.42);
    mesh(table, new T.PlaneGeometry(8.4, 8.4).rotateX(-PI / 2), material(0xffffff, .62, 0, boardMap), 0, surface, 0);

    const wicker = material(0xffffff, .58, 0, kit.texture(1024, 256, (ctx,w,h) => {
        ctx.fillStyle = '#5e2c12';
        ctx.fillRect(0, 0, w, h);
        for (let i = 0; i < 64; i++) for (let j = 0; j < 24; j++) {
            const x = i * 16, y = j * h / 24, warp = (i + j) % 2;
            const g = ctx.createLinearGradient(x, y, x + warp * 16, y + (1 - warp) * h / 24);
            g.addColorStop(0, '#7a3a1a');
            g.addColorStop(.38, warp ? '#ffd28d' : '#df9950');
            g.addColorStop(.71, '#cd8648');
            g.addColorStop(1, '#854520');
            ctx.fillStyle = g;
            ctx.fillRect(x, y, 15.8, h / 24);
        }
    }));
    const stone = new T.SphereGeometry(.228, small ? 16 : 22, 12).scale(1, .47, 1);
    const spare = new T.SphereGeometry(.219, 12, 8).scale(1, .48, 1);
    function jar(x, z, finish) {
        const bowl = group(table, x, .021, z);
        turned(bowl, bronze, 0, 0, 0, [[0,0],[.74,0],[1,.34],[1.02,.8],[.95,1.1],[.88,1.1],[.86,.73],[0,.73]]);
        turned(bowl, wicker, 0, 0, 0, [[.72,.05],[.97,.19],[1.09,.4],[1.12,.63],[1.07,.86],[.95,1.06]]);
        ring(bowl, bronze, 0, 1.074, 0, .956, .068);
        for (const [r,y] of [[.81,.1],[1.055,.9],[.995,1.052]]) ring(bowl, gold, 0, y, 0, r, .021);
        for (const [radius, y, count] of [[.68,.845,9],[.69,1.048,10],[.368,1.18,5],[0,1.26,1]]) {
            for (let i = 0; i < count; i++) {
                const a = i * tau / count + y * 2;
                const piece = mesh(bowl, spare, finish, radius * sin(a), y + random() * .045, radius * cos(a), true);
                piece.rotation.set(random() * .65, a, random() * .5 - .25);
            }
        }
        const lid = group(table, x, .02, -z * .48);
        turned(lid, wood, 0, 0, 0, [[0,0],[.69,0],[.93,.08],[1.02,.235],[1,.296],[.85,.18],[.7,.13],[0,.11]]);
        ring(lid, gold, 0, .28, 0, 1, .029);
        for (const [dx,dz] of [[.29,.22],[-.18,.29],[-.41,-.17],[.08,-.17]])
            mesh(lid, spare, finish, dx, .226, dz, true).rotation.z = dx * .38;
    }
    jar(-5.79, -1.98, black);
    jar(5.79, 1.98, white);

    const paper = new T.MeshBasicMaterial({toneMapped:false, map:kit.texture(512, 384, (ctx,w,h) => {
        const glow = ctx.createLinearGradient(0, 0, 0, h);
        glow.addColorStop(0, '#a72a16');
        glow.addColorStop(.17, '#ff983c');
        glow.addColorStop(.45, '#fff3b5');
        glow.addColorStop(.65, '#ffcf69');
        glow.addColorStop(1, '#c73314');
        ctx.fillStyle = glow;
        ctx.fillRect(0, 0, w, h);
        ctx.fillStyle = '#8b1c0eca';
        for (let i = 0; i < 5; i++) {
            ctx.save();
            ctx.translate(48 + i * 104, 172 + 50 * sin(i * 2.5));
            ctx.rotate(i * .76);
            ctx.scale(49, 77);
            maplePath(ctx);
            ctx.restore();
        }
        ctx.fillStyle = '#51100966';
        for (let j = 0; j < h; j += 14) ctx.fillRect(0, j, w, 2.8);
        for (let i = 0; i < 1700; i++) ctx.fillRect(random() * w, random() * h, .6, random() * 6);
    })});
    function lantern(parent, x, y, z, size) {
        const lamp = group(parent, x, y, z);
        lamp.scale.setScalar(size);
        turned(lamp, paper, 0, 0, 0, [[.29,.1],[.47,.24],[.53,.53],[.53,.94],[.48,1.22],[.29,1.35]], 24);
        for (const h of [.085, 1.38]) {
            box(lamp, ink, 0, h, 0, .66, .14, .66);
            box(lamp, gold, 0, h, 0, .676, .032, .676);
        }
        for (let i = 0; i < 8; i++) {
            const a = i * PI / 4;
            box(lamp, bronze, .531 * cos(a), .73, .531 * sin(a), .018, .5, .018);
        }
    }
    lantern(table, 5.86, .025, -3.96, 1.23);
    lantern(table, -5.86, .025, 3.92, 1.06);
    const lampLight = new T.PointLight(0xff721c, 5, 4.8);
    lampLight.position.set(5.86, .88, -3.96);
    scene.add(lampLight);

    const sky = new T.ShaderMaterial({
        side:T.BackSide, depthWrite:false,
        vertexShader:`
            varying vec3 ray;
            void main() {
                ray = position;
                gl_Position = projectionMatrix * vec4(mat3(viewMatrix) * position, 1.);
            }`,
        fragmentShader:`
            varying vec3 ray;
            void main() {
                vec3 d = normalize(ray);
                float r = distance(d, normalize(vec3(-.235,.096,-1.)));
                float elevation = max(0.,d.y);
                vec3 sky = mix(vec3(1.66,.37,.042),vec3(.39,.033,.081),smoothstep(.003,.179,elevation));
                sky = mix(sky,vec3(.085,.048,.19),smoothstep(.14,.49,elevation));
                float streak = sin(d.x*26.+d.z*11.+d.y*288.) + .54*sin(d.z*42.+d.y*439.);
                sky += vec3(.22,.05,.035)*smoothstep(.82,1.6,streak)*(1.-smoothstep(.08,.35,elevation));
                sky += vec3(2.5,.87,.087)*exp(-r*9.) + vec3(5.,2.6,.18)*exp(-r*32.);
                sky += vec3(12.,10.,2.)*(1.-smoothstep(.043,.044,r));
                gl_FragColor = vec4(sky,1.);
                #include <tonemapping_fragment>
                #include <colorspace_fragment>
            }`
    });
    mesh(scene, new T.SphereGeometry(160, 32, 20), sky, 0, 0, 0).renderOrder = -1;
    // Ripple the reflection from the host's single environment capture; no second scene pass.
    const pond = new T.ShaderMaterial({
        uniforms:{reflection:{value:null}, time:{value:0}}, transparent:true,
        vertexShader:`
            varying vec3 world;
            void main() {
                world = (modelMatrix * vec4(position,1.)).xyz;
                gl_Position = projectionMatrix * viewMatrix * vec4(world,1.);
            }`,
        fragmentShader:`
            varying vec3 world;
            uniform samplerCube reflection;
            uniform float time;
            void main() {
                vec2 p = world.xz;
                vec3 gaze = normalize(world-cameraPosition);
                float a = sin(p.x*3.+p.y*11.+sin(p.x*2.+time)+time*1.4);
                float b = sin(p.y*19.-p.x*2.+cos(p.y*7.-time*2.)+time);
                vec3 n = normalize(vec3(a*.022,1.,b*.031+a*.019));
                vec3 dir = reflect(gaze,n);
                vec3 light = textureCube(reflection,dir).rgb;
                float rim = pow(1.-max(0.,-gaze.y),2.);
                vec3 water = mix(vec3(.012,.10,.098),light*vec3(.68,.56,.64),.2+rim*.71);
                float glint = max(0.,dot(dir,normalize(vec3(-.235,.096,-1.))));
                water += vec3(5.,2.05,.29)*pow(glint,320.);
                float sparkle = smoothstep(1.72,1.98,a+b)*(.5+.5*cos(p.x*24.));
                water += vec3(.13,.118,.074)*sparkle;
                gl_FragColor = vec4(water,.49+.5*rim);
                #include <tonemapping_fragment>
                #include <colorspace_fragment>
            }`
    });
    mesh(scene, new T.CircleGeometry(98, 64).rotateX(-PI / 2), pond, 0, waterLevel, 0);
    const bed = kit.texture(512,512,(ctx,w,h) => {
        ctx.fillStyle = '#0c2632';
        ctx.fillRect(0,0,w,h);
        for (let i = 0; i < 1650; i++) {
            const x = random()*w, y = random()*h, r = random()*11+1;
            ctx.fillStyle = i%2 ? '#355c5c80' : '#0a1528b0';
            ctx.beginPath();
            ctx.ellipse(x,y,r,r*.55,random()*PI,0,tau);
            ctx.fill();
        }
    });
    bed.wrapS = bed.wrapT = T.RepeatWrapping;
    bed.repeat.set(7,7);
    mesh(scene, new T.CircleGeometry(34,64).rotateX(-PI/2), new T.MeshBasicMaterial({map:bed}), 0,waterLevel-1.35,0);
    const rock = new T.DodecahedronGeometry(1);
    function boulder(x, y, z, width, height, depth, finish) {
        const object = mesh(garden, rock, finish, x, y, z);
        object.scale.set(width, height, depth);
        object.rotation.y = random() * tau;
        return object;
    }
    for (let tier = 0; tier < 3; tier++) {
        const radius = 44 + tier * 19;
        const ridge = new T.CylinderGeometry(radius, radius - 16, 19, 192, 3, true);
        const pos = ridge.attributes.position;
        for (let i = 0; i < pos.count; i++) {
            const a = (i % 193) / 192 * tau;
            const peaks = sin(a * 6 + tier) * 2.7 + sin(a * 17) * 1.3 + cos(a * 31 + tier) + sin(a * 73) * .55;
            const gap = (1 - Math.cos(a - PI - .23));
            const y = 2.7 + 2.6 * tier + peaks - 4.7 * Math.exp(-gap * 13);
            pos.setY(i, (y + 8) * (pos.getY(i) / 19 + .5) - 8);
        }
        ridge.computeVertexNormals();
        const mountain = material([0x322439, 0x462448, 0x6b3f54][tier]);
        mountain.side = T.DoubleSide;
        mesh(garden, ridge, mountain, 0, 0, 0);
    }

    // Curved deck, railings and uprights of the taiko bridge.
    const bridge = group(scene, -4.7, waterLevel, -16.8);
    bridge.rotation.y = -.21;
    const arch = x => 2.48 - 1.86 * (x / 7) ** 2;
    for (let i = 0; i < 36; i++) {
        const x = -7 + 14 * i / 36, next = x + 14 / 36;
        const h = arch(x), h2 = arch(next);
        beam(bridge, wood, vector(x,h,0), vector(next,h2,0), .26, 3.4);
        for (const z of [-1.62,1.62]) {
            for (const offset of [-.13,.61,1.24]) {
                const w = offset < 0 ? .34 : offset > 1 ? .17 : .085;
                beam(bridge, vermilion, vector(x,h+offset,z), vector(next,h2+offset,z), w, w);
            }
            if (i % 3 === 0 || i === 35) {
                const px = i === 35 ? next : x, py = arch(px);
                box(bridge, vermilion, px, py + .67, z, .19, 1.82, .19);
                box(bridge, ink, px, py + 1.48, z, .23, .21, .23);
                mesh(bridge, rock, gold, px, py + 1.65, z).scale.set(.135,.18,.135);
                if (i === 6 || i === 30) {
                    box(bridge, bronze, px, .35, z, .34, 2.5, .34);
                    lantern(bridge, px, py + 1.74, z, .54);
                }
            }
        }
    }

    landscape(bridge,-4.7,-16.8);
    const shoji = new T.MeshBasicMaterial({map:kit.texture(256, 256, (ctx,w,h) => {
        const glow = ctx.createRadialGradient(140, 159, 0, 140, 159, 173);
        glow.addColorStop(0,'#ffda87');
        glow.addColorStop(1,'#b34824');
        ctx.fillStyle = glow;
        ctx.fillRect(0,0,w,h);
        ctx.fillStyle = '#54241c';
        for (let i = 0; i <= 8; i++) {
            ctx.fillRect(i * 32 - 2, 0, 4, h);
            ctx.fillRect(0, i * 32 - 2, w, 4);
        }
    })});
    function roof(parent, y, w, d, rise) {
        // Each roof course flares out at the corners; the ridge stays level.
        for (let k = 0; k < 4; k++) {
            const half = (k % 2 ? d : w) / 2, span = (k % 2 ? w : d) / 2;
            const ridge = Math.max(0, half - span) * .88;
            const side = group(parent, 0, y, 0);
            side.rotation.y = k * PI / 2;
            function tile(u, v) {
                const lift = .82 * u ** 4 * (1 - v) + rise * (.55 * v + .45 * v * v);
                return vector(u * (half * (1 - v) + ridge * v), lift, span * (1 - v));
            }
            const vertices = [], indices = [];
            for (let j = 0; j <= 4; j++) for (let i = 0; i <= 28; i++) {
                const u = i / 14 - 1, v = j / 4, p = tile(u, v);
                vertices.push(p.x, p.y, p.z);
                if (i && j) {
                    const n = vertices.length / 3 - 1;
                    indices.push(n-30,n-29,n,n-30,n,n-1);
                }
                if (i && !j) {
                    const last = tile(u-1/14,0);
                    beam(side, ink, last, p, .32);
                    beam(side, gold, last.add(vector(0,-.08,.17)), p.clone().add(vector(0,-.08,.17)), .043);
                }
                if (j && i % 2 === 0)
                    beam(side, i === 0 || i === 28 ? ink : slate, tile(u,v-.25), p, i === 0 || i === 28 ? .19 : .075);
            }
            const tiles = new T.BufferGeometry();
            tiles.setAttribute('position', new T.Float32BufferAttribute(vertices,3));
            tiles.setIndex(indices);
            tiles.computeVertexNormals();
            mesh(side, tiles, slate, 0, 0, 0);
        }
        box(parent, ink, 0, y + rise, 0, w - d + 1.3, .35, .48);
    }
    slate.side = T.DoubleSide;
    function pavilion(x, z, angle, levels) {
        const hall = group(scene, x, waterLevel, z);
        hall.rotation.y = angle;
        box(hall, granite, 0, 0, 0, 12, 1.65, 8);
        box(hall, wood, 0, .97, 0, 12.3, .38, 8.3);
        for (let i = 0; i < levels; i++) {
            const floor = group(hall, 0, 1.1 + i * 4.4, 0);
            floor.scale.set(1 - i * .119, i ? .89 : 1, 1 - i * .119);
            box(floor, bronze, 0, 1.92, 0, 9.6, 3.87, 5.8);
            box(floor, shoji, 0, 1.85, 0, 9.72, 2.6, 5.92);
            for (const dir of [-1,1]) {
                for (let j = -2; j <= 2; j++) {
                    const dx = j * 2.55, dz = dir * 3.4;
                    box(floor, vermilion, dx, 1.85, dz, .26, 3.87, .27);
                    box(floor, ink, dx, .27, dz, .35, .44, .35);
                    for (const h of [3.42,3.67]) box(floor, bronze, dx, h, dz, h - 2.6, .21, 1.35);
                    if (Math.abs(j) === 1) lantern(floor, dx, 2.04, dir*4.2, .95);
                }
                for (let j = -5; j <= 5; j++)
                    box(floor, vermilion, j, .57, dir * 3.98, .12, 1.14, .12);
                box(floor, vermilion, 0, 1.1, dir * 3.98, 10.65, .18, .18);
                box(floor, ink, 0, 3.56, dir * 3.47, 11.85, .32, .38);
            }
            box(floor, bronze, 0, 3.93, 0, 11.6, .47, 8.1);
            roof(floor, 4.05, 14, 10.3, 2.55);
        }
        if (levels > 1) {
            const y = 3.03 + levels * 4.4;
            box(hall, ink, 0, y + 1.6, 0, .16, 4, .16);
            for (let i = 0; i < 7; i++) ring(hall, gold, 0, y + i * .38, 0, .53 - i * .054, .075, 10);
        }
        landscape(hall,x,z);
    }
    pavilion(6.8, -23.6, -.47, 1);
    pavilion(-19, -35, .37, 3);
    pavilion(-9, 25, PI - .3, 2);
    pavilion(25, 6, -1.87, 1);

    const bark = material(0x382027), amber = material(0xd54108);
    const crimson = material(0xa31710), scarlet = material(0xef3511), yellow = material(0xff9f10);
    const branchShape = new T.CylinderGeometry(.69, 1, 1, 7);
    const foliage = [], tints = [];
    const foliageFinish = new T.MeshLambertMaterial({vertexColors:true, side:T.DoubleSide});
    function addFoliage(parent) {
        const leaves = new T.BufferGeometry();
        leaves.setAttribute('position', new T.Float32BufferAttribute(foliage,3));
        leaves.setAttribute('color', new T.Float32BufferAttribute(tints,3));
        leaves.computeVertexNormals();
        mesh(parent, leaves, foliageFinish, 0, 0, 0);
        foliage.length = tints.length = 0;
    }
    const canopy = new T.IcosahedronGeometry(1,1).attributes.position;
    function crown(pos, r, color, detailed) {
        for (let i = 0; i < canopy.count; i++) {
            const x = canopy.getX(i), y = canopy.getY(i), z = canopy.getZ(i);
            const reach = .97 + .1*sin(17*x + 31*z + pos.y);
            foliage.push(pos.x+r*x*reach,pos.y+r*(y*.46+.06*cos(x*4)),pos.z+r*z*reach);
            const value = (.55 + y*.36) * (.92 + .28*sin(x*9 + z*7));
            tints.push(color.r*value,color.g*value,color.b*value);
        }
        if (!detailed) return;
        const count = small ? 26 : 46;
        for (let i = 0; i < count; i++) {
            const a = random()*tau, h = random()*2 - 1;
            const radial = r*Math.sqrt(1-h*h)*(1+random()*.22);
            const cx = pos.x+cos(a)*radial, cy = pos.y+h*r*.47, cz = pos.z+sin(a)*radial;
            const length = r*(.072+random()*.116);
            const value = (1+h*.53)*(.65+random()*.54);
            for (let j = 0; j < 3; j++) {
                const angle = a + (j-1)*.89, dx = length*cos(angle), dz = length*sin(angle);
                foliage.push(cx+dz*.44,cy,cz-dx*.44, cx-dz*.44,cy+length*.34,cz+dx*.44, cx+dx,cy-length*random(),cz+dz);
                for (let k = 0; k < 3; k++) tints.push(color.r*value,color.g*value,color.b*value);
            }
        }
    }
    function tree(x, z, size, orange) {
        const mapleTree = group(scene);
        const base = vector(x, waterLevel + .2, z);
        function limb(start, dx, dy, dz, width) {
            const delta = vector(dx,dy,dz).multiplyScalar(size);
            const mid = start.clone().addScaledVector(delta, .5);
            const branch = mesh(mapleTree, branchShape, bark, mid.x, mid.y, mid.z);
            branch.scale.set(width * size, delta.length() + width * size, width * size);
            const end = start.clone().add(delta);
            branch.quaternion.setFromUnitVectors(up, delta.normalize());
            return end;
        }
        function canopyAt(pos, r) {
            const color = orange ? (random() < .6 ? amber : yellow) : (random() < .63 ? crimson : scarlet);
            crown(pos, r, color.color, Math.abs(x) < 15);
        }
        const lean = x < 0 ? 1 : -1;
        const fork = limb(base, -.49*lean, 2.67, .25, .57);
        const high = limb(fork, 1.15*lean, 2.18, -.42, .43);
        const tip = limb(high, -.57*lean, 2.25, .66, .29);
        canopyAt(tip, size * 2.34);
        for (let i = 0; i < 9; i++) {
            const a = i * 2.397 + x;
            const joint = limb(i < 3 ? fork : i < 6 ? high : tip, 1.94*cos(a), .55+random(), 1.94*sin(a), .23);
            for (const angle of [a + .63, a - .63]) {
                const end = limb(joint, 1.43*cos(angle), random()*1.66, 1.43*sin(angle), .14);
                canopyAt(end, size * (1.45+random()*.69));
            }
        }
        addFoliage(mapleTree);
        landscape(mapleTree,x,z);
    }
    for (const spec of [
        [-13.8,-8,1.12,false], [11.7,-10,1.27,false], [-19,-19,1.02,true], [17,-19,1.37,true],
        [-10.6,8,1.09,true], [11,8.8,1.1,false], [1,21,1.22,true], [-21,1,1.5,false],
        [22,-5,1.25,false], [-20,18,1.4,false], [18,21,1.5,false]
    ]) tree(...spec);
    for (let i = 0; i < 88; i++) {
        const a = tau*i/88;
        const y = waterLevel + 2 + random()*2.2;
        const r = 29 + 1.2*sin(a*6);
        crown(vector(r*cos(a),y,r*sin(a)), 2.2+random(), random()<.65 ? crimson.color : amber.color, false);
    }
    addFoliage(garden);

    for (let i = 0; i < 82; i++) {
        const a = tau * i / 82;
        const radius = 25 + 2*sin(a * 6);
        const x = radius*cos(a), z = radius*sin(a);
        const height = .85 + random() * 1.6;
        boulder(x,waterLevel,z,3.2,height,3,granite);
        boulder(x,waterLevel+height*.69,z,2.91,.81,2.83,moss);
    }
    for (const [x,z] of [[-12,-8],[11,-10],[-12,-16],[3,-18],[-10,8],[11,9],[0,21],[-17,1],[18,-5]]) {
        for (let j = 0; j < 14; j++) {
            const dx = x + random()*5 - 2.5, dz = z + random()*5 - 2.5;
            const h = .48 + random() * 1.19;
            boulder(dx,waterLevel,dz,1.7,h,1.48,granite);
            boulder(dx,waterLevel+.64*h,dz,1.62,h*.53,1.3,moss);
        }
    }
    for (const [x,z] of [[-8.9,-10.4],[7.1,-11.8],[8.7,7.8],[-9,6.2],[-13,1.8],[.4,13]]) {
        const pedestal = group(garden,x,waterLevel,z);
        boulder(x,waterLevel,z,1.56,.92,1.47,granite);
        turned(pedestal, granite, 0, 0, 0, [[.78,.5],[.74,.85],[.38,1],[.29,1.88],[.72,1.99],[.76,2.19],[0,2.19]], 8);
        box(pedestal, shoji, 0, 2.57, 0, .83, .81, .83);
        for (const dx of [-.44,.44]) for (const dz of [-.44,.44]) box(pedestal, granite, dx, 2.57, dz, .13, .82, .13);
        turned(pedestal, granite, 0, 3, 0, [[0,0],[1.26,0],[1.12,.17],[.43,.46],[.23,.65],[0,.65]], 6);
        mesh(pedestal, rock, granite, 0, 3.76, 0).scale.set(.2,.28,.2);
    }
    const lily = new T.CircleGeometry(1, 13, .15, 5.95).rotateX(-PI/2);
    const jade = material(0x28604b);
    for (let i = 0; i < 34; i++) {
        const a = random()*tau, r = 9+random()*7;
        for (let j = 0; j < 6; j++) {
            const pad = mesh(garden,lily,j % 3 ? jade : moss, r*cos(a)+random()*2, waterLevel+.01+j*.006, r*sin(a)+random()*2);
            pad.scale.setScalar(random()*.33+.13);
            pad.rotation.y = random()*tau;
        }
    }

    const petal = new T.SphereGeometry(1,7,4);
    const lotus = material(0xffb2aa);
    for (const [x,z] of [[-2,8.2],[-2.4,8.8],[2.6,-8.6],[-8.8,1.4],[8.4,-2.2]]) {
        mesh(garden,lily,jade,x,waterLevel+.052,z).scale.setScalar(.51);
        for (let i=0; i<12; i++) {
            const a = i*2.4, radius = i<7 ? .17 : .09;
            const flower = mesh(garden,petal,lotus,x+sin(a)*radius,waterLevel+.19,z+cos(a)*radius);
            flower.rotation.set(i<7 ? -.46 : -.98,a,0,'YXZ');
            flower.scale.set(.089,.044,.17);
        }
        mesh(garden,rock,gold,x,waterLevel+.23,z).scale.setScalar(.082);
    }

    // One school, with the tail bend shared by all the fish below the water.
    const body = [], colors = [], fins = [], profile = [
        [-.79,.038],[-.52,.094],[-.19,.171],[.19,.193],[.38,.172],[.61,.131],[.71,.064],[.745,.01]
    ];
    const pearl = new T.Color(0xfff3d1), orange = new T.Color(0xff4108);
    function skin(x,y,z,c) {
        body.push(x,y,z);
        colors.push(c.r,c.g,c.b);
    }
    for (let i=0; i<profile.length; i++) {
        const [z,r] = profile[i];
        for (let j=0; j<12; j++) {
            const a = j*PI/6, n = i*12+j, next = i*12+(j+1)%12;
            const patch = (i===2 && j<8) || (i===4 && j>1 && j<8) || i===5 || i===1;
            const eye = i===5 && (j===1 || j===5);
            skin(r*cos(a),1.16*r*sin(a),z,eye ? black.color : patch ? orange : pearl);
            if (i>0) fins.push(n-12,next-12,n,n,next-12,next);
        }
    }
    for (const side of [-1,1]) {
        const i = body.length/3;
        skin(.14*side,0,.31,orange);
        skin(.37*side,-.053,.059,pearl);
        skin(.28*side,-.08,-.028,pearl);
        skin(.13*side,0,.1,orange);
        skin(0,0,-.68,orange);
        skin(.2*side,.045,-1.08,pearl);
        skin(0,0,-.95,pearl);
        fins.push(i,i+1,i+2,i,i+2,i+3,i+4,i+5,i+6);
    }
    const carp = new T.BufferGeometry();
    carp.setAttribute('position',new T.Float32BufferAttribute(body,3));
    carp.setAttribute('color',new T.Float32BufferAttribute(colors,3));
    carp.setIndex(fins);
    const koi = new T.InstancedMesh(carp,new T.MeshBasicMaterial({side:T.DoubleSide,vertexColors:true}),6);
    koi.frustumCulled = false;
    scene.add(koi);
    function swim(t) {
        const pos = carp.attributes.position;
        for (let i=0; i<pos.count; i++) {
            const z = pos.getZ(i);
            pos.setX(i,body[i*3]+.16*sin(t*4+z*2)*Math.max(0,.35-z)**2);
        }
        pos.needsUpdate = true;
        for (let i=0; i<koi.count; i++) {
            const a = t*.073+i*PI/3, r = 7.55+i%3*.6;
            pose.position.set(r*sin(a),waterLevel-.37,r*cos(a));
            pose.rotation.set(0,a+PI/2,0);
            pose.scale.setScalar(.92+i%3*.18);
            pose.updateMatrix();
            koi.setMatrixAt(i,pose.matrix);
        }
        koi.instanceMatrix.needsUpdate = true;
    }

    // Fold each maple lobe around its central vein, including the fallen leaves on the lacquer.
    const maple = new T.BufferGeometry();
    const vertices = [0, .016, 0, .04, .01, .59, -.02, .01, .59];
    for (let i = -3; i <= 3; i++) {
        const a = i*.61, length = 1-i*i*.054;
        for (const dir of [-1,1]) {
            const edge = [[0,0,0],[.31,.36,.028],[.22,.72,.045],[.119,.64,.04],[0,1,.086]];
            for (let j = 1; j < edge.length; j++) {
                const [offset, distance, y] = edge[j];
                const [previous, radius, height] = edge[j-1];
                const p = a+dir*offset, q = a+dir*previous;
                vertices.push(sin(a)*length*.42,.082,-cos(a)*length*.42, sin(p)*length*distance,y,-cos(p)*length*distance,
                    sin(q)*length*radius,height,-cos(q)*length*radius);
            }
        }
    }
    maple.setAttribute('position', new T.Float32BufferAttribute(vertices,3));
    maple.computeVertexNormals();
    const leafMaterial = new T.MeshStandardMaterial({side:T.DoubleSide,roughness:.75});
    const scatter = small ? 36 : 58;
    const falling = new T.InstancedMesh(maple, leafMaterial, scatter + 34);
    scene.add(falling);
    const pose = new T.Object3D();
    for (let i = 0; i < falling.count; i++) {
        falling.setColorAt(i,[scarlet,crimson,amber,yellow][i%4].color);
        const x = (i%2 ? 1 : -1)*(.5+random()*6.62);
        pose.position.set(x, .032, (i%3 ? 1 : -1)*(4.43+random()*.78));
        pose.rotation.set(0,random()*tau,0);
        pose.scale.setScalar(.14+random()*.23);
        pose.updateMatrix();
        falling.setMatrixAt(i,pose.matrix);
    }
    falling.frustumCulled = false;
    function breeze(t) {
        for (let i = 0; i < scatter; i++) {
            const phase = i*2.4 + t*(.95 + i%5*.15);
            const y = 10 - (i*5.727 + t*(.62 + i%7*.073)) % 12;
            const x = (i%2 ? 1 : -1)*(5.5 + 6.5*(.5+.5*cos(i*3.42))) + sin(phase)*.73;
            const z = sin(i*32.4)*12 + cos(phase*.7);
            pose.position.set(x, y, z);
            pose.rotation.set(cos(phase)*1.11, phase*.67, .42+sin(phase)*.79);
            pose.scale.setScalar(.12 + .15*(i%6)/5);
            pose.updateMatrix();
            falling.setMatrixAt(i,pose.matrix);
        }
        falling.instanceMatrix.needsUpdate = true;
    }
    swim(0);
    breeze(0);
    kit.batch(garden);
    for (const part of garden.children) part.castShadow = false;
    kit.batch(table);

    const pieces = new T.InstancedMesh(stone, material(0xffffff,.25,.13), 225);
    pieces.castShadow = pieces.receiveShadow = true;
    const shade = kit.texture(64,64,ctx => {
        const fade = ctx.createRadialGradient(32,32,4,32,32,32);
        fade.addColorStop(0,'#24100cfa');
        fade.addColorStop(.56,'#2f120bae');
        fade.addColorStop(1,'#451b0d00');
        ctx.fillStyle = fade;
        ctx.fillRect(0,0,64,64);
    });
    const shadow = new T.InstancedMesh(new T.PlaneGeometry(.67,.67).rotateX(-PI/2),
        new T.MeshBasicMaterial({map:shade,transparent:true,depthWrite:false}),225);
    scene.add(pieces,shadow);
    const lastMark = group(scene);
    const red = new T.MeshBasicMaterial({color:0xd1280a,toneMapped:false});
    const light = new T.MeshBasicMaterial({color:0xffef9b,toneMapped:false});
    mesh(lastMark,new T.CylinderGeometry(.057,.057,.01,24),red,0,0,0);
    ring(lastMark,light,0,0,0,.061,.009,24);
    const pulse = ring(scene,new T.MeshBasicMaterial({color:0xffedaa,transparent:true,depthWrite:false}),0,surface+.014,0,.3,.014);
    const ghost = mesh(scene, stone, new T.MeshStandardMaterial({transparent:true,opacity:.61}), 0,0,0);
    const victory = group(scene);
    const stroke = group(victory);
    const line = new T.CylinderGeometry(.031,.031,1,12).rotateZ(-PI/2).translate(.5,0,0);
    mesh(stroke,line,red,0,0,0);
    mesh(stroke,line,light,0,.024,0).scale.set(1,.64,.53);
    const halos = [];
    for (let i = 0; i < 15; i++) halos.push(ring(victory,light,i*pitch,0,0,.203,.014,32));
    const floor = new T.Plane(up,-surface), hit = new T.Vector3();
    const translate = new T.Matrix4();
    const stoneY = surface + .107;
    let buttons, recent = -1, lastSlot, win, elapsed, length;
    pulse.visible = ghost.visible = lastMark.visible = victory.visible = false;

    function update() {
        const board = root.querySelector('.gomoku-board');
        buttons = [...root.querySelectorAll('.gomoku-grid button')];
        const preview = root.dataset.preview === 'true';
        const last = preview ? -1 : buttons.findIndex(b => b.classList.contains('gomoku-last'));
        const result = preview ? null : board?.dataset.win;
        ghost.visible = false;
        if (last !== recent || result !== win) {
            elapsed = kit.reduced ? 2 : 0;
            recent = last;
            win = result;
        }
        pieces.count = shadow.count = 0;
        function place(index, dark) {
            const x = point(index % 15), z = point(Math.floor(index / 15));
            if (index === last) {
                lastSlot = pieces.count;
                lastMark.position.set(x,stoneY+.11,z);
                pulse.position.set(x,surface+.016,z);
            }
            pieces.setColorAt(pieces.count, dark ? black.color : white.color);
            pieces.setMatrixAt(pieces.count++, translate.makeTranslation(x,stoneY,z));
            shadow.setMatrixAt(shadow.count++,translate.makeTranslation(x,surface+.003,z));
        }
        if (preview) {
            // A short opening position only for the invitation shot.
            [112,113,128,96,98,127,82,142,114,130,83,97,99].forEach((index,i) => place(index,i%2===0));
        } else {
            buttons.forEach((button,i) => {
                if (button.dataset.stone) place(i,button.dataset.stone === 'X');
            });
        }
        for (const batch of [pieces,shadow]) {
            batch.instanceMatrix.needsUpdate = true;
            batch.boundingSphere = null;
        }
        if (pieces.instanceColor) pieces.instanceColor.needsUpdate = true;
        lastMark.visible = last >= 0;
        pulse.visible = false;
        victory.visible = !!result;
        if (result) {
            const [x1,z1,x2,z2] = result.split(',').map(Number);
            const dx = x2-x1, dz = z2-z1;
            length = hypot(dx,dz) * pitch;
            victory.position.set(point(x1),stoneY+.128,point(z1));
            victory.rotation.y = -Math.atan2(dz,dx);
            const count = Math.max(Math.abs(dx),Math.abs(dz));
            halos.forEach((halo,i) => { halo.position.x = length*i/count; });
            stroke.scale.x = length;
        }
        animateMove();
    }

    function animateMove() {
        if (recent < 0) return;
        const t = Math.min(1,elapsed/.23);
        const lift = (1-t*t)*.83 + .044*sin(PI*T.MathUtils.clamp((elapsed-.23)/.12,0,1));
        const {x,z} = lastMark.position;
        lastMark.position.y = stoneY+.11+lift;
        pieces.setMatrixAt(lastSlot,translate.makeTranslation(x,stoneY+lift,z));
        pieces.instanceMatrix.needsUpdate = true;
        const progress = T.MathUtils.clamp((elapsed-.23)/.5,0,1);
        pulse.visible = progress > 0 && progress < 1;
        pulse.scale.setScalar(.73 + progress*1.74);
        pulse.material.opacity = 1-progress;
        if (victory.visible) {
            stroke.scale.x = length*T.MathUtils.smoothstep(elapsed,.27,.89);
            for (const halo of halos) halo.visible = elapsed >= .27 && halo.position.x <= stroke.scale.x+.001;
        }
    }

    function frame(t,dt) {
        const {camera} = kit;
        const {x,z} = camera.position;
        const radius = hypot(x,z);
        frustum.setFromProjectionMatrix(projection.multiplyMatrices(camera.projectionMatrix, camera.matrixWorldInverse));
        for (const part of scenery)
            part.object.visible = x*part.x + z*part.z <= radius*part.limit && frustum.intersectsBox(part.bounds);
        pond.uniforms.reflection.value = scene.environment;
        if (kit.reduced) return;
        pond.uniforms.time.value = t;
        lampLight.intensity = 5 + .16*sin(t*4) + .08*sin(t*11);
        swim(t);
        breeze(t);
        if (recent >= 0 && elapsed < .92) {
            if (elapsed < .36) kit.invalidateShadow();
            elapsed += dt;
            animateMove();
        }
    }
    function buttonAt(raycaster) {
        if (!raycaster || !raycaster.ray.intersectPlane(floor,hit)) return;
        const x = Math.round(hit.x / pitch) + 7, z = Math.round(hit.z / pitch) + 7;
        if (x < 0 || x >= 15 || z < 0 || z >= 15) return;
        const button = buttons[z*15+x];
        if (!button || button.disabled) return;
        if (raycaster.ray.direction.y > -.7) {
            if (raycaster.intersectObject(pieces, false).length) return;
            const obstacle = raycaster.intersectObject(table)[0];
            if (obstacle && obstacle.point.y > surface + .01) return;
        }
        return button;
    }
    function highlight(button) {
        ghost.visible = !!button;
        if (!button) return;
        const index = buttons.indexOf(button);
        ghost.position.set(point(index%15),stoneY,point(Math.floor(index/15)));
        ghost.material.color.copy(button.parentElement.classList.contains('gomoku-black') ? black.color : white.color);
    }
    function focusPoint(e) {
        if (buttons.includes(e.target)) highlight(e.type === 'focusin' ? e.target : null);
    }
    root.addEventListener('focusin',focusPoint);
    root.addEventListener('focusout',focusPoint);
    function view(aspect, preview, top) {
        if (preview) {
            if (aspect < 1) return {eye:[1.58,5.7,14.3],target:[0,-.04,0],fov:69};
            return {eye:[3,4.6,13.4],target:[-3.15,2.18,0],fov:43};
        }
        const angle = top ? PI/2 : 1;
        const distance = top ? 15.9 : Math.min(18,Math.max(14.7,14.13/aspect+4.2*cos(angle)));
        const fov = Math.max(35,360/PI*Math.atan(4.43/(aspect*(distance-4.2*cos(angle)))));
        const z = top ? -.43 : .21;
        return {eye:[0,surface+distance*sin(angle),z+distance*cos(angle)],target:[0,surface,z],fov};
    }
    return {
        update, frame, view,
        pick(raycaster) { buttonAt(raycaster)?.click(); },
        hover(raycaster) { highlight(buttonAt(raycaster)); },
        dispose() {
            root.removeEventListener('focusin',focusPoint);
            root.removeEventListener('focusout',focusPoint);
        }
    };
}
