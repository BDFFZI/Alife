function mountScene(root) {
    const T = THREE;
    const canvas = root.querySelector('.tg-canvas');
    const gl = canvas.getContext('webgl2', {antialias: true, alpha: false, powerPreference: 'high-performance'});
    if (!gl) {
        root.classList.add('tg-flat');
        return null;
    }

    const renderer = new T.WebGLRenderer({canvas,context:gl,antialias:true});
    renderer.toneMapping = T.ACESFilmicToneMapping;
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = T.PCFSoftShadowMap;
    renderer.shadowMap.autoUpdate = false;
    const scene = new T.Scene();
    const camera = new T.PerspectiveCamera(35,1,.08,260);
    const button = root.querySelector('.tg-camera');
    const reduced = matchMedia('(prefers-reduced-motion: reduce)').matches;
    const now = () => performance.now()*.001;
    const smooth = T.MathUtils.smoothstep;
    const clamp = T.MathUtils.clamp;
    const vector = v => new T.Vector3().fromArray(v);

    function texture(w,h,draw) {
        const surface = document.createElement('canvas');
        surface.width = w;
        surface.height = h;
        draw(surface.getContext('2d'),w,h);
        const map = new T.CanvasTexture(surface);
        map.colorSpace = T.SRGBColorSpace;
        map.anisotropy = Math.min(8,renderer.capabilities.getMaxAnisotropy());
        return map;
    }

    // Static architectural details sharing one finish use a single indexed draw.
    function batch(group) {
        const batches = new Map();
        group.updateWorldMatrix(true,true);
        const inverse = group.matrixWorld.clone().invert();
        group.traverse(part => {
            if (!part.isMesh) return;
            const g = part.geometry, m = part.material;
            const matrix = new T.Matrix4().multiplyMatrices(inverse,part.matrixWorld);
            const normals = new T.Matrix3().getNormalMatrix(matrix);
            const {position,normal,color,uv} = g.attributes;
            if (!batches.has(m)) batches.set(m,{positions:[],normals:[],colors:[],uvs:[],indices:[]});
            const b = batches.get(m), start = b.positions.length/3;
            const p = new T.Vector3();
            for (let i=0;i<position.count;i++) {
                p.fromBufferAttribute(position,i).applyMatrix4(matrix);
                b.positions.push(p.x,p.y,p.z);
                if (normal) {
                    p.fromBufferAttribute(normal,i).applyNormalMatrix(normals);
                    b.normals.push(p.x,p.y,p.z);
                }
                if (m.vertexColors) {
                    if (color) b.colors.push(color.getX(i),color.getY(i),color.getZ(i));
                    else b.colors.push(1,1,1);
                }
                if (uv) b.uvs.push(uv.getX(i),uv.getY(i));
                else b.uvs.push(0,0);
            }
            const order = g.index, negative = matrix.determinant()<0;
            for (let i=0;i<(order ? order.count : position.count);i+=3) {
                const a = start+(order ? order.getX(i) : i);
                const c = start+(order ? order.getX(i+1) : i+1);
                const d = start+(order ? order.getX(i+2) : i+2);
                b.indices.push(a,negative ? d : c,negative ? c : d);
            }
            b.cast ||= part.castShadow;
            b.receive ||= part.receiveShadow;
        });
        group.clear();
        for (const [m,b] of batches) {
            const g = new T.BufferGeometry();
            g.setIndex(b.indices);
            g.setAttribute('position',new T.Float32BufferAttribute(b.positions,3));
            if (b.normals.length === b.positions.length) g.setAttribute('normal',new T.Float32BufferAttribute(b.normals,3));
            else g.computeVertexNormals();
            if (b.colors.length) g.setAttribute('color',new T.Float32BufferAttribute(b.colors,3));
            g.setAttribute('uv',new T.Float32BufferAttribute(b.uvs,2));
            const mesh = new T.Mesh(g,m);
            mesh.castShadow = b.cast;
            mesh.receiveShadow = b.receive;
            group.add(mesh);
        }
        return group;
    }

    function dispose(group) {
        const resources = new Set();
        group.traverse(part => {
            if (part.shadow) resources.add(part.shadow);
            if (part.geometry) resources.add(part.geometry);
            if (part.isInstancedMesh) resources.add(part);
            if (!part.material) return;
            for (const m of [].concat(part.material)) {
                if (resources.has(m)) continue;
                resources.add(m);
                for (const slot of Object.values(m)) if (slot?.isTexture) resources.add(slot);
                if (m.isShaderMaterial)
                    for (const slot of Object.values(m.uniforms)) if (slot.value?.isTexture) resources.add(slot.value);
            }
        });
        if (group.background?.isTexture) resources.add(group.background);
        for (const r of resources) r.dispose();
    }

    function invalidateShadow() {
        renderer.shadowMap.needsUpdate = true;
    }

    let preview = root.dataset.preview === 'true', top = false, cameraChanged = true;
    let angle = 0, elevation = 0, zoom = 1, shot, transition;
    const aim = new T.Vector3();
    const pointers = new Map();
    function focus(target,distance) {
        if (reduced || top || preview || pointers.size || transition) return;
        shot = {start: now(), target: vector(target), distance};
    }
    const world = createWorld(T,scene,root,{camera,reduced,texture,batch,dispose,focus,invalidateShadow});
    world.update();
    // Use the actual surroundings as the light probe for metal, glass and polished wood.
    // Half-float cube captures can turn all reflective surfaces black on SwiftShader.
    const probe = new T.WebGLCubeRenderTarget(128);
    const cube = new T.CubeCamera(.15,240,probe);
    cube.position.set(0,1.8,0);
    invalidateShadow();
    cube.update(renderer,scene);
    scene.environment = probe.texture;
    invalidateShadow();

    function reset(seconds) {
        cameraChanged = true;
        angle = elevation = 0;
        zoom = 1;
        shot = null;
        transition = reduced ? null : {start:now(),eye:camera.position.clone(),aim:aim.clone(),fov:camera.fov,seconds};
    }

    function compose(time) {
        cameraChanged = false;
        const view = world.view(camera.aspect,preview,top);
        const target = vector(view.target);
        const orbit = new T.Spherical().setFromVector3(vector(view.eye).sub(target));
        orbit.theta += angle;
        orbit.phi = clamp(orbit.phi+elevation,.0002,1.52);
        orbit.radius *= zoom;
        camera.position.setFromSpherical(orbit).add(target);
        aim.copy(target);
        camera.fov = view.fov;
        if (transition) {
            const progress = smooth(time-transition.start,0,transition.seconds);
            camera.position.lerp(transition.eye,1-progress);
            aim.lerp(transition.aim,1-progress);
            camera.fov = T.MathUtils.lerp(transition.fov,camera.fov,progress);
            if (progress===1) transition = null;
        } else if (shot) {
            const age = time-shot.start;
            const progress = smooth(age,0,.32)*(1-smooth(age,.61,1.22));
            const offset = orbit.clone();
            offset.radius = Math.min(shot.distance,orbit.radius);
            offset.phi = clamp(offset.phi+.17,.55,1);
            offset.theta += (shot.target.x>0 ? -.34 : .34);
            camera.position.lerp(new T.Vector3().setFromSpherical(offset).add(shot.target),progress);
            aim.lerp(shot.target,progress);
            if (age>=1.22) shot = null;
        }
        camera.lookAt(aim);
        camera.updateProjectionMatrix();
        camera.updateMatrixWorld();
    }
    const ray = new T.Raycaster();
    function cast(event) {
        const rect = canvas.getBoundingClientRect();
        ray.setFromCamera({x:2*(event.clientX-rect.left)/rect.width-1,y:1-2*(event.clientY-rect.top)/rect.height},camera);
        return ray;
    }
    let dragged = false;
    function press(e) {
        if (preview || e.button!==0) return;
        canvas.setPointerCapture(e.pointerId);
        pointers.set(e.pointerId,e);
        dragged = pointers.size>1;
    }
    function release(e) {
        if (!pointers.delete(e.pointerId) || dragged || preview) return;
        world.pick?.(cast(e),e);
    }
    function scale(factor) {
        cameraChanged = true;
        zoom = clamp(zoom*factor,.45,1.2);
        shot = transition = null;
    }
    function move(e) {
        if (preview) return;
        const prev = pointers.get(e.pointerId);
        if (!prev) {
            world.hover?.(cast(e));
            return;
        }
        const dx = e.clientX-prev.clientX, dy = e.clientY-prev.clientY;
        if (!dragged && Math.hypot(dx,dy)<5) return;
        dragged = true;
        pointers.set(e.pointerId,e);
        const other = Array.from(pointers.values()).find(p=>p.pointerId!==e.pointerId);
        if (other) {
            const dist = p=>Math.max(1,Math.hypot(p.clientX-other.clientX,p.clientY-other.clientY));
            scale(dist(prev)/dist(e));
        } else if (!top) {
            cameraChanged = true;
            shot = transition = null;
            angle -= dx*.006;
            elevation = clamp(elevation-dy*.005,-1.45,1.3);
        }
        world.hover?.(null);
    }
    function wheel(e) {
        if (preview) return;
        e.preventDefault();
        scale(Math.exp(e.deltaY*.0011));
    }
    const events = {pointerdown:press,pointermove:move,pointerup:release,pointercancel:e=>pointers.delete(e.pointerId),
        pointerleave:()=>world.hover?.(null),wheel,dblclick:()=>reset(.55)};
    for (const [key,handler] of Object.entries(events)) canvas.addEventListener(key,handler);

    function sync() {
        cameraChanged = true;
        const setup = root.dataset.preview==='true', overhead = button.dataset.top==='true';
        if (setup!==preview || overhead!==top) {
            reset(setup!==preview ? 1.36 : .68);
            preview = setup;
            top = overhead;
        }
        world.update();
        invalidateShadow();
    }
    const observer = new MutationObserver(changes => {
        if (changes.some(change => change.target!==canvas)) sync();
    });
    const resize = new ResizeObserver(layout);
    function layout() {
        const w = root.clientWidth, h = root.clientHeight;
        if (!w || !h) return;
        camera.aspect = w/h;
        renderer.setPixelRatio(Math.min(devicePixelRatio, Math.sqrt(2150000/(w*h))));
        renderer.setSize(w,h,false);
        compose(now());
    }
    let frame, last = now();
    function draw(ms) {
        frame = requestAnimationFrame(draw);
        const t = ms*.001, dt = t-last;
        // Draw every refresh at 60–90 Hz, every other refresh at 120/144 Hz.
        if (dt<.009 && !cameraChanged && !shot && !transition && !pointers.size) return;
        last = t;
        if (preview || cameraChanged || transition || shot) compose(t);
        world.frame?.(t,Math.min(dt,.1));
        renderer.render(scene,camera);
    }
    root.classList.add('tg-rendered');
    layout();
    resize.observe(root);
    observer.observe(root,{attributes:true,childList:true,characterData:true,subtree:true});
    renderer.render(scene,camera);
    frame = requestAnimationFrame(draw);
    return {dispose() {
        cancelAnimationFrame(frame);
        observer.disconnect();
        resize.disconnect();
        for (const [key,handler] of Object.entries(events)) canvas.removeEventListener(key,handler);
        world.dispose?.();
        dispose(scene);
        probe.dispose();
        renderer.dispose();
        renderer.forceContextLoss();
    }};
}
