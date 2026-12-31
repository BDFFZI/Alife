function mountScene(stage) {
    const T = THREE;
    const canvas = stage.querySelector('canvas');
    const gl = canvas.getContext('webgl2', { antialias: true, alpha: false, powerPreference: 'high-performance' });
    if (!gl) {
        stage.classList.add('chess-2d');
        return null;
    }

    const renderer = new T.WebGLRenderer({ canvas, context: gl, antialias: true });
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = T.PCFSoftShadowMap;
    renderer.shadowMap.autoUpdate = false;
    renderer.toneMapping = T.ACESFilmicToneMapping;
    renderer.toneMappingExposure = 1.03;
    const scene = new T.Scene();
    const camera = new T.PerspectiveCamera(35, 1, .15, 70);
    const vector = (x, y, z) => new T.Vector3(x, y, z);
    let flipped = stage.dataset.flipped === 'true';
    const reduced = matchMedia('(prefers-reduced-motion: reduce)').matches;
    const now = () => performance.now() * .001;
    const smooth = T.MathUtils.smoothstep;
    const match = stage.closest('.tg-match');
    let preview = match.classList.contains('tg-setup');
    const hearth = createHearth(T);
    const room = new T.Group();
    room.add(createHall(T), createWindow(T), createLibrary(T), createFurniture(T), hearth);
    scene.add(room);
    scene.fog = new T.FogExp2(0x60422a,.012);
    const sun = new T.DirectionalLight(0xffe3b4, 5.0);
    sun.position.set(-36, 25.2, -18);
    sun.castShadow = true;
    Object.assign(sun.shadow.camera, { left: -11, right: 11, top: 9, bottom: -9, near: .5, far: 68 });
    sun.shadow.camera.updateProjectionMatrix();
    sun.shadow.mapSize.set(2048, 2048);
    sun.shadow.normalBias = .009;
    sun.shadow.bias = -.00017;
    const rim = new T.DirectionalLight(0xd0deff, 1.03);
    rim.position.set(3, 5, 6);
    scene.add(sun, sun.target, rim, new T.HemisphereLight(0xffedd3, 0xaa6337, .87));

    function paint(size, draw) {
        const tile = document.createElement('canvas');
        tile.width = tile.height = size;
        draw(tile.getContext('2d'), size);
        return new T.CanvasTexture(tile);
    }
    // Capture the lit room for specular reflections on polished pieces and brass.
    const reflection = new T.WebGLCubeRenderTarget(128);
    const probe = new T.CubeCamera(.1, 70, reflection);
    probe.position.y = 1;
    renderer.shadowMap.needsUpdate = true;
    probe.update(renderer, scene);
    scene.environment = reflection.texture;
    scene.environmentIntensity = 1.18;
    const table = createChessTable(T, false);
    table.rotation.y = flipped ? Math.PI : 0;
    const props = createRelics(T);
    scene.add(table, props);
    const factory = createChessPieces(T);
    const plane = new T.PlaneGeometry(1, 1).rotateX(-Math.PI / 2);
    const contact = paint(128, ctx => {
        const grad = ctx.createRadialGradient(64,64,0,64,64,64);
        grad.addColorStop(0, '#100900f5');
        grad.addColorStop(.47, '#0a0400cc');
        grad.addColorStop(.72, '#12070042');
        grad.addColorStop(1, '#13080000');
        ctx.fillStyle = grad;
        ctx.fillRect(0,0,128,128);
    });
    const shade = new T.MeshBasicMaterial({ map: contact, transparent: true, depthWrite: false });
    const pieces = new T.Group();
    scene.add(pieces);
    const cells = Array.from(stage.querySelectorAll('.chess-board button[data-square]'));
    const point = i => vector(i % 8 - 3.5, 0, Math.floor(i / 8) - 3.5);
    const flags = new T.Group();
    scene.add(flags);
    const marker = (shape, color, opacity) => new T.Mesh(shape,
        new T.MeshBasicMaterial({ color, transparent: true, opacity, depthWrite: false, toneMapped: false }));
    const ring = new T.RingGeometry(.386, .433, 48).rotateX(-Math.PI / 2);
    const dot = new T.CircleGeometry(.135, 32).rotateX(-Math.PI / 2);
    const signs = {
        selected: marker(ring, 0xffdc73, 1), legal: marker(dot, 0x49ffdc, .94),
        capture: marker(ring, 0xff683e, 1), check: marker(plane, 0xf21700, .62),
        last: marker(plane, 0xffbd35, .36), hover: marker(plane, 0xffeda3, .26)
    };
    const hover = signs.hover;
    hover.visible = false;
    scene.add(hover);

    // The same window projection lights the surfaces and the dust suspended along the view ray.
    const light = `
        varying vec3 chamberPosition;
        float tracery(vec3 p) {
            // Intersect a ray towards the sun with the west wall at x=-20.
            vec2 uv = p.yz + (20. + p.x) * vec2(.7,-.5);
            float arch = 1.-smoothstep(17.4,19.,uv.x+.17*abs(uv.y+9.));
            float jamb = (1.-smoothstep(5.5,6.,abs(uv.y+9.))) * smoothstep(-5.,-4.,uv.x);
            float bars = smoothstep(.022,.086,abs(fract((uv.y+15.)/3.)-.5));
            float crossbar = smoothstep(.012,.063,abs(fract(uv.x/4.)-.5));
            return arch*jamb*(.16+.84*bars)*(.32+.68*crossbar);
        }
`;
    function illuminate(shader) {
        shader.vertexShader = 'varying vec3 chamberPosition;\n' + shader.vertexShader.replace(
            '#include <project_vertex>', `#include <project_vertex>
            vec4 localPosition = vec4(transformed,1.);
            #ifdef USE_INSTANCING
                localPosition = instanceMatrix * localPosition;
            #endif
            chamberPosition = (modelMatrix * localPosition).xyz;`);
        shader.fragmentShader = light + shader.fragmentShader.replace('#include <opaque_fragment>', `
            float pane = tracery(chamberPosition);
            vec3 ray = cameraPosition-chamberPosition;
            float haze = 0.;
            for(int j=0; j<12; j++) {
                vec3 p = chamberPosition + ray*((float(j)+.5)/12.);
                float filaments = .14 + pow(.5+.5*cos((p.z-.5*p.x)*3.15),6.);
                haze += filaments * tracery(p)*clamp(1.-.046*(p.x+8.),.08,1.);
            }
            outgoingLight *= mix(vec3(.68,.69,.76),vec3(1.06,1.02,.97),pane);
            outgoingLight += vec3(.032,.019,.006)*haze*min(2.,length(ray)*.065);
            #include <opaque_fragment>`);
    }
    const materials = new Set();
    const geometries = new Set();
    function register(group) {
        group.traverse(o => {
            if (!o.material) return;
            geometries.add(o.geometry);
            for (const m of [].concat(o.material)) {
                if (materials.has(m)) continue;
                materials.add(m);
                if (m.isMeshStandardMaterial && m.onBeforeCompile === T.Material.prototype.onBeforeCompile) m.onBeforeCompile = illuminate;
                if (m.map) m.map.anisotropy = Math.min(8, renderer.capabilities.getMaxAnisotropy());
            }
        });
    }
    register(scene);
    Object.values(signs).forEach(register);

    const motes = 740, grains = 86, count = motes + grains + 32;
    const dust = new T.BufferGeometry();
    const positions = new Float32Array(count * 3);
    const sizes = new Float32Array(count);
    const seeds = Array.from({ length: count }, () => [Math.random(), Math.random(), Math.random(), Math.random()]);
    dust.setAttribute('position', new T.BufferAttribute(positions,3));
    dust.setAttribute('spark', new T.BufferAttribute(sizes,1));
    const air = new T.Points(dust, new T.ShaderMaterial({
        transparent: true, depthWrite: false, blending: T.AdditiveBlending,
        vertexShader: `attribute float spark;
            varying float strength;
            void main(){
                gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.);
                strength = spark;
                gl_PointSize = clamp((spark<0. ? 480. : 54.)*abs(spark)/gl_Position.w,1.,96.);
            }`,
        fragmentShader: `varying float strength;
            void main(){
                float r = length(gl_PointCoord-.5)*2.;
                float alpha = pow(max(0.,1.-r*r),3.);
                if(strength<0.) {
                    float rough = fract(sin(dot(floor(gl_PointCoord*48.),vec2(12.99,78.23)))*43758.54);
                    gl_FragColor=vec4(.78,.66,.53,alpha*(.075+rough*.085)*-strength);
                } else gl_FragColor=vec4(1.,.84,.65,.88*strength*alpha);
            }`
    }));
    air.frustumCulled = false;
    scene.add(air);
    register(air);
    let impact, impactTime = -10;
    function drift(time) {
        const t = time - impactTime;
        for (let i=0; i<count; i++) {
            const [a,b,c,d] = seeds[i];
            const index = i*3;
            if (i < motes) {
                const y = b*5 + Math.sin(a*80+time*.54)*.28;
                positions[index] = a*11 - 6 - y*.52 + Math.cos(c*70+time*.31)*.46;
                positions[index+1] = y;
                positions[index+2] = c*11 - 6;
                sizes[i] = (.2+d*.59)*(.64+.36*Math.cos(time*1.75+18*c));
            } else if (t >= 0 && t < 1) {
                const fine = i>=motes+grains;
                const radius = .205 + (.26+b*.77)*(1-Math.exp(-t*4));
                positions[index] = impact.x + Math.cos(a*6.283)*radius;
                positions[index+1] = .024 + (fine ? .05+c*.32 : .10+c*.68)*Math.sin(Math.PI*Math.pow(t,.74));
                positions[index+2] = impact.z + Math.sin(a*6.283)*radius;
                sizes[i] = fine ? -(.7+.44*d)*(1-t) : (.28+d*.75)*(1-t);
            } else sizes[i] = 0;
        }
        dust.attributes.position.needsUpdate = dust.attributes.spark.needsUpdate = true;
    }

    let occupied = [], paths = [], taken, moveAt = -10, cameraAt = -10, top = false;
    let frame, lastFrame = -1, needsLayout = true;
    let started = -10;
    const matches = (cell, flag) => cell.classList.contains('chess-' + flag);
    function sync() {
        const setup = match.classList.contains('tg-setup');
        if (preview !== setup) {
            preview = setup;
            started = now();
            moveAt = impactTime = -10;
            paths = [];
            resetCamera();
        }
        const reverse = stage.dataset.flipped === 'true';
        if (flipped !== reverse) {
            flipped = reverse;
            table.rotation.y = flipped ? Math.PI : 0;
        }
        const nextTop = stage.querySelector('[data-camera]').dataset.camera === 'top';
        if (top !== nextTop) {
            top = nextTop;
            cameraAt = now();
            moveAt = -10;
            needsLayout = true;
        }
        const squares = cells.map(cell => cell.dataset.piece);
        const changed = squares.some((symbol, i) => symbol !== occupied[i]?.symbol);
        if (changed) {
            const before = occupied;
            const moving = before.length && !reduced && !preview && cells.some(cell => matches(cell,'landing'));
            const destination = cells.findIndex(cell => matches(cell, 'landing'));
            const from = cells.findIndex((cell,i) => i !== destination && matches(cell,'last'));
            const victim = cells.findIndex(cell => matches(cell,'taken'));
            paths = [];
            pieces.clear();
            function add(symbol, index) {
                const model = factory(symbol);
                model.position.copy(point(index));
                model.userData.index = index;
                const shadow = new T.Mesh(plane, shade);
                shadow.position.copy(model.position);
                shadow.position.y = .006;
                shadow.scale.setScalar(symbol.toLowerCase() === 'p' ? .94 : 1.13);
                pieces.add(model, shadow);
                register(model);
                return { model, shadow, symbol };
            }
            occupied = squares.map((symbol,i) => {
                if (symbol === '.') return { symbol };
                const piece = add(symbol, i);
                if (moving && symbol !== before[i].symbol && from >= 0) {
                    const source = i === destination ? from :
                        before.findIndex((p,j) => p.symbol === symbol && squares[j] === '.');
                    if (source >= 0) paths.push({ ...piece, start: point(source), end: point(i) });
                }
                return piece;
            });
            taken = moving && victim >= 0 && before[victim].model ? add(before[victim].symbol, victim) : null;
            if (paths.length) {
                moveAt = now();
                impact = point(destination);
                impactTime = moveAt + .52;
            }
            renderer.shadowMap.needsUpdate = true;
        }
        flags.clear();
        cells.forEach((cell,i) => {
            for (const key of ['check','selected','capture','legal','last']) {
                if (!matches(cell,key)) continue;
                const badge = signs[key].clone();
                badge.position.copy(point(i));
                badge.position.y = .012;
                flags.add(badge);
                break;
            }
        });
        hover.visible = false;
    }
    function travel(time) {
        if (!paths.length) return;
        const t = T.MathUtils.clamp((time - moveAt)/.52,0,1);
        for (const path of paths) {
            path.model.position.lerpVectors(path.start, path.end, smooth(t,0,1));
            path.shadow.position.copy(path.model.position);
            path.shadow.position.y = .006;
            path.model.position.y = Math.sin(t*Math.PI) * (path.symbol.toLowerCase()==='n' ? 1.13 : .52);
            path.model.rotation.z = -.065*Math.sin(t*2*Math.PI);
        }
        if (taken) {
            const fall = smooth(t,.29,.86);
            taken.model.scale.setScalar(1-fall);
            taken.model.rotation.z = -1.25*fall;
            taken.shadow.visible = fall < .73;
            taken.model.visible = fall < 1;
        }
        if (t === 1) paths = [];
        renderer.shadowMap.needsUpdate = true;
    }

    function resize() {
        const width = stage.clientWidth, height = stage.clientHeight;
        if (!width || !height) return;
        camera.aspect = width/height;
        renderer.setPixelRatio(Math.min(devicePixelRatio, Math.sqrt(2200000/(width*height))));
        renderer.setSize(width,height,false);

        needsLayout = true;
    }
    const pointers = new Map();
    let yaw = 0, pitch = .855, radius = 16.3, dragged = false;
    function resetCamera() {
        yaw = 0;
        pitch = .855;
        radius = 16.3;
        needsLayout = true;
    }
    function compose(time) {
        const portrait = camera.aspect < .92;
        const progress = reduced ? 1 : smooth(time-started,0,1.8);
        const intro = preview ? progress : 1-progress;
        const age = time-moveAt;
        const shot = !top && !reduced && !preview ? smooth(age,0,.4)*(1-smooth(age,.7,1.35)) : 0;
        const blend = reduced ? 1 : smooth(time-cameraAt,0,.6);
        const overhead = top ? blend : 1-blend;
        const angle = T.MathUtils.lerp(pitch,1.569,overhead);
        const distance = T.MathUtils.lerp(radius,16.9,overhead);
        const azimuth = yaw*(1-overhead);
        const focus = vector(0,.2,0);
        camera.position.set(Math.sin(azimuth)*Math.cos(angle)*distance,Math.sin(angle)*distance+.2,
            Math.cos(azimuth)*Math.cos(angle)*distance);
        camera.fov = T.MathUtils.lerp(Math.max(35,2*Math.atan(5.12/(camera.aspect*(16.3-4.55*Math.cos(angle))))*180/Math.PI),36,intro);
        if (intro > 0) {
            const breathe = reduced ? 0 : .46*Math.sin(time*.16);
            camera.position.lerp(vector(4.75+breathe,1.94,7.36),intro);
            focus.lerp(vector(portrait ? 1.65 : -.55,portrait ? .19 : .69,1.13),intro);
        }
        if (shot) {
            const side = impact.x > 0 ? -1 : 1;
            const close = impact.clone().add(vector(side*(1.8+age*.7),3.35,3.5));
            focus.lerp(impact.clone().add(vector(0,.45,0)),shot);
            camera.position.lerp(close,shot);
        }
        camera.lookAt(focus);
        camera.updateMatrixWorld();
        camera.updateProjectionMatrix();
        camera.projectionMatrix.elements[9] = (portrait ? .096 : -.016) + .11*overhead - .026*intro;
        camera.projectionMatrixInverse.copy(camera.projectionMatrix).invert();
        // Pointer hits use the raycaster. Only keyboard focus needs DOM bounds mid-flight.
        if (!preview && ((!intro && !shot && blend === 1) || stage.matches(':focus-within'))) {
            for (let i=0; i<64; i++) {
                const center = point(i).project(camera);
                const corner = point(i).add(vector(.5,0,.5)).project(camera);
                const w = Math.abs(center.x-corner.x)*85, h = Math.abs(center.y-corner.y)*85;
                cells[i].style.cssText = 'left:'+((1+center.x)*50-w*.5)+'%;top:'+((1-center.y)*50-h*.5)+'%;width:'+w+'%;height:'+h+'%';
            }
        }
        needsLayout = false;
    }
    const ray = new T.Raycaster();
    const ground = new T.Plane(vector(0,1,0),0);
    function pick(e) {
        const rect = canvas.getBoundingClientRect();
        ray.setFromCamera({x:(e.clientX-rect.left)/rect.width*2-1,y:1-(e.clientY-rect.top)/rect.height*2},camera);
        const p = ray.ray.intersectPlane(ground, new T.Vector3());
        if (!p) return -1;
        const i = Math.abs(p.x)<4 && Math.abs(p.z)<4 ? Math.floor(p.x+4)+8*Math.floor(p.z+4) : -1;
        // A tall piece can project over its neighbour. Always honour the centre of a tile.
        if (i >= 0 && (matches(cells[i],'legal') || p.distanceToSquared(point(i)) < .123)) return i;
        const hit = ray.intersectObjects(pieces.children,true).find(h=>h.object.parent !== pieces);
        if (!hit) return i;
        let node = hit.object;
        while (node.parent !== pieces) node = node.parent;
        return node.userData.index;
    }
    function press(e) {
        if (preview || e.button !== 0) return;
        canvas.setPointerCapture(e.pointerId);
        pointers.set(e.pointerId, e);
        dragged = pointers.size > 1;
    }
    function zoom(factor) {
        radius = T.MathUtils.clamp(radius*factor,5.65,19.35);
        needsLayout = true;
    }
    function wheel(e) {
        if (top || preview) return;
        e.preventDefault();
        zoom(Math.exp(e.deltaY*.0012));
    }
    function cancel(e) { pointers.delete(e.pointerId); }
    function release(e) {
        if (!pointers.has(e.pointerId)) return;
        cancel(e);
        if (dragged || preview) return;
        const i = pick(e);
        if (i >= 0 && !cells[i].disabled) cells[i].click();
    }
    function move(e) {
        if (preview) return;
        const prev = pointers.get(e.pointerId);
        if (prev) {
            const dx = e.clientX-prev.clientX, dy = e.clientY-prev.clientY;
            if (!dragged && Math.hypot(dx,dy)<5) return;
            dragged = true;
            pointers.set(e.pointerId,e);
            if (top) return;
            const other = Array.from(pointers.values()).find(p => p.pointerId !== e.pointerId);
            if (other) {
                const dist = p => Math.max(1, Math.hypot(other.clientX-p.clientX,other.clientY-p.clientY));
                zoom(dist(prev)/dist(e));
            } else {
                yaw -= dx*.007;
                pitch = T.MathUtils.clamp(pitch+dy*.005,.095,1.49);
            }
            moveAt = started = -10;
            hover.visible = false;
            needsLayout = true;
            return;
        }
        const i = pick(e);
        hover.visible = i >= 0 && !cells[i].disabled;
        if (hover.visible) {
            hover.position.copy(point(i));
            hover.position.y = .016;
        }
        canvas.style.cursor = hover.visible ? 'pointer' : 'default';
    }
    function leave() { hover.visible = false; }
    function reset(e) {
        if (!preview && pick(e)<0) resetCamera();
    }
    const events = {pointerdown:press, pointerup:release, pointermove:move, pointercancel:cancel,
        pointerleave:leave, wheel, dblclick:reset};
    const observe = new MutationObserver(sync);
    const box = new ResizeObserver(resize);
    let lastMotion = false;
    function draw(ms) {
        frame = requestAnimationFrame(draw);
        const time = ms*.001;
        const motion = !reduced && (time-started<2.16 || time-moveAt<1.42 || time-cameraAt<.66);
        if (!needsLayout && !motion && time-lastFrame<.009) return;
        if (needsLayout || preview || motion || lastMotion) compose(time);
        lastMotion = motion;
        travel(time);
        if (!reduced) {
            drift(time);
            hearth.userData.update(time);
            props.userData.update(time);
        }
        renderer.render(scene, camera);
        lastFrame = time;
    }
    stage.classList.add('chess-3d');
    resize();
    sync();
    box.observe(stage);
    observe.observe(match,{attributes:true,attributeFilter:["class"]});
    observe.observe(stage, {subtree:true,attributes:true,attributeFilter:['class','data-piece','data-camera','data-flipped']});
    for (const [event, handler] of Object.entries(events)) canvas.addEventListener(event,handler);
    draw(performance.now());
    return {dispose() {
        cancelAnimationFrame(frame);
        observe.disconnect();
        box.disconnect();
        for (const [event, handler] of Object.entries(events)) canvas.removeEventListener(event,handler);
        reflection.dispose();
        const textures = new Set();
        for (const m of materials) {
            for (const v of Object.values(m)) if (v?.isTexture) textures.add(v);
            m.dispose();
        }
        textures.forEach(t=>t.dispose());
        geometries.forEach(g=>g.dispose());
        sun.shadow.dispose();
        renderer.dispose();
        renderer.forceContextLoss();
    }};
}
