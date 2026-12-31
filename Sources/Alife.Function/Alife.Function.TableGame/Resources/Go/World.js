function createWorld(THREE, scene, root, kit) {
    const T = THREE, tau = 2 * Math.PI, up = new T.Vector3(0, 1, 0);
    const {sin, cos, sqrt, PI} = Math;
    const woodTop = -1.23, floor = -3.75, lake = -4.7;
    let seed = 581;
    function random() {
        seed = (Math.imul(1664525, seed) + 1013904223) >>> 0;
        return seed / 4294967296;
    }

    function group(parent, x = 0, y = 0, z = 0) {
        const part = new T.Group();
        part.position.set(x, y, z);
        parent.add(part);
        return part;
    }
    function finish(color, roughness = .7, metalness = 0, map = null) {
        return new T.MeshStandardMaterial({color, roughness, metalness, map});
    }
    function mesh(parent, geometry, material, x = 0, y = 0, z = 0, shadow = false) {
        const part = new T.Mesh(geometry, material);
        part.position.set(x, y, z);
        part.receiveShadow = part.castShadow = shadow;
        parent.add(part);
        return part;
    }
    const cube = new T.BoxGeometry();
    function box(parent, material, x, y, z, width, height, depth, shadow = false) {
        const part = mesh(parent, cube, material, x, y, z, shadow);
        part.scale.set(width, height, depth);
        return part;
    }
    function lathe(parent, material, x, y, z, outline, count = 36, shadow = true) {
        return mesh(parent, new T.LatheGeometry(outline.map(([r,h]) => new T.Vector2(r,h)), count),
            material, x, y, z, shadow);
    }
    function beam(parent, material, from, to, start, end = start, sides = 8, shadow = false) {
        const center = from.clone().lerp(to, .5);
        const axis = to.clone().sub(from);
        const part = mesh(parent, new T.CylinderGeometry(end, start, axis.length(), sides),
            material, center.x, center.y, center.z, shadow);
        part.quaternion.setFromUnitVectors(up, axis.normalize());
        return part;
    }
    function band(parent, material, x, y, z, radius, thickness, sides = 40) {
        const part = mesh(parent, new T.TorusGeometry(radius, thickness, 5, sides), material, x, y, z);
        part.rotation.x = PI/2;
        return part;
    }

    // Grain follows the cut of the timber. Long fibres run north to south across the goban.
    function grain(ctx, width, height, base, horizontal) {
        ctx.save();
        ctx.fillStyle = base;
        ctx.fillRect(0, 0, width, height);
        if (horizontal) {
            ctx.transform(0, 1, 1, 0, 0, 0);
            [width, height] = [height, width];
        }
        for (let i = 0; i < width * 2; i++) {
            const x = random() * width;
            const wave = 16 * sin(x * .014) + 4 * sin(x * .038);
            ctx.beginPath();
            ctx.moveTo(x, -1);
            ctx.bezierCurveTo(x + wave, height * .32, x - .8 * wave, height * .8, x, height + 1);
            ctx.lineWidth = random() * (i % 7 ? 1.5 : 9) + .2;
            ctx.strokeStyle = random() < .48 ? '#481b08' : '#ffde99';
            ctx.globalAlpha = random() * .105;
            ctx.stroke();
        }
        for (let i = 0; i < width * 13; i++) {
            ctx.fillStyle = i % 3 ? '#37160418' : '#ffdea520';
            ctx.globalAlpha = random();
            ctx.fillRect(random()*width, random()*height, .8, 2 + random()*24);
        }
        ctx.restore();
    }
    function timber(base, horizontal, roughness) {
        return finish(0xffffff, roughness, 0, kit.texture(768,512,(c,w,h) => grain(c,w,h,base,horizontal)));
    }
    const cedar = timber('#602d20', true, .38), cypress = timber('#321d1a', true, .48);
    const kaya = timber('#c88a48', true, .52), lacquer = timber('#70321b', true, .27);
    const bronze = finish(0xab793e,.34,.68), gold = finish(0xefbc65,.32,.63);
    const jade = finish(0x196459,.32,.18), ink = finish(0x161c21,.3,.14);
    const paper = new T.MeshBasicMaterial({color:0xffc174, toneMapped:false});
    const table = group(scene);

    // Bevels leave the top UVs in board units so the grid and the hit plane coincide.
    function slab(parent, material, width, depth, top, thickness, bevel) {
        const geometry = new T.BoxGeometry(width, thickness, depth, 4, 4, 4);
        const {position,normal,uv} = geometry.attributes;
        const p = new T.Vector3(), n = new T.Vector3(), extent = new T.Vector3(width, thickness, depth).multiplyScalar(.5);
        const inner = extent.clone().addScalar(-bevel);
        const minimum = inner.clone().negate();
        for (let i=0; i<position.count; i++) {
            p.fromBufferAttribute(position, i);
            n.copy(p).divide(extent);
            p.clamp(minimum,inner);
            for (const axis of ['x','y','z']) {
                if (Math.abs(n[axis]) > .25) p[axis] = Math.sign(n[axis])*inner[axis];
                n[axis] = Math.abs(n[axis]) > .75 ? Math.sign(n[axis]) : 0;
            }
            n.normalize();
            p.addScaledVector(n, bevel);
            normal.setXYZ(i,n.x,n.y,n.z);
            position.setXYZ(i,p.x,p.y,p.z);
            if (n.y > 0 || material.map === face) uv.setXY(i,.5 + p.x/width,.5 - p.z/depth);
            else uv.setXY(i,.5 + (Math.abs(n.x) > .7 ? p.z/depth : p.x/width),.5 + p.y/thickness);
        }
        return mesh(parent,geometry,material,0,top - thickness/2,0,true);
    }

    const face = kit.texture(1536,1536,(c,w,h) => {
        grain(c,w,h,'#e9ae61',false);
        c.scale(w/10,h/10);
        const glow = c.createRadialGradient(5,5,2,5,5,6.8);
        glow.addColorStop(0,'#ffda8c4f');
        glow.addColorStop(.8,'#b65a130c');
        glow.addColorStop(1,'#63290545');
        c.fillStyle = glow;
        c.fillRect(0,0,10,10);
        c.strokeStyle = c.fillStyle = '#361e12';
        c.lineWidth = .038;
        c.strokeRect(1,1,8,8);
        c.lineWidth = .028;
        c.textAlign = 'center';
        c.textBaseline = 'middle';
        c.font = 'bold .33px Georgia, serif';
        for (let i=1; i<=9; i++) {
            if (i>1 && i<9) {
                c.beginPath();
                c.moveTo(1,i); c.lineTo(9,i);
                c.moveTo(i,1); c.lineTo(i,9);
                c.stroke();
            }
            for (const edge of [.34,9.66]) {
                c.fillText('ABCDEFGHJ'[i-1],i,edge);
                c.fillText(10-i,edge,i);
            }
        }
        for (const [x,z] of [[3,3],[3,7],[7,3],[7,7],[5,5]]) {
            c.beginPath();
            c.arc(x,z,.093,0,tau);
            c.fill();
        }
        for (let i=0; i<4; i++) {
            c.lineWidth = .021;
            c.beginPath();
            c.moveTo(.15,.87); c.lineTo(.15,.15); c.lineTo(.87,.15);
            c.moveTo(.25,.57); c.lineTo(.25,.25); c.lineTo(.57,.25);
            c.moveTo(.37,.67); c.lineTo(.37,.37); c.lineTo(.67,.37);
            c.stroke();
            c.translate(10,0); c.rotate(PI/2);
        }
    });
    slab(table,finish(0xffffff,.55,0,face),10,10,0,.14,.053);
    slab(table,kaya,9.985,9.985,-.105,.70,.055);
    slab(table,bronze,9.91,9.91,-.73,.051,.019);
    slab(table,cypress,9.8,9.8,-.78,.12,.05);
    for (const x of [-4.25,4.25]) for (const z of [-4.25,4.25])
        lathe(table,kaya,x,woodTop+.05,z,[[.22,0],[.29,.05],[.2,.11],[.32,.22],[.31,.31]],10);
    slab(table,cedar,18.8,12.6,woodTop,.42,.13);
    slab(table,bronze,18.71,12.51,woodTop-.34,.073,.03);
    slab(table,cypress,18.4,12.2,woodTop-.4,.48,.12);

    const silk = kit.texture(1024,768,(c,w,h) => {
        c.fillStyle='#134d4b';
        c.fillRect(0,0,w,h);
        c.strokeStyle='#95b89c50';
        for (let j = -1; j < 26; j++) for (let i = -1; i < 18; i++) {
            const x = i*64 + j%2*32, y = j*32;
            c.beginPath();
            for (let r=5; r<33; r+=5) {
                c.moveTo(x-r,y);
                c.arc(x,y,r,PI,tau);
            }
            c.stroke();
        }
        c.fillStyle='#26172f33';
        for (let i=1; i<w; i+=3) c.fillRect(i,0,1,h);
        c.fillStyle='#ffde901f';
        for (let i=1; i<h; i+=3) c.fillRect(0,i,w,1);
        c.strokeStyle='#dfb467';
        for (const inset of [6,10,25,35]) {
            c.lineWidth = inset===10 ? 4 : 1.6;
            c.strokeRect(inset,inset,w-2*inset,h-2*inset);
        }
        c.setLineDash([7,5,2,5]);
        c.lineWidth = 4;
        c.strokeRect(18,18,w-36,h-36);
    });
    box(table,finish(0xffffff,.81,0,silk),0,woodTop+.025,0,17.3,.05,11.62,true);
    for (const side of [-1,1]) {
        box(table,gold,0,woodTop+.002,side*6.02,18.22,.018,.027);
        box(table,gold,side*9.09,woodTop+.002,0,.027,.018,12.04);
        for (const end of [-1,1]) {
            const corner = group(table,side*8.8,woodTop+.024,end*5.73);
            corner.scale.set(side,1,end);
            box(corner,bronze,.32,0,-.5,.28,.047,1.9);
            box(corner,bronze,-.5,0,.32,1.9,.047,.28);
            for (const s of [.1,.45,.8,1.15]) for (const [x,z] of [[-s,.34],[.34,-s]])
                mesh(corner,new T.SphereGeometry(.061,8,6),gold,x,.017,z);
            box(corner,cypress,-.34,-1.77,-.34,.71,1.98,.71,true);
            for(const y of [-1,-2.33]) box(corner,bronze,-.34,y,-.34,.76,.09,.76);
        }
    }

    const stoneProfile = [[0,0],[.135,.008],[.26,.035],[.38,.083],[.445,.135],[.464,.18],
        [.459,.212],[.427,.258],[.36,.302],[.27,.337],[.14,.367],[0,.378]];
    const stone = new T.LatheGeometry(stoneProfile.map(([r,h]) => new T.Vector2(r,h)),28);
    const shell = kit.texture(256,256,(c,w,h) => {
        const nacre = c.createLinearGradient(0,0,0,h);
        nacre.addColorStop(0,'#fffcf1');
        nacre.addColorStop(.41,'#eeeedd');
        nacre.addColorStop(.69,'#c3c6bf');
        nacre.addColorStop(1,'#979b99');
        c.fillStyle = nacre; c.fillRect(0,0,w,h);
        for (let i=0;i<64;i++) {
            c.strokeStyle = i%3 ? '#8c868211' : '#a18b7022';
            c.beginPath();
            for (let j=0; j<=64; j++) c.lineTo(j*4,i*5+7*sin(j*tau/64+i*.04));
            c.stroke();
        }
    });
    const black = finish(0x10131b,.22,.08), white = finish(0xf5fbff,.245,.05,shell);
    const smallStone = new T.LatheGeometry(stoneProfile.map(([r,h]) => new T.Vector2(r*.85,h*.85)),16);
    const potX = 6.94, potZ = 2.22, lidZ = 1.65;
    for (const side of [-1,1]) {
        const pot = group(table,side*potX,woodTop+.05,side*potZ);
        lathe(pot,lacquer,0,0,0,[[0,0],[.86,0],[.94,.04],[.94,.12],[1.19,.21],[1.45,.42],
            [1.58,.71],[1.61,.98],[1.55,1.26],[1.39,1.51],[1.26,1.61],[1.27,1.7],[1.19,1.74],
            [1.12,1.68],[1.11,1.58],[1.34,1.19],[1.37,.92],[1.15,.55],[0,.38]],52);
        for (const [y,r] of [[.11,.94],[.47,1.48],[1.47,1.42],[1.52,1.38],[1.7,1.255]]) band(pot,gold,0,y,0,r,.016);
        const lid = group(table,side*potX,woodTop+.05,-side*lidZ);
        lathe(lid,lacquer,0,0,0,[[0,0],[.62,0],[.68,.04],[.68,.13],[.93,.18],[1.23,.32],
            [1.35,.47],[1.35,.55],[1.29,.58],[1.23,.53],[1.13,.43],[.89,.32],[.58,.25],[0,.24]],48);
        band(lid,gold,0,.515,0,1.35,.021);
        band(lid,bronze,0,.255,0,.56,.013);
        const material = side>0 ? black : white;
        lathe(pot,ink,0,0,0,[[1.29,1.22],[0,1.22]],24);
        for (let layer=0; layer<2; layer++) {
            for(let j=0; j<6; j++) {
                const a = j*tau/5 + side + layer*.54, r = j===5 ? 0 : .689;
                const part = mesh(pot,smallStone,material,r*cos(a),1.13+layer*.32+(j===5 ? .18 : 0)+random()*.056,r*sin(a),true);
                part.rotation.set((random()-.5)*.26,random()*tau,(random()-.5)*.26);
            }
        }
    }

    // A celadon incense burner and plum sprig frame opposite corners of the mat.
    const incense = group(table,-7.15,woodTop+.05,4.1);
    const glaze = finish(0x75aca1,.24,.09);
    lathe(incense,bronze,0,0,0,[[0,0],[.87,0],[.95,.09],[.91,.13],[.29,.14]],40);
    lathe(incense,glaze,0,0,0,[[.41,.12],[.45,.21],[.72,.33],[.83,.5],[.79,.69],[.59,.83],[.57,.95]],40);
    lathe(incense,bronze,0,0,0,[[.64,.88],[.66,.97],[.58,1],[.47,1.16],[.23,1.25],[.1,1.3],
        [.16,1.39],[.1,1.48],[0,1.52]],36);
    band(incense,gold,0,.99,0,.6,.019);
    for (const side of [-1,1]) band(incense,bronze,side*.82,.8,0,.23,.05,18).rotation.x=0;
    for (let j=0; j<16; j++) {
        const a = j*tau/16;
        mesh(incense,new T.SphereGeometry(.066,7,4),ink,.47*cos(a),1.11,.47*sin(a));
    }
    const blush = finish(0xffbabb,.55);
    const plum = group(table,6.85,woodTop+.05,-4.32);
    lathe(plum,glaze,0,0,0,[[.4,0],[.43,.1],[.7,.32],[.76,.65],[.65,.94],[.29,1.24],
        [.21,1.69],[.31,1.83],[.22,1.84],[.15,1.53]],32);
    band(plum,gold,0,1.83,0,.294,.021);
    for (let j=0; j<3; j++) {
        let start = new T.Vector3(0,1.5,0);
        for (let i=0; i<6; i++) {
            const next = start.clone().add(new T.Vector3(.4*(j-1)+random()*.35-.17,random()*.46+.19,random()*.54-.28));
            beam(plum,cypress,start,next,.056-i*.007,.049-i*.007,6);
            if (i>0) {
                const twig = next.clone().add(new T.Vector3(random()-.5,.33,random()-.5));
                beam(plum,cypress,next,twig,.025,.01,5);
                blossom(twig,.85);
                blossom(next,.63);
            }
            start = next;
        }
    }
    function blossom(point,scale) {
        const flower = group(plum,point.x,point.y,point.z);
        flower.rotation.set(random()*1.8,random()*tau,random()*.8);
        flower.scale.setScalar(scale);
        for (let k=0; k<5; k++) {
            const a = k*tau/5;
            const petal = mesh(flower,new T.IcosahedronGeometry(.12),blush,.12*cos(a),.014,.12*sin(a));
            petal.scale.y=.53;
        }
        mesh(flower,new T.IcosahedronGeometry(.064),gold,0,.066,0);
    }
    for(let i=0;i<22;i++) {
        const x=5.34+random()*2.96, z=-1.82-random()*3.53;
        if (Math.hypot(x-potX,z+lidZ)<1.4 || Math.hypot(x-6.85,z+4.32)<.8) continue;
        const petal=mesh(table,new T.IcosahedronGeometry(.125,0),blush,x,woodTop+.088,z);
        petal.scale.set(.72,.19,1.17);
        petal.rotation.y=random()*tau;
    }
    kit.batch(table);

    scene.background = new T.Color(0xffdfaf);
    scene.fog = new T.FogExp2(0xffecd4,.0095);
    scene.environmentIntensity = .4;
    scene.add(new T.HemisphereLight(0xfff6e8,0x779092,1.04));
    const sun = new T.DirectionalLight(0xffdead,2.05);
    sun.position.set(14,14,-10);
    sun.castShadow = true;
    sun.shadow.mapSize.set(1536,1536);
    Object.assign(sun.shadow.camera,{left:-13,right:13,top:13,bottom:-13,near:.5,far:46});
    sun.shadow.normalBias = .013;
    sun.shadow.bias = -.00028;
    scene.add(sun);
    const fill = new T.DirectionalLight(0xc4eaff,.64);
    fill.position.set(-7,5,8);
    scene.add(fill);

    const sky = new T.ShaderMaterial({
        side:T.BackSide, depthWrite:false,
        vertexShader:`varying vec3 vDirection;
            void main(){
                vDirection=position;
                gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);
            }`,
        fragmentShader:`varying vec3 vDirection;
            void main(){
                vec3 d=normalize(vDirection);
                float r=length(d-normalize(vec3(.267,.074,-1.)));
                vec3 sky=mix(vec3(1.58,.82,.44),vec3(.11,.39,.5),smoothstep(-.03,.29,d.y));
                sky+=vec3(1.,.39,.067)*(.56*exp(-r*4.)+2.*exp(-r*18.));
                sky+=vec3(3.,3.,1.9)*(1.-smoothstep(.034,.036,r));
                gl_FragColor=vec4(sky,1.);
                #include <tonemapping_fragment>
                #include <colorspace_fragment>
            }`
    });
    mesh(scene,new T.SphereGeometry(191,40,24),sky);
    const clock = {value:0};
    const water = new T.ShaderMaterial({
        uniforms:{time:clock},transparent:true,depthWrite:false,
        vertexShader:`varying vec3 p;
            void main(){
                p=(modelMatrix*vec4(position,1.)).xyz;
                gl_Position=projectionMatrix*viewMatrix*vec4(p,1.);
            }`,
        fragmentShader:`uniform float time;
            varying vec3 p;
            float hash(vec2 v){return fract(52.982*fract(dot(v,vec2(.06711,.00583))));}
            float noise(vec2 v){
                vec2 i=floor(v), f=fract(v);
                f=f*f*(3.-2.*f);
                return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),mix(hash(i+vec2(0,1)),hash(i+1.),f.x),f.y);
            }
            void main(){
                vec3 eye=normalize(p-cameraPosition);
                vec2 uv=p.xz*vec2(.58,3.6);
                float n=noise(uv+vec2(time*.33,time*.48))*.55+noise(uv*1.82-time*.64)*.32+noise(uv*4.+time*.82)*.13;
                float ripple=sin(p.z*4.+time+n*6.)*.024;
                float path=abs(eye.x+.267*eye.z+(n-.5)*.35+ripple);
                float haze=smoothstep(30.,90.,length(p-cameraPosition));
                vec3 color=mix(vec3(.012,.091,.105),vec3(.32,.59,.53),clamp(n*.83+(.23+eye.y)*.85+ripple,0.,1.));
                color=mix(color,vec3(1.24,.92,.56),haze);
                color+=vec3(1.,.58,.21)*(exp(-path*10.)*.74+smoothstep(.58,.74,n)*4.1*exp(-path*14.));
                color+=smoothstep(.8,.89,n)*.36;
                gl_FragColor=vec4(color,clamp(.63+n*.18+haze*.25,.6,1.));
                #include <tonemapping_fragment>
                #include <colorspace_fragment>
            }`
    });
    mesh(scene,new T.PlaneGeometry(290,290),water,0,lake,0).rotation.x=-PI/2;
    const landscape = group(scene), grove = group(scene);
    const mountains = group(scene);
    const rockFinish = new T.MeshLambertMaterial({vertexColors:true});
    const terrain = new T.MeshBasicMaterial({vertexColors:true,fog:false});
    const moss = new T.Color(0x366355);
    const cliff = new T.Color(0x536467);
    // Broken concentric ridges leave a channel to the sunrise. Cool rock fades into
    // warm mist at water level, and farther ridges pick up more scattered light.
    const mist = new T.Color(0xffdab0);
    for (let ring=0; ring<3; ring++) {
        const sides=274, rows=8;
        const points=[], colors=[], indices=[];
        for (let i=0; i<sides; i++) {
            const a=i*tau/sides, radius=105-ring*27;
            const crease=.52+.21*sin(a*10+ring*4)+.12*cos(a*23+ring)+.073*sin(a*61)+.083*random();
            const gap=T.MathUtils.smoothstep(Math.abs(sin((a-.267)*.5)),.01,.24+.05*ring);
            const height=(.06+.37*gap*crease)*radius*(1-ring*.18);
            const crag=4.1*sin(a*18+ring)+random()*3.7;
            const base=new T.Color(0x133d44).lerp(new T.Color(0x518579),.5+.35*sin(a*11)+random()*.15);
            for (let j=0; j<=rows; j++) {
                const v=j/rows;
                const distance=radius-8*(1-v)*(1-v)+(crag-random()*1.56)*Math.min(1,v*3);
                const theta=a+.07*sin(2*v+ring)*v;
                const y=height*v*(1+.077*random());
                points.push(sin(theta)*distance,lake+y,-cos(theta)*distance);
                const tone=base.clone().multiplyScalar(.61+random()*.39+.14*sin(a*40));
                const fog=.04+.185*(2-ring)+.46*Math.exp(-y*.57)+.17*Math.exp(-Math.pow(y-3.1-sin(a*11),2)*.64);
                tone.lerp(mist,Math.min(.94,fog));
                colors.push(tone.r,tone.g,tone.b);
                if(j===rows) continue;
                const k=i*(rows+1)+j, next=(i+1)%sides*(rows+1)+j;
                indices.push(k,next,k+1,next,next+1,k+1);
            }
        }
        const geometry = new T.BufferGeometry();
        geometry.setAttribute('position',new T.Float32BufferAttribute(points,3));
        geometry.setAttribute('color',new T.Float32BufferAttribute(colors,3));
        geometry.setIndex(indices);
        mesh(mountains,geometry,terrain);
    }
    kit.batch(mountains);

    function peak(x,z,width,height,depth) {
        const sides=9, rows=4;
        const points = [], colors = [], indices = [];
        const phase = random()*tau;
        const flutes = Array.from({length:sides}, () => .84+random()*.33);
        for (let j=0; j<=rows; j++) {
            const v = j/rows;
            const r = Math.pow(1-v,.46);
            for(let i=0; i<sides; i++) {
                const a = i*tau/sides;
                const k = r*flutes[i]*(.89+random()*.22);
                points.push(width*(cos(a)*k+sin(phase)*v*.27),v*height*(1+.18*(random()-.5)*r),depth*(sin(a)*k+v*.18));
                const color = cliff.clone().lerp(moss,v>.7 ? .94 : random()*.38);
                color.multiplyScalar(.48+flutes[i]*.32+random()*.23);
                colors.push(color.r,color.g,color.b);
                if (j===rows) continue;
                const here = j*sides+i, next = j*sides+(i+1)%sides;
                indices.push(here,here+sides,next,next,here+sides,next+sides);
            }
        }
        const geometry = new T.BufferGeometry();
        geometry.setAttribute('position',new T.Float32BufferAttribute(points,3));
        geometry.setAttribute('color',new T.Float32BufferAttribute(colors,3));
        geometry.setIndex(indices);
        geometry.computeVertexNormals();
        mesh(landscape,geometry,rockFinish,x,lake,z);
    }
    const bark = finish(0x392821,.96);
    const needles = new T.MeshLambertMaterial({vertexColors:true,side:T.DoubleSide});
    function pine(x,y,z,size,facing) {
        const tree = group(grove,x,y,z);
        tree.rotation.y=facing;
        tree.scale.setScalar(size);
        const vertices = [], colors = [];
        // Swept, layered fans of needles along each branch.
        function crown(p,radius) {
            const dark = new T.Color(0x092e2a), light = new T.Color(0x85ac53);
            for (let i=0; i<14; i++) {
                const theta = i*2.4, spread = sqrt(i/14);
                const origin = p.clone().addScaledVector(new T.Vector3(cos(theta)*spread,
                    .36*(1-spread)+random()*.17,sin(theta)*spread*.75),radius);
                const green = dark.clone().lerp(light,random()*.39+.32*(1-spread));
                for (let k=0; k<10; k++) {
                    const angle = k*tau/10, l = radius*(.25+random()*.25);
                    const dx = l*cos(angle), dz = l*sin(angle), rise = random()*.22*radius;
                    vertices.push(origin.x,origin.y-.075*radius,origin.z,
                        origin.x+dx,origin.y+rise,origin.z+dz,
                        origin.x+.73*dx-.43*dz,origin.y+rise*.6,origin.z+.73*dz+.43*dx);
                    colors.push(dark.r,dark.g,dark.b,green.r,green.g,green.b,green.r*.8,green.g*.8,green.b*.8);
                }
            }
        }
        const spine = [[0,-.76,0],[-.29,1.3,.13],[.23,2.5,.17],[1.03,3.36,.04],[.94,4.22,-.28],
            [1.37,5,-.12],[2.13,5.76,.21],[2.15,6.41,.48],[2.83,7.05,.67]].map(p=>new T.Vector3(...p));
        const curve = new T.CatmullRomCurve3(spine);
        const trunk = new T.TubeGeometry(curve,24,1,9,false);
        const vertex = new T.Vector3();
        for(let i=0; i<=24; i++) {
            const axis = curve.getPointAt(i/24);
            for(let j=0; j<=9; j++) {
                vertex.fromBufferAttribute(trunk.attributes.position,i*10+j);
                vertex.lerp(axis,.58+.36*i/24);
                trunk.attributes.position.setXYZ(i*10+j,vertex.x,vertex.y,vertex.z);
            }
        }
        mesh(tree,trunk,bark);
        for (let i=1; i<spine.length-1; i++) {
            const knot = spine[i+1];
            const s = i%2===0 ? -1 : 1, length = (8-i)*.38+.7;
            const fork = knot.clone().add(new T.Vector3(s*length*.47,.19,random()-.5));
            beam(tree,bark,knot,fork,.18-i*.016,.116-i*.012,6);
            for (let j=0;j<2;j++) {
                const tip = fork.clone().add(new T.Vector3(s*length*(.38+random()*.36),.2+.68*j,(j-.5)*1.36));
                beam(tree,bark,fork,tip,.105-i*.009,.035,6);
                crown(tip,.98+random()*.64);
            }
        }
        crown(spine.at(-1),1.78);
        const geometry = new T.BufferGeometry();
        geometry.setAttribute('position',new T.Float32BufferAttribute(vertices,3));
        geometry.setAttribute('color',new T.Float32BufferAttribute(colors,3));
        geometry.computeVertexNormals();
        mesh(tree,geometry,needles);
        kit.batch(tree);
    }
    for (const [x,z,size,direction] of [[-10,-19,1.58,.27],[15,-20,1.77,PI],[-20,7,1.39,.6],
        [18,16,1.7,3.5],[-8,27,1.4,.14],[29,-5,1.16,-1.18]]) {
        peak(x,z,5.5,2.43,5);
        for (let i=0;i<15;i++) {
            const a=i*tau/15;
            peak(x+cos(a)*5,z+sin(a)*4,1+random()*2,random()*1.54+.23,1+random()*2);
        }
        pine(x,lake+1.84,z,size,direction);
    }

    const granite = finish(0x85877c,.92), roof = finish(0x344744,.82);
    function lantern(x,z) {
        peak(x,z,2.68,1.18,2.36);
        const lantern = group(landscape,x,lake+.89,z);
        lathe(lantern,granite,0,0,0,[[1.18,0],[1.18,.28],[.86,.47],[.86,.57],[.49,.76],[.39,.92],
            [.32,2.05],[.47,2.22],[.49,2.44],[.87,2.63],[1,2.68],[1,2.94],[.81,3.03]],8,false);
        lathe(lantern,paper,0,0,0,[[.72,3.02],[.72,4.12]],6,false);
        for (let k=0;k<6;k++) {
            const a=k*tau/6;
            box(lantern,granite,sin(a)*.74,3.58,cos(a)*.74,.2,1.2,.2).rotation.y=a;
            for (const offset of [-.14,.14])
                box(lantern,roof,sin(a+PI/6+offset)*.68,3.58,cos(a+PI/6+offset)*.68,.032,1.11,.032);
        }
        lathe(lantern,roof,0,0,0,[[.86,4.07],[.86,4.23],[1.55,4.48],[1.57,4.56],
            [1.08,4.6],[.72,4.79],[.32,5.2],[0,5.24]],6,false);
        lathe(lantern,granite,0,0,0,[[.28,5.14],[.28,5.3],[.17,5.36],[.27,5.55],[.19,5.73],[0,5.99]],8,false);
    }
    lantern(9.81,-15.2);
    lantern(-15.9,10.7);
    const lotus = finish(0x608151,.57);
    for (const side of [-1,1]) {
        for (let i=0;i<16;i++) {
            const x=side*(4.67+random()*4.2), z=-12.2-random()*3.36;
            const size=.24+.29*random();
            const pad = mesh(landscape,new T.CylinderGeometry(size,size*.73,.09,12,1,false,0,5.89),
                lotus,x,lake+.055,z);
            pad.rotation.set(random()*.13,random()*tau,random()*.09);
            if (i%6===0) {
                const flower = group(landscape,x,lake+.13,z);
                mesh(flower,new T.IcosahedronGeometry(.13),gold,0,.12,0);
                for(let k=0;k<10;k++) {
                    const petal=mesh(flower,new T.IcosahedronGeometry(.143),blush,0,.106,0);
                    petal.scale.set(.67,1.61,.58);
                    petal.rotation.order='YXZ';
                    petal.rotation.set(k%2 ? 1.14 : .66,k*tau/10,0);
                    petal.translateY(.148);
                }
            }
        }
    }
    kit.batch(landscape);

    const boat = group(scene,3.6,lake,-35);
    boat.rotation.y=-.32;
    for (let j=-6;j<=6;j++) {
        const u=j/6, rise=u*u*.82;
        const beamWidth = 2.04-1.45*u*u;
        box(boat,cedar,j*.63,.16+rise,0,.67,.62,beamWidth,true).rotation.z=.4*u;
        for (const s of [-1,1])
            box(boat,cypress,j*.63,.52+rise,s*beamWidth*.48,.67,.14,.15).rotation.z=.4*u;
    }
    const straw = timber('#b88044',false,.76);
    for (let j=0;j<=12;j++) {
        const a=j*PI/12;
        box(boat,straw,-.67,.72+sin(a)*1.12,cos(a)*1.12,3.65,.33,.11).rotation.x=-a;
    }
    for (const x of [-2.47,-1.5,-.54,.41,1.13])
        mesh(boat,new T.TorusGeometry(1.19,.059,5,16,PI),cypress,x,.72,0).rotation.y=PI/2;
    beam(boat,bark,new T.Vector3(1.41,2.32,-.17),new T.Vector3(4.51,-.3,.61),.044,.058,7);
    box(boat,cypress,2.7,1.46,0,.09,1.7,.09);
    box(boat,bronze,2.49,2.22,0,.74,.07,.07);
    lathe(boat,paper,2.25,1.47,0,[[.13,0],[.23,.17],[.23,.47],[.13,.69]],10,false);
    kit.batch(boat);

    // Reflections share the shoreline and boat meshes. The water scatters the reflected light.
    const reflection = group(scene,0,2*lake,0);
    reflection.scale.y=-1;
    const ridgeReflection=mountains.clone();
    const groveReflection = grove.clone();
    reflection.add(landscape.clone(),ridgeReflection,groveReflection);
    const boatReflection = boat.clone();
    reflection.add(boatReflection);

    const deck = group(scene);
    const eaves=Array.from({length:4},(_,i)=>{
        const edge=group(scene);
        edge.rotation.y=i*PI/2;
        return edge;
    });
    for (let i=-10; i<=10; i++) {
        box(deck,i%4 ? cedar : cypress,0,floor-.16,i,24,.32,.985,true);
        for(const s of [-1,1]) box(deck,bronze,10.97*s,floor, i,.084,.012,.075);
    }
    for (let i=0; i<4; i++) {
        const edge=group(deck);
        edge.rotation.y=i*PI/2;
        const length=i%2 ? 10 : 11.5, offset=i%2 ? 11.5 : 10;
        for(const s of [-1,1]) {
            const post=group(eaves[i],s*length,floor,-offset);
            if (i%2===0) {
                lathe(post,cypress,0,0,0,[[.7,0],[.7,.44],[.56,.6],[.52,.8],[.5,12.8]],20,true);
                for (const h of [.85,1.03,3.7,10.1,11.47]) band(post,bronze,0,h,0,.531,.052);
                for (let j=0;j<4;j++) box(post,cedar,0,11.72+j*.48,0,1.3+.78*j,.4,1.51+.3*j);
            }
            const rail = group(edge,s*(length-2.55),floor,-offset);
            for (const h of [.35,1.71]) box(rail,cedar,0,h,0,5.12,.21,.31,true);
            box(rail,bronze,0,1.82,0,5.1,.035,.33);
            for (let j=-3;j<=3;j++) {
                box(rail,cypress,j*.77,.98,0,.11,1.32,.12);
                if (j===3) continue;
                for (const sign of [-1,1]) for (const k of [-1,1])
                    box(rail,cedar,j*.77+.385+sign*.18,1.02+k*.22,0,.082,.61,.09).rotation.z=sign*k*.65;
            }
            box(rail,cedar,-s*2.5,1,0,.32,2,.32);
            box(rail,bronze,-s*2.5,2,0,.4,.1,.4);
        }
    }
    kit.batch(deck);
    // Keep the eaves on the far side of the camera when orbiting above the pavilion.
    for (let i=0; i<4; i++) {
        const edge = eaves[i];
        const length=i%2 ? 10 : 11.5, offset=i%2 ? 11.5 : 10;
        box(edge,cedar,0,9.76,-offset,length*2+.6,1.28,1.36);
        box(edge,roof,0,10.56,-offset,length*2+3.8,.52,3.2);
        box(edge,jade,0,9.72,.687-offset,length*2,.66,.03);
        for (const y of [9.32,10.08]) box(edge,bronze,0,y,.7-offset,length*2,.064,.055);
        for (let j=-12; j<=12; j++) {
            const x=j*length/13;
            for (const d of [-1,1]) for(const t of [-1,1])
                box(edge,bronze,x+.18*d,9.72+.146*t,.74-offset,.063,.48,.058).rotation.z=d*t*.88;
        }
        for(const s of [-1,1]) {
            const blind = group(edge,s*(length-3.52),0,-offset);
            const bottom = s>0 ? 5.48 : 4.47;
            for(let j=0; j<44 && bottom+j*.114<9.45; j++)
                box(blind,j%6===0 ? cedar : straw,0,bottom+j*.114,0,5.69,.098,.104);
            for(const x of [-2.56,-1.99,1.99,2.56])
                box(blind,bark,x,(bottom+9.45)*.5,0,.048,9.45-bottom,.16);
            beam(blind,straw,new T.Vector3(-3,bottom,0),new T.Vector3(3,bottom,0),.23,.23,18);
            for (const x of [-2.56,-2.02,2.02,2.56]) band(blind,bark,x,bottom,0,.235,.037,16).rotation.z=PI/2;
            const hanger=group(edge,s*(length-1.55),3.88,-offset+.86);
            box(hanger,bronze,0,4,0,.048,6,.048);
            lathe(hanger,paper,0,0,0,[[.33,0],[.63,.22],[.78,.72],[.78,1.32],[.6,1.77],[.32,2]],16,false);
            for(const h of [.02,1.98]) box(hanger,bronze,0,h,0,.82,.13,.82);
            for(let j=0;j<9;j++) band(hanger,cedar,0,.21+.198*j,0,.795-.17*Math.pow((j-4)/4,2),.018,14);
            lathe(hanger,cedar,0,0,0,[[.13,-1.05],[.046,-.32],[.098,-.26],[.045,-.13],[.038,0]],10,false);
        }
        kit.batch(edge);
    }

    // Board coordinates are in the same order as GoUI, from A9 to J1.
    const xAt = i => i%9-4, zAt = i => Math.floor(i/9)-4;
    const placement = new T.Object3D();
    function instances(geometry,material,count,shadow=false) {
        const parts = new T.InstancedMesh(geometry,material,count);
        parts.receiveShadow=parts.castShadow=shadow;
        parts.frustumCulled=false;
        parts.instanceMatrix.setUsage(T.DynamicDrawUsage);
        parts.count=0;
        scene.add(parts);
        return parts;
    }
    function stamp(parts,x,y,z,scale=1,tilt=0,spin=0) {
        placement.position.set(x,y,z);
        placement.scale.setScalar(scale);
        placement.rotation.set(tilt,spin,0);
        placement.updateMatrix();
        parts.setMatrixAt(parts.count++,placement.matrix);
    }
    const stones = {X:instances(stone,black,90,true),O:instances(stone,white,90,true)};
    const markers = {x:instances(cube,black,81),o:instances(cube,white,81)};
    const contactMap = kit.texture(64,64,(c) => {
        const gradient=c.createRadialGradient(32,32,4,32,32,32);
        gradient.addColorStop(0,'#fff');
        gradient.addColorStop(.63,'#ffffff9c');
        gradient.addColorStop(1,'#ffffff00');
        c.fillStyle=gradient; c.fillRect(0,0,64,64);
    });
    const shade = instances(new T.PlaneGeometry(1.16,1.16).rotateX(-PI/2),
        new T.MeshBasicMaterial({map:contactMap,color:0x2e1006,transparent:true,opacity:.62,depthWrite:false}),81);
    const batches = [stones.X,stones.O,markers.x,markers.o,shade];
    const marker = band(scene,new T.MeshBasicMaterial(),0,0,0,.155,.024);
    const hint = mesh(scene,stone,new T.MeshStandardMaterial({transparent:true,opacity:.6,depthWrite:false}));
    hint.visible=false;
    const dust = instances(new T.IcosahedronGeometry(1),new T.MeshBasicMaterial({color:0xffebbd}),28);
    const smoke = instances(new T.IcosahedronGeometry(1),
        new T.MeshBasicMaterial({color:0xdaf4ec,opacity:.061,depthWrite:false,transparent:true}),35);
    const dustSeeds = Array.from({length:28},()=>[random()*tau,.49+random()*.68,.13+random()*.53]);
    let buttons = [], board = '', move = -1, last = -1, captures = [0,0], age = 0;
    const lifted = [];
    let dropping = false;
    const previewPosition = [
        '.........','..O..XO..','.OO.XXOX.','..OX.OOX.','..X.XOX..',
        '.OXOX.XX.','..XOO.O..','....X....','.........'
    ].join('');

    function drawPieces() {
        for(const parts of batches) parts.count=0;
        marker.visible=false;
        const drop = Math.min(age/.235,1);
        for(let i=0; i<board.length; i++) {
            const value = board[i];
            if (value==='.') continue;
            const x = xAt(i), z = zAt(i);
            if (markers[value]) {
                stamp(markers[value],x,.013,z,.245);
                continue;
            }
            const y = i===last && dropping ? 1.58*(1-drop*drop) : 0;
            stamp(stones[value],x,y,z,1,0,i*2.4);
            if (y<.22) stamp(shade,x,.004,z);
            if (i===last) {
                marker.visible=true;
                marker.material.color.set(value==='X' ? 0xffd99b : 0x842f1b);
                marker.position.set(x,y+.376,z);
            }
        }

        // Captured stones descend into the opposite player's overturned lid.
        for (let player=0; player<2; player++) {
            const side = player===0 ? 1 : -1;
            const value = player===0 ? 'O' : 'X';
            const flying = lifted[0]?.value===value ? lifted.length : 0;
            for (let j=0; j<Math.min(captures[player]-flying,7)+flying; j++) {
                const fixed = j-flying, slot = fixed<0 ? captures[player]+fixed : fixed;
                const angle = slot*tau/6;
                const r = slot===0 ? 0 : .8;
                const targetX = side*potX+r*cos(angle), targetZ = -side*lidZ+r*sin(angle);
                const targetY = woodTop+.29+r*.16;
                if (fixed>=0) {
                    stamp(stones[value],targetX,targetY,targetZ,.845,.12,angle);
                    continue;
                }
                const i=lifted[j].index;
                const delay=.018*Math.min(j,9);
                const p=T.MathUtils.smoothstep(age,.24+delay,.93+delay);
                const scale = slot<7 ? 1-.155*p : 1-p*p;
                stamp(stones[value],xAt(i)*(1-p)+targetX*p,targetY*p+10*p*(1-p),zAt(i)*(1-p)+targetZ*p,
                    scale,sin(p*PI)*1.15+.12*p,angle*p);
                if (p<.02) stamp(shade,xAt(i),.004,zAt(i));
            }
        }
        for(const parts of batches) {
            parts.instanceMatrix.needsUpdate=true;
            parts.boundingSphere=null;
        }
        dust.count=0;
        const p = (age-.235)/.56;
        if (dropping && p>0 && p<1) {
            for (const [a,r,h] of dustSeeds) {
                const d = .33+r*sqrt(p);
                stamp(dust,xAt(last)+cos(a)*d,.025+4*h*p*(1-p),zAt(last)+sin(a)*d,.029*(1-p));
            }
            dust.instanceMatrix.needsUpdate=true;
        }
        kit.invalidateShadow();
    }

    function update() {
        hint.visible=false;
        const grid = root.querySelector('.go-grid');
        const setup = root.dataset.preview==='true';
        buttons = setup ? [] : Array.from(grid.querySelectorAll('.go-point'));
        const next = setup ? previewPosition : buttons.map(point=>point.dataset.value).join('');
        const turn = setup ? -1 : Number(grid.dataset.move);
        if (turn===move && board===next) return;
        last = buttons.findIndex(point=>point.classList.contains('go-last'));
        captures = setup ? [0,0] : [Number(grid.dataset.black),Number(grid.dataset.white)];
        lifted.length=0;
        dropping = !kit.reduced && move>=0 && turn===move+1 && last>=0 && board[last]==='.';
        if (dropping) {
            for (let i=0; i<next.length; i++) {
                if (next[i]==='.' && stones[board[i]]) lifted.push({value:board[i],index:i});
            }
        }
        move=turn;
        board=next;
        age=0;
        drawPieces();
    }

    const surface = new T.Plane(up,0), hit = new T.Vector3();
    function locate(raycaster) {
        if (!raycaster || !buttons.length || !raycaster.ray.intersectPlane(surface,hit)) return -1;
        const file = Math.round(hit.x)+4, row = Math.round(hit.z)+4;
        if (file<0 || file>8 || row<0 || row>8) return -1;
        const i = 9*row+file;
        if (buttons[i].disabled) return -1;
        // At grazing angles the visible surface of a stone can cover the next row.
        if (raycaster.ray.direction.y > -.74 && (raycaster.intersectObject(stones.X,false).length ||
            raycaster.intersectObject(stones.O,false).length)) return -1;
        return i;
    }
    function hover(raycaster) {
        const i=locate(raycaster);
        hint.visible=i>=0;
        if (hint.visible) {
            hint.material.color.copy(move%2 ? white.color : black.color);
            hint.position.set(xAt(i),.028,zAt(i));
        }
    }
    function pick(raycaster) {
        const i=locate(raycaster);
        if (i>=0) buttons[i].click();
    }

    const frustum = new T.Frustum(), projection = new T.Matrix4();
    const visibleParts = [...eaves,...grove.children,...groveReflection.children];
    for(const part of visibleParts) part.userData.bounds=new T.Box3().setFromObject(part);
    let drift = 0;
    function view(aspect,preview,top) {
        if (preview) {
            if (aspect<.94) return {eye:[-3.3+drift,7.4,17],target:[0,-2.35,0],fov:59};
            const shift=Math.min(4.6,aspect*2.39);
            return {eye:[-shift-3.25+drift,6.25,13.75],target:[-shift,1.75,-.6],fov:52};
        }
        const landscape = aspect>=1;
        const elevation = top ? PI/2 : landscape ? .89 : 1.06;
        const fov = T.MathUtils.clamp(35/aspect,36,78);
        const slope = Math.tan(fov*PI/360);
        const margin = Math.max(landscape ? .61 : .46,1-130/root.clientHeight);
        const distance = Math.max(5*cos(elevation)+5.28/(slope*aspect),5.15*sin(elevation)/(slope*margin));
        const offset = 25*cos(elevation)/distance;
        return {eye:[0,distance*sin(elevation),offset+distance*cos(elevation)],target:[0,0,offset],fov};
    }
    function frame(t,dt) {
        const eye=kit.camera.position;
        frustum.setFromProjectionMatrix(projection.multiplyMatrices(kit.camera.projectionMatrix,kit.camera.matrixWorldInverse));
        for(const part of visibleParts) part.visible=frustum.intersectsBox(part.userData.bounds);
        for(const edge of eaves) {
            if (eye.x*sin(edge.rotation.y)+eye.z*cos(edge.rotation.y)<-.5) edge.visible=false;
        }
        const elevation = Math.atan2(eye.y,Math.hypot(eye.x,eye.z));
        const lowest = elevation - kit.camera.fov*PI/360;
        mountains.visible = lowest < Math.atan2(eye.y-lake,28);
        ridgeReflection.visible = lowest < Math.atan2(eye.y-lake+12,28);
        if (kit.reduced) return;
        drift=.44*sin(t*.13);
        clock.value=t;
        boat.position.x=3.6+1.24*sin(t*.127);
        boat.position.y=lake+.043*sin(t*1.6);
        boat.rotation.x=.034*sin(t*1.25);
        boatReflection.position.copy(boat.position);
        boatReflection.quaternion.copy(boat.quaternion);
        smoke.count=0;
        for(let i=0;i<35;i++) {
            const p=(i/35+t*.23)%1;
            stamp(smoke,-7.15+.42*p*sin(9*p-t)-p*.46,.29+2.42*p,4.1+.32*p*sin(p*12+t*.87),
                (.048+p*.19)*(1-p*p));
        }
        smoke.instanceMatrix.needsUpdate=true;
        if (dropping) {
            age+=dt;
            if(age>(lifted.length ? 1.1 : .8)) {
                lifted.length=0;
                dropping=false;
            }
            drawPieces();
        }
    }
    return {update,frame,view,pick,hover};
}

