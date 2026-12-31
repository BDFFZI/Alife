function createWorld(THREE, scene, root, kit) {
    const T = THREE, pi = Math.PI, tau = pi * 2;
    const vector = (x,y,z) => new T.Vector3(x,y,z);
    const canvas = root.querySelector('.tg-canvas');
    const group = (parent,x=0,y=0,z=0,angle=0) => {
        const part = new T.Group();
        part.position.set(x,y,z);
        part.rotation.y = angle;
        parent.add(part);
        return part;
    };
    const hall = group(scene);
    const finish = (color,roughness=.64,metalness=0,map=null) =>
        new T.MeshStandardMaterial({color,roughness,metalness,map});
    function mesh(parent,shape,material,x,y,z) {
        const part = new T.Mesh(shape,material);
        part.position.set(x,y,z);
        part.castShadow = part.receiveShadow = true;
        parent.add(part);
        return part;
    }
    const block = new T.BoxGeometry();
    function box(parent,m,x,y,z,w,h,d) {
        const part = mesh(parent,block,m,x,y,z);
        part.scale.set(w,h,d);
        return part;
    }
    function drum(parent,m,x,y,z,r,h,n=24,bottom=r) {
        return mesh(parent,new T.CylinderGeometry(r,bottom,h,n),m,x,y,z);
    }
    function turn(parent,m,x,y,z,profile,n=32) {
        return mesh(parent,new T.LatheGeometry(profile.map(([r,h]) => new T.Vector2(r,h)),n),m,x,y,z);
    }
    function band(parent,m,x,y,z,r,width,n=36) {
        const part = mesh(parent,new T.TorusGeometry(r,width,6,n),m,x,y,z);
        part.rotation.x = pi/2;
        return part;
    }
    const sphere = new T.SphereGeometry(1,10,6);
    const leafShape = new T.OctahedronGeometry(1);
    function oval(parent,m,x,y,z,w,h,d) {
        const part = mesh(parent,m===leaf ? leafShape : sphere,m,x,y,z);
        part.scale.set(w,h,d);
        return part;
    }
    function curve(parent,m,r,points) {
        return mesh(parent,new T.TubeGeometry(new T.CatmullRomCurve3(points.map(p=>vector(...p))),20,r,8),m,0,0,0);
    }
    function grain(ctx,w,h,count) {
        for (let i=0;i<count;i++) {
            ctx.fillStyle = Math.random()<.5 ? '#180b0540' : '#fff2d82c';
            ctx.fillRect(Math.random()*w,Math.random()*h,1+Math.random()*2,1);
        }
    }
    function ring(ctx,x,y,r) {
        ctx.beginPath();
        ctx.arc(x,y,r,0,tau);
        ctx.stroke();
    }
    const wood = kit.texture(512,512,(c,w,h)=>{
        c.fillStyle = '#dca575';
        c.fillRect(0,0,w,h);
        for (let i=0;i<580;i++) {
            c.strokeStyle = i%4 ? '#5525082b' : '#fff2c854';
            c.lineWidth = .3+Math.random()*2;
            c.beginPath();
            const y = Math.random()*h;
            for (let x=0;x<=w;x+=4)
                c.lineTo(x,y+5*Math.sin(y*.04+x*.022)+13*Math.sin(x*.012+y*.023)+Math.random());
            c.stroke();
        }
        grain(c,w,h,18000);
    });
    const walnut = finish(0x69382c,.42,0,wood), redwood = finish(0xb36244,.34,0,wood);
    const cane = finish(0xf6c883,.51,0,wood), ink = finish(0x231914), brass = finish(0xe5a43f,.32,.62);
    const cinnabar = finish(0x9c2618), jade = finish(0x21504a), cream = finish(0xffebba);
    const porcelain = finish(0xc4e2d6,.22), cobalt = finish(0x244473,.24), clay = finish(0x8c361e,.47);
    const tea = finish(0x8f4212,.12), leaf = finish(0x385328), citrus = finish(0xff780f);
    const weave = kit.texture(256,256,(c,w,h)=>{
        for(let i=0;i<16;i++) for(let j=0;j<16;j++) {
            const x=i*16,y=j*16,vertical=(i+j)%2;
            const ramp=c.createLinearGradient(x,y,x+(vertical?0:16),y+(vertical?16:0));
            ramp.addColorStop(0,'#624120');
            ramp.addColorStop(.42,'#e4b774');
            ramp.addColorStop(.7,'#c08b46');
            ramp.addColorStop(1,'#75461b');
            c.fillStyle=ramp;
            c.fillRect(x,y,16,16);
            c.fillStyle='#341e0d6b';
            c.fillRect(x,y,vertical?1:16,vertical?16:1);
        }
        grain(c,w,h,6800);
    });
    const wicker = finish(0xffffff,.83,0,weave);
    const sun = new T.DirectionalLight(0xffd297,4.35);
    sun.position.set(-28,15,-12);
    sun.castShadow=true;
    Object.assign(sun.shadow.camera,{left:-10,right:10,bottom:-8,top:9,near:1,far:55});
    sun.shadow.camera.updateProjectionMatrix();
    sun.shadow.mapSize.set(1536,1536);
    sun.shadow.normalBias=.012;
    sun.shadow.bias=-.00016;
    const sky = new T.DirectionalLight(0xc4deff,1.08);
    sky.position.set(4,9,6);
    scene.background = new T.Color(0xffd596);
    scene.fog = new T.FogExp2(0xd9965a,.019);
    scene.add(sun,sky,new T.HemisphereLight(0xffefdf,0xbc7953,1.04));

    // Encaustic tile, fitted wooden flanks, and a separate embroidered baize insert.
    const tile = kit.texture(512,512,(c,w,h)=>{
        c.fillStyle='#635543';
        c.fillRect(0,0,w,h);
        c.fillStyle='#b19975';
        c.fillRect(3,3,506,506);
        c.translate(256,256);
        for(let i=0;i<4;i++) {
            c.fillStyle='#35504b';
            c.beginPath();
            c.moveTo(0,-210);
            c.bezierCurveTo(136,-150,78,-61,0,-20);
            c.bezierCurveTo(-78,-61,-136,-150,0,-210);
            c.fill();
            c.fillStyle='#a76640';
            c.fillRect(132,132,94,94);
            c.strokeStyle='#ecd1a4';
            c.lineWidth=9;
            ring(c,180,180,35);
            ring(c,0,-115,32);
            c.rotate(pi/2);
        }
        c.resetTransform();
        grain(c,w,h,50000);
    });
    tile.wrapS=tile.wrapT=T.RepeatWrapping;
    tile.repeat.set(27,27);
    box(hall,finish(0x817467,.52,0,tile),0,-3.71,0,32,.2,32);
    const felt = kit.texture(1536,1536,(c,w,h)=>{
        const shade=c.createRadialGradient(768,700,25,768,768,770);
        shade.addColorStop(0,'#297564');
        shade.addColorStop(.84,'#175449');
        shade.addColorStop(1,'#092d29');
        c.fillStyle=shade;
        c.fillRect(0,0,w,h);
        grain(c,w,h,175000);
        c.translate(768,768);
        c.strokeStyle='#dab366ac';
        c.lineWidth=3;
        for(const radius of [180,189,682,693,748,756]) ring(c,0,0,radius);
        for(let i=0;i<96;i++) {
            c.beginPath();
            c.moveTo(-23,-740);
            c.lineTo(19,-740);
            c.lineTo(19,-704);
            c.lineTo(-14,-704);
            c.lineTo(-14,-729);
            c.lineTo(6,-729);
            c.lineTo(6,-716);
            c.lineTo(-2,-716);
            c.stroke();
            c.rotate(tau/96);
        }
        c.globalAlpha=.43;
        for(let i=0;i<16;i++) {
            c.beginPath();
            c.moveTo(-8,-195);
            c.quadraticCurveTo(-45,-220,0,-260);
            c.quadraticCurveTo(45,-220,8,-195);
            c.stroke();
            c.rotate(tau/16);
        }
        c.fillStyle='#e2c17f';
        c.font='bold 250px KaiTi,serif';
        c.textAlign='center';
        c.textBaseline='middle';
        c.fillText('斗',0,7);
        c.globalAlpha=1;
        c.scale(150,150);
        for(const [x,z,r] of [[-4.27,.22,.94],[4.32,-.08,.81],[-3.74,1.42,.39],[4.18,1.58,.39],[1.24,-4.32,.39]]) {
            const contact=c.createRadialGradient(x,z,r*.67,x,z,r*1.34);
            contact.addColorStop(0,'#0e0b04cd');
            contact.addColorStop(1,'#0e0b0400');
            c.fillStyle=contact;
            c.fillRect(x-r*1.34,z-r*1.34,r*2.68,r*2.68);
        }
    });
    drum(hall,walnut,0,-.32,0,5.69,.56,96);
    drum(hall,redwood,0,-.145,0,5.82,.24,96);
    // CylinderGeometry's top cap has +U along +Z. Rotate the weave to read from the player's seat.
    drum(hall,finish(0xffffff,.92,0,felt),0,-.028,0,5.12,.056,96).rotation.y=pi/2;
    for(const radius of [5.14,5.21,5.63,5.77]) band(hall,brass,0,-.02,0,radius,.022,96);
    band(hall,walnut,0,-.15,0,5.76,.105,96);
    band(hall,brass,0,-.42,0,5.69,.027,96);
    for(let i=0;i<32;i++) {
        const edge=group(hall,0,0,0,i*tau/32);
        box(edge,walnut,0,-.023,5.42,.018,.01,.41);
        oval(edge,brass,0,.004,5.42,.046,.018,.046);
        box(edge,redwood,0,-.72,5.39,.98,.29,.15);
        box(edge,brass,0,-.72,5.48,.17,.17,.024).rotation.z=pi/4;
        if(i%8!==4) continue;
        turn(edge,walnut,0,-3.61,4.72,[[.34,0],[.36,.15],[.24,.25],[.2,1.65],[.36,1.9],[.31,2.1],[.26,2.17],[.38,2.35],[.38,3]]);
        for(const y of [-1.49,-3.46]) band(edge,brass,0,y,4.72,.34,.03);
    }
    function chair(angle) {
        const seat=group(group(hall,0,0,0,angle),0,-1.84,6.58);
        box(seat,wicker,0,0,0,3.04,.19,2.62);
        for(const side of [-1,1]) {
            for(const back of [-1,1]) {
                const h=back>0 ? 5.08 : 1.96;
                drum(seat,cane,side*1.51,h/2-1.77,back*1.31,.113,h,10);
                for(const y of [-1.38,-.3,.13]) drum(seat,walnut,side*1.51,y,back*1.31,.122,.068,10);
            }
            for(const y of [0,-1.1]) {
                drum(seat,cane,0,y,side*1.31,.105,3.02,10).rotation.z=pi/2;
                drum(seat,cane,side*1.51,y,0,.105,2.62,10).rotation.x=pi/2;
            }
            curve(seat,cane,.106,[[side*1.5,0,-.98],[side*1.5,1.18,-.88],[side*1.5,1.35,.15],[side*1.5,1.35,1.3]]);
        }
        box(seat,wicker,0,2.16,1.34,2.88,1.48,.105);
        for(let i=-5;i<=5;i++) drum(seat,cane,i*.25,1.08,1.32,.047,.72,8);
        for(const y of [.78,1.41,2.91,3.23])
            drum(seat,cane,0,y,1.32,.109,3.2,12).rotation.z=pi/2;
    }
    for(const angle of [0,2.18,-2.18]) chair(angle);

    // Tea service and bamboo steamer on the outer sides of the playing area.
    const tray = group(hall,-4.27,.02,.22,-.42);
    drum(tray,walnut,0,.04,0,.94,.08,48);
    for(let i=-7;i<=7;i++) box(tray,cane,i*.112,.095,0,.095,.04,2*Math.sqrt(.82-(i*.112)**2));
    band(tray,redwood,0,.13,0,.93,.05);
    const pot=group(tray,.01,.118,-.19,.19);
    turn(pot,clay,0,0,0,[[.33,0],[.34,.06],[.49,.13],[.56,.24],[.57,.39],[.51,.53],[.34,.62],[.32,.68],[.27,.68]],44);
    turn(pot,clay,0,.68,0,[[.345,0],[.332,.05],[.23,.1],[.063,.116],[0,.116]]);
    band(pot,brass,0,.678,0,.32,.012);
    oval(pot,clay,0,.858,0,.098,.086,.098);
    curve(pot,clay,.066,[[-.39,.52,0],[-.71,.62,0],[-.829,.48,0],[-.73,.23,0],[-.46,.17,0]]);
    curve(pot,clay,.088,[[.43,.25,0],[.67,.34,0],[.78,.6,0],[.96,.715,0]]);
    drum(pot,clay,.966,.731,0,.096,.065,24).rotation.z=-.84;
    drum(pot,ink,.991,.755,0,.068,.006).rotation.z=-.84;
    for(let i=0;i<4;i++) {
        const a=i*.24-.29;
        curve(pot,brass,.008,[[.53*Math.sin(a),.27,.56*Math.cos(a)],[.54*Math.sin(a+.08),.418,.562*Math.cos(a+.08)],[.43*Math.sin(a+.37),.56,.46*Math.cos(a+.37)]]);
    }
    function cup(x,z,y) {
        const base=group(hall,x,y,z);
        turn(base,porcelain,0,0,0,[[0,0],[.18,0],[.35,.04],[.39,.092],[.37,.098],[.24,.048],[0,.038]]);
        turn(base,porcelain,0,.04,0,[[.116,0],[.139,.06],[.225,.15],[.261,.3],[.234,.3],[.201,.18],[.089,.08],[0,.08]]);
        band(base,cobalt,0,.32,0,.255,.012);
        band(base,cobalt,0,.081,0,.35,.011);
        drum(base,tea,0,.292,0,.226,.012,32);
        for(let i=0;i<12;i++) {
            const a=i*tau/12;
            oval(base,cobalt,.229*Math.sin(a),.211,.229*Math.cos(a),.024,.039,.022);
        }
    }
    cup(-3.74,1.42,.005);
    cup(4.18,1.58,.005);
    cup(1.24,-4.32,.005);
    const basket=group(hall,4.32,.01,-.08);
    drum(basket,wicker,0,.045,0,.79,.08,40);
    turn(basket,cane,0,0,0,[[.807,0],[.807,.4],[.753,.4],[.753,.07]],48);
    for(let i=0;i<6;i++) band(basket,i===3?redwood:cane,0,.069*i+.035,0,.806,.015,48);
    for(let i=0;i<3;i++) {
        const bun=group(basket,.404*Math.sin(i*tau/3),.13,.404*Math.cos(i*tau/3));
        oval(bun,cream,0,.202,0,.345,.245,.345);
        for(let k=0;k<9;k++) {
            const fold=group(bun,0,0,0,k*tau/9);
            oval(fold,cream,0,.351,.14,.08,.103,.17).rotation.x=.61;
        }
    }
    for(let i=0;i<9;i++) {
        const x=2.69+.4*Math.sin(i*3.53),z=-3.71+.23*Math.cos(i*2.24);
        oval(hall,i%2 ? cane : ink,x,.04,z,.045,.038,.113).rotation.y=i*.6;
    }
    // Relief frames, folding shop fronts and projecting signs beyond the windows.
    function plaque(parent,x,y,z,w,h,title,bg,fg) {
        const upright=w<h;
        const map=kit.texture(upright?192:768,upright?768:192,(c,width,height)=>{
            c.fillStyle=bg;
            c.fillRect(0,0,width,height);
            grain(c,width,height,12000);
            c.strokeStyle=c.fillStyle=fg;
            c.lineWidth=4;
            c.strokeRect(8,8,width-16,height-16);
            c.lineWidth=1.6;
            c.strokeRect(15,15,width-30,height-30);
            c.font='bold 137px KaiTi,STKaiti,serif';
            c.textAlign='center';
            c.textBaseline='middle';
            [...title].forEach((ch,i)=>{
                const t=(i+.5)/title.length;
                c.fillText(ch,width*(upright?.5:t),height*(upright?t:.5)+5);
            });
        });
        box(parent,walnut,x,y,z,w+.17,h+.17,.23);
        box(parent,finish(0xffffff,.55,0,map),x,y,z+.126,w,h,.036);
    }
    const brick = finish(0xab8970), plaster = finish(0xe7d1a6);
    const glow = finish(0xffbc60);
    glow.emissive.setHex(0xea4a0d);
    glow.emissiveIntensity=1.4;
    function lantern(parent,x,y,z) {
        const lamp=group(parent,x,y,z);
        drum(lamp,ink,0,1.76,0,.028,2.12,8);
        turn(lamp,glow,0,0,0,[[.38,-.66],[.645,-.48],[.738,-.21],[.754,0],[.738,.21],[.645,.48],[.38,.66]],24);
        for(let i=-5;i<=5;i++) drum(lamp,cinnabar,0,i*.111,0,.766-.007*i*i,.024,16);
        for(const s of [-1,1]) {
            drum(lamp,cinnabar,0,.69*s,0,.4,.16);
            band(lamp,brass,0,.704*s,0,.402,.024);
        }
        drum(lamp,brass,0,-.91,0,.091,.29,8);
        drum(lamp,cinnabar,0,-1.29,0,.105,.53,10,.169);
    }
    for(let i=0;i<4;i++) {
        const front=group(group(hall,0,0,0,i*pi/2),0,0,-14.8);
        box(front,brick,0,-2.21,0,30,2.82,.55);
        for(let k=-14;k<=14;k++) {
            box(front,k%2?redwood:walnut,k,-2.21,.287,.986,2.65,.134);
            box(front,walnut,k,-2.19,.368,.72,1.98,.035);
        }
        for(const y of [-1.08,-3.32]) box(front,redwood,0,y,.407,30,.173,.14);
        for(const y of [-.79,9.67,10.33]) box(front,walnut,0,y,0,30,.34,.82);
        for(let j=-2;j<=2;j++) {
            const bay=group(front,j*6,0,0);
            drum(bay,redwood,-3,4.6,0,.28,16.4,12);
            for(const y of [-.55,8.8,9.31]) drum(bay,brass,-3,y,0,.32,.11,12);
            if(i<2) {
                for(const s of [-1,1]) {
                    for(const x of [1.99,2.54]) box(bay,walnut,s*x,4.43,0,.105,10.35,.16);
                    for(let k=0;k<8;k++) box(bay,walnut,s*2.27,k*1.24+.26,0,.59,.105,.16);
                    box(bay,redwood,s*1.24,8.93,0,.095,1.35,.21);
                }
                for(const y of [1.25,8.32]) box(bay,redwood,0,y,0,5.55,.119,.17);
                for(let k=-2;k<=2;k++) box(bay,walnut,k*.77,.23,0,.11,1.94,.14);
                for(const y of [8.44,8.73,9.02,9.31]) box(bay,cane,0,y,.18,5.42,.24,.087);
                drum(bay,cane,0,8.32,.18,.125,5.45,10).rotation.z=pi/2;
                const shop=group(bay,0,-3.6,-10-Math.abs(j)%2);
                box(shop,j%2?plaster:brick,0,6,0,6.24,12,4);
                for(const h of [2.33,8.49]) {
                    box(shop,walnut,0,h,2,5.32,4.41,.21);
                    for(let k=-4;k<=4;k++) box(shop,j%2?jade:redwood,k*.57,h,2.15,.51,4.25,.16);
                    for(const y of [-1.73,1.51]) box(shop,ink,0,h+y,2.3,5.3,.126,.13);
                }
                for(const y of [5.88,11.05]) {
                    box(shop,ink,0,y,2.76,6,.18,2.16).rotation.x=.31;
                    for(let k=-9;k<=9;k++)
                        drum(shop,jade,k*.329,y+.087,2.8,.142,2.31,7).rotation.x=1.88;
                }
                box(shop,walnut,0,7.09,2.61,6,.23,1.3);
                if(j===0) plaque(shop,0,4.83,2.4,4.9,1.26,i?'大同冰室':'永安餅家','#803024','#ffe398');
                if(j===1 || j===-1) {
                    box(shop,ink,1.61,8.89,3.44,.12,.14,3.19);
                    plaque(shop,1.61,6.52,4.88,1.19,4.73,j<0?'陳記涼茶':'南洋百貨','#e0b570','#882519');
                }
            } else {
                box(bay,plaster,0,5.74,0,5.98,12.91,.25);
                box(bay,walnut,0,1,.36,5.2,7.6,.6);
                for(let k=0;k<4;k++) {
                    const y=k*1.56-1.98;
                    box(bay,redwood,0,y,.8,5.45,.172,1.61);
                    for(let t=-2;t<=2;t++) {
                        const x=t*.94;
                        drum(bay,(t+k)%2?jade:cinnabar,x,y+.69,.98,.389,1.18,10);
                        drum(bay,brass,x,y+1.26,.98,.416,.128,10);
                        box(bay,cream,x,y+.71,1.363,.33,.57,.018);
                    }
                }
            }
            if(Math.abs(j)===1) lantern(bay,-1.8*Math.sign(j),4.57,1.05);
        }
        plaque(front,0,6.26,1.25,6.11,1.61,i%2?'一盅兩件':'榕記茶樓','#2b2620','#ffcd67');
        for(const x of [-2.61,2.61]) box(front,brass,x,8.38,1.23,.053,2.84,.053);
    }

    for(const [x,z] of [[-9.55,-5],[9.55,-6],[-9,7],[9,7]]) {
        const tree=group(hall,x,-3.6,z);
        turn(tree,jade,0,0,0,[[.54,0],[.83,1.33],[.94,1.41],[.94,1.59],[.84,1.59],[.81,1.49],[0,1.49]],18);
        band(tree,brass,0,1.37,0,.86,.044);
        drum(tree,walnut,0,2.68,0,.082,2.46,9,.17);
        for(let i=0;i<13;i++) {
            const branch=group(tree,0,2.21+i*.133,0,i*2.4);
            drum(branch,walnut,.48,.56,0,.042,1.58,6,.075).rotation.z=-.74;
            for(let j=0;j<9;j++) {
                const a=j*2.4;
                const part=oval(branch,leaf,1+.44*Math.sin(a),1+j*.071,.36*Math.cos(a),.36,.051,.155);
                part.rotation.set(.91*Math.cos(a),-a,.59*Math.sin(i+j));
            }
            oval(branch,citrus,1.19,1.13,.32,.16,.17,.16);
        }
    }
    kit.batch(hall);
    const vapor = kit.texture(64,64,c=>{
        const fade=c.createRadialGradient(32,32,0,32,32,32);
        fade.addColorStop(0,'#fff');
        fade.addColorStop(1,'#ffffff00');
        c.fillStyle=fade;
        c.fillRect(0,0,64,64);
    });
    const steamOrigin=pot.localToWorld(vector(.991,.784,0));
    const steam = new T.BufferGeometry();
    const puffs = new T.BufferAttribute(new Float32Array(32*3),3);
    steam.setAttribute('position',puffs);
    const mist = new T.Points(steam,new T.PointsMaterial({map:vapor,size:.32,transparent:true,opacity:.26,depthWrite:false}));
    mist.position.copy(steamOrigin);
    mist.frustumCulled=false;
    scene.add(mist);
    const dust = new T.BufferGeometry();
    dust.setFromPoints(Array.from({length:200},()=>vector(Math.random()*19-10,Math.random()*9-1,Math.random()*14-8)));
    const flecks=new T.Points(dust,new T.PointsMaterial({color:0xffe0a1,map:vapor,size:.056,transparent:true,opacity:.73,depthWrite:false}));
    scene.add(flecks);

    // One printed sheet. Slot zero is a back on both sides for any concealed card.
    const atlas=kit.texture(1536,1904,c=>{
        c.textAlign='center';
        c.textBaseline='middle';
        for(let slot=0;slot<=54;slot++) {
            c.save();
            c.translate(slot%8*192,Math.floor(slot/8)*272);
            c.fillStyle='#fff9e9';
            c.fillRect(0,0,192,272);
            c.strokeStyle='#b9a482';
            c.lineWidth=2;
            c.strokeRect(3,3,186,266);
            if(slot===0) {
                c.fillStyle='#931f21';
                c.fillRect(8,8,176,256);
                c.strokeStyle='#e6a964';
                c.strokeRect(12,12,168,248);
                c.lineWidth=1;
                for(let i=0;i<10;i++) for(let j=0;j<15;j++) {
                    ring(c,24+i*16,24+j*16,10);
                    ring(c,24+i*16,24+j*16,6);
                }
                c.lineWidth=5;
                ring(c,96,136,58);
                c.fillStyle='#921818';
                c.fill();
                c.fillStyle='#ffdc86';
                c.font='bold 77px KaiTi,serif';
                c.fillText('斗',96,140);
            } else {
                const rank=3+Math.floor((slot-1)/4), suit=(slot-1)%4;
                const joker=slot>52;
                const symbol=joker?'★':'♠♥♣♦'[suit];
                const name=joker?(slot===53?'小':'大'):rank<=10?String(rank):'JQKA2'[rank-11];
                const color=(suit%2 ? '#c00b20':'#101828');
                for(let i=0;i<2;i++) {
                    c.fillStyle=color;
                    c.font='900 70px Arial,sans-serif';
                    c.fillText(name,35,45,57);
                    c.font='bold 54px "Segoe UI Symbol",serif';
                    c.fillText(joker?'王':symbol,34,101,52);
                    c.translate(192,272);
                    c.rotate(pi);
                }
                c.fillStyle=color;
                c.font='88px "Segoe UI Symbol",serif';
                if(joker || rank>=11 && rank<=13) {
                    c.strokeStyle='#c19349';
                    c.lineWidth=4;
                    ring(c,96,136,37);
                    c.font='bold 49px "Segoe UI Symbol",serif';
                    c.fillText(joker?symbol:'♞♛♚'[rank-11],96,136,60);
                } else if(rank===14) c.fillText(symbol,96,136);
                else {
                    const count=rank===15?2:rank;
                    c.font='bold 32px "Segoe UI Symbol",serif';
                    for(let j=0;j<count;j++) {
                        if(count%2 && j===count-1) c.fillText(symbol,96,136);
                        else {
                            const rows=Math.floor(count/2);
                            c.fillText(symbol,rows===1?96:77+j%2*38,rows===1?75+j*122:47+Math.floor(j/2)*178/(rows-1));
                        }
                    }
                }
            }
            c.restore();
        }
    });
    const shape = new T.Shape();
    shape.moveTo(-.449,-.71);
    shape.lineTo(.449,-.71);
    shape.quadraticCurveTo(.5,-.71,.5,-.659);
    shape.lineTo(.5,.659);
    shape.quadraticCurveTo(.5,.71,.449,.71);
    shape.lineTo(-.449,.71);
    shape.quadraticCurveTo(-.5,.71,-.5,.659);
    shape.lineTo(-.5,-.659);
    shape.quadraticCurveTo(-.5,-.71,-.449,-.71);
    const paper = new T.ExtrudeGeometry(shape,{depth:.012,bevelEnabled:false,curveSegments:3});
    paper.translate(0,0,-.006);
    const {position,normal,uv}=paper.attributes;
    for(let i=0;i<position.count;i++) {
        const face=normal.getZ(i);
        uv.setXY(i,face===0?.003:(.5+position.getX(i)*face*.994)/8,face===0?.996:1-(.5-position.getY(i)*.7)/7);
    }
    const offset = new T.InstancedBufferAttribute(new Float32Array(57*2),2);
    paper.setAttribute('printOffset',offset);
    const print = finish(0xffffff,.84,0,atlas);
    print.onBeforeCompile=shader=>{
        shader.vertexShader='attribute vec2 printOffset;\n'+shader.vertexShader.replace('#include <uv_vertex>',
            '#include <uv_vertex>\nif(normal.z > 0.5) vMapUv += printOffset;');
    };
    const cards = new T.InstancedMesh(paper,print,57);
    cards.castShadow=true;
    cards.frustumCulled=false;
    cards.instanceMatrix.setUsage(T.DynamicDrawUsage);
    scene.add(cards);

    const pose=(x,y,z,tilt,yaw=0,roll=0,size=1)=>({x,y,z,tilt,yaw,roll,size});
    const stack=index=>pose(.18,.024+.0125*index,.2,-pi/2,-.32,0,.96);
    const dummy=new T.Object3D(), white=new T.Color(0xffffff), gold=new T.Color(0xffdf81);
    const clamp=T.MathUtils.clamp;
    let layout=[], hand=[], active=false, hovering=-1, drag=null, moving=false, previous;
    function cardFace(node) {
        const rank=Number(node.dataset.rank);
        if(rank===0) return 0;
        if(rank>=16) return rank+37;
        return (rank-3)*4+1+(rank-3+Number(node.dataset.ordinal))%4;
    }
    function update() {
        const board=root.querySelector('.ddz-content');
        const time=performance.now()/1000;
        const phase=board?.dataset.phase;
        const bids=Number(board?.dataset.bids);
        const player=Number(board?.dataset.player);
        const last=Number(board?.dataset.last);
        const before=new Map(layout.map(row=>[row.key,row]));
        const deal=phase==='Bidding' && (previous?.phase!=='Bidding' || Math.floor(bids/4)!==Math.floor(previous.bids/4));
        const reveal=phase==='Playing' && previous?.phase==='Bidding';
        const played=board ? Array.from(board.querySelectorAll('.ddz-play-cards .ddz-card')) : [];
        const newPlay=previous?.phase==='Playing' && played.length>0 && (previous.last!==last || !before.has('play0'));
        const oldSelection=hand.filter(row=>row.chosen);
        hand=[];
        layout=[];
        active=root.querySelector('.ddz-hand')?.dataset.active==='true';
        if(!active || newPlay || deal) {
            drag=null;
            hovering=-1;
            canvas.style.cursor='';
        }
        function add(key,slot,target,from,delay=0,duration=.28,arc=0,chosen=false) {
            const old=before.get(key);
            const index=layout.length;
            const changed=!old || Object.keys(target).some(k=>old.target[k]!==target[k]);
            const card=from || changed
                ? {from:from||old?.current||target,current:{},target,start:time+delay,duration,arc}
                : old;
            Object.assign(card,{index,key,chosen});
            layout.push(card);
            offset.setXY(index,slot%8/8,-Math.floor(slot/8)/7);
            cards.setColorAt(index,chosen?gold:white);
            return card;
        }
        if(root.dataset.preview==='true') {
            for(let i=0;i<49;i++) add('deck'+i,0,stack(i));
            for(let i=0;i<5;i++)
                add('sample'+i,[38,41,48,49,54][i],pose(.54+i*.5,.029+i*.018,2.13+.064*(i-2)**2,-pi/2,-.28-(i-2)*.18));
        } else if(board) {
            const opponents=Array.from(board.querySelectorAll('.ddz-seat'));
            const locations=new Map();
            for(let i=0;i<opponents.length;i++) {
                const seat=opponents[i].dataset;
                const side=i===0?-1:i===opponents.length-1?1:0;
                const center=side?pose(side*2.96,.257,-2.68,-1.05,-.61*side):pose(0,.26,2.89,-1.05);
                locations.set(Number(seat.seat),center);
                for(let j=0;j<Number(seat.count);j++) {
                    const spread=(j-(seat.count-1)*.5)*.118;
                    const angle=center.yaw;
                    const target=pose(center.x+spread*Math.cos(angle),center.y,center.z-spread*Math.sin(angle),-1.05,angle+.31,0,.71);
                    const order=j*3+i;
                    add('seat'+seat.seat+'-'+j,0,target,deal?stack(53-order):reveal&&j>=17?pose(0,.21,-2.64,-pi/2):null,deal?order*.018:0,.39,.77);
                }
            }
            const buttons=root.querySelectorAll('.ddz-hand .ddz-card');
            buttons.forEach((node,i)=>{
                const slot=cardFace(node);
                const x=(i-(buttons.length-1)*.5)*Math.min(.78,7.48/Math.max(1,buttons.length-1));
                const chosen=node.classList.contains('selected');
                const lift=chosen?.46:0;
                const target=pose(x,.487+.54*lift,2.87-.82*lift,-.99,.116,0,1.19);
                const key='hand'+slot;
                const order=i*3+2;
                const origin=deal?stack(53-order):reveal&&!before.has(key)?pose(0,.12,-2.68,-pi/2):null;
                const card=add(key,slot,target,origin,deal?order*.018:0,origin?.45:.14,origin?.94:0,chosen);
                card.node=node;
                card.handIndex=i;
                hand.push(card);
            });
            board.querySelectorAll('.ddz-bottom-cards .ddz-card').forEach((node,i)=>{
                const target=pose((i-1)*.889,.021,-2.84,-pi/2,0,0,.848);
                const from=deal?stack(2-i):reveal?{...target,tilt:pi/2}:null;
                add('bottom'+i,cardFace(node),target,from,deal?.94+i*.045:i*.064,.4,.67);
            });
            played.forEach((node,i)=>{
                const spacing=Math.min(.68,5.82/Math.max(1,played.length-1));
                const target=pose((i-(played.length-1)*.5)*spacing,.034+i*.015,-.118,-pi/2,0,.02,Math.min(1.04,.25+spacing*1.86));
                const source=last===player?oldSelection[i]?.current:locations.get(last);
                add('play'+i,cardFace(node),target,newPlay?source:null,i*.019,.32,.91);
            });
            if(newPlay && (played.length===4 && played.every(n=>n.dataset.rank===played[0].dataset.rank)
                || played.length===2 && played.every(n=>Number(n.dataset.rank)>=16))) kit.focus([0,0,0],7);
        }
        cards.count=layout.length;
        offset.needsUpdate=true;
        previous={phase,bids,last};
        place(time);
    }
    function range(i) {
        return drag && i>=Math.min(drag.start,drag.end) && i<=Math.max(drag.start,drag.end);
    }
    function place(time) {
        moving=false;
        for(const row of layout) {
            const {from,target,current,index,handIndex}=row;
            const progress=kit.reduced || from===target ? 1 : clamp((time-row.start)/row.duration,0,1);
            const eased=progress*progress*(3-2*progress);
            for(const key in target) current[key]=T.MathUtils.lerp(from[key],target[key],eased);
            const {x,y,z,tilt,yaw,roll,size}=current;
            const lift=range(handIndex)?(drag.choose-row.chosen)*.46:!drag && handIndex===hovering?.103:0;
            dummy.position.set(x,y+.54*lift+row.arc*Math.sin(progress*pi),z-.82*lift);
            dummy.rotation.set(tilt,yaw,roll,'YXZ');
            dummy.scale.setScalar(size);
            dummy.updateMatrix();
            cards.setMatrixAt(index,dummy.matrix);
            cards.setColorAt(index,(range(handIndex)?drag.choose:row.chosen)?gold:white);
            moving ||= progress<1;
        }
        cards.boundingSphere=null;
        cards.instanceMatrix.needsUpdate=cards.instanceColor.needsUpdate=true;
        kit.invalidateShadow();
    }
    function frame(t) {
        if(moving) place(t);
        if(kit.reduced) t=0;
        flecks.rotation.y=.08*Math.sin(t*.32);
        flecks.position.y=.29*Math.sin(t*.71);
        for(let i=0;i<puffs.count;i++) {
            const f=(i/puffs.count+t*.54)%1;
            puffs.setXYZ(i,.51*f+f*.142*Math.sin(9*f+t*1.8),f*1.72,Math.sin(f*18+t*2)*f*.126);
        }
        puffs.needsUpdate=true;
    }
    function hit(ray) {
        if(!hand.length) return -1;
        const result=ray.intersectObject(cards,false)[0];
        return result ? layout[result.instanceId].handIndex ?? -1 : -1;
    }
    function pick(ray) {
        hand[hit(ray)]?.node.click();
    }
    function hover(ray) {
        const next=active && ray ? hit(ray) : -1;
        if(next===hovering) return;
        hovering=next;
        canvas.style.cursor=next<0?'':'pointer';
        place(performance.now()/1000);
    }
    // Reserve only gestures starting on an actionable card. All others belong to the shared orbit controls.
    const pointer=new T.Raycaster();
    function select(event) {
        if(!active || event.button!==0 && event.type==='pointerdown') return;
        if(event.type!=='pointerdown' && drag?.id!==event.pointerId) return;
        const rect=canvas.getBoundingClientRect();
        pointer.setFromCamera({x:(event.clientX-rect.left)*2/rect.width-1,y:1-(event.clientY-rect.top)*2/rect.height},kit.camera);
        if(event.type==='pointerdown') {
            const index=hit(pointer);
            if(index<0 || !event.isPrimary) return;
            // Raised cards uncover their neighbours. Keep hit surfaces fixed until release.
            const targets=hand.map(row=>{
                const part=new T.Mesh(paper,print);
                cards.getMatrixAt(row.index,part.matrixWorld);
                return part;
            });
            drag={start:index,end:index,id:event.pointerId,choose:!hand[index].chosen,targets};
            canvas.setPointerCapture(event.pointerId);
        } else {
            const result=pointer.intersectObjects(drag.targets,false)[0];
            if(result) drag.end=drag.targets.indexOf(result.object);
        }
        event.stopImmediatePropagation();
        if(event.type==='pointerup') {
            for(const row of hand)
                if(range(row.handIndex) && row.chosen!==drag.choose) row.node.click();
        }
        if(event.type!=='pointermove' && event.type!=='pointerdown') drag=null;
        place(performance.now()/1000);
    }
    const gestures=['pointerdown','pointermove','pointerup','pointercancel','lostpointercapture'];
    for(const name of gestures) canvas.addEventListener(name,select,true);
    function dispose() {
        for(const name of gestures) canvas.removeEventListener(name,select,true);
    }
    function view(aspect,preview,top) {
        const small=root.clientWidth<=860 || root.clientHeight<=570;
        if(preview) return small
            ? {eye:[3.91,4.73,8.2],target:[0,-1.38,0],fov:51}
            : {eye:[7.75,3.69,4.55],target:[-1.13,1.02,1.98],fov:44};
        const panel=root.clientWidth>1100 && root.clientHeight>570;
        const offset=panel?1.42:0;
        const span=panel?aspect*.78:aspect;
        if(top) return {eye:[offset,11,.26],target:[offset,0,.25],fov:2*Math.atan(Math.max(5.35,5.07/span)/11)*180/pi};
        return {eye:[offset,8.25,8.67],target:[offset,.23,.38],fov:2*Math.atan(Math.max(.39,.519/span))*180/pi};
    }
    return {update,frame,pick,hover,view,dispose};
}
