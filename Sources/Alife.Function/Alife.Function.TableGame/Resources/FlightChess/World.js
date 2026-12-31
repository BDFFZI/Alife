function createWorld(THREE, scene, root, kit) {
    const T = THREE, pi = Math.PI, tau = 2 * pi;
    const teams = [0xed2445, 0x1266eb, 0xffae0a, 0x00ac77];
    const ivory = 0xfff4d3, navy = 0x15365b, marine = 0x087797, copper = 0xd97e39, ice = 0x7eeaf7;
    const paint = new T.MeshStandardMaterial({vertexColors:true, roughness:.42, envMapIntensity:.22});
    const gold = new T.MeshStandardMaterial({color:0xffba45, metalness:.53, roughness:.32});
    const light = new T.MeshBasicMaterial({color:0xffefac, toneMapped:false});
    const glass = new T.MeshStandardMaterial({color:0x125377, roughness:.16, metalness:.36});
    const up = new T.Vector3(0,1,0);
    let seed = 71;
    function rand() {
        seed = Math.imul(1664525,seed) + 1013904223 >>> 0;
        return seed / 4294967296;
    }

    function group(parent,x=0,y=0,z=0) {
        const g = new T.Group();
        g.position.set(x,y,z);
        parent.add(g);
        return g;
    }
    // Small painted parts share one finish, including all four liveries.
    function mesh(parent,geometry,finish,x=0,y=0,z=0) {
        if (typeof finish === 'number') {
            const color = new T.Color(finish);
            const colors = new Float32Array(geometry.attributes.position.count * 3);
            for (let i=0;i<colors.length;i+=3) color.toArray(colors,i);
            geometry.setAttribute('color',new T.BufferAttribute(colors,3));
            finish = paint;
        }
        const part = new T.Mesh(geometry,finish);
        part.castShadow = part.receiveShadow = !finish.isMeshBasicMaterial;
        part.position.set(x,y,z);
        parent.add(part);
        return part;
    }
    function block(parent,finish,x,y,z,w,h,d) {
        return mesh(parent,new T.BoxGeometry(w,h,d),finish,x,y,z);
    }
    function oval(parent,finish,x,y,z,w,h,d,n=10) {
        const part = mesh(parent,new T.SphereGeometry(1,n,Math.ceil(n*.62)),finish,x,y,z);
        part.scale.set(w,h,d);
        return part;
    }
    function drum(parent,finish,x,y,z,r,h,b=r,n=24) {
        return mesh(parent,new T.CylinderGeometry(r,b,h,n),finish,x,y,z);
    }
    function ring(parent,finish,x,y,z,r,t,n=40) {
        const part = mesh(parent,new T.TorusGeometry(r,t,6,n),finish,x,y,z);
        part.rotation.x = -pi/2;
        return part;
    }
    function rod(parent,finish,a,b,r) {
        const delta = new T.Vector3().subVectors(b,a);
        const part = drum(parent,finish,0,0,0,r,delta.length(),r,7);
        part.position.lerpVectors(a,b,.5);
        part.quaternion.setFromUnitVectors(up,delta.normalize());
    }
    function slab(parent,finish,shape,y,depth,bevel) {
        const g = new T.ExtrudeGeometry(shape,{depth,bevelThickness:bevel,bevelSize:bevel,bevelSegments:2,curveSegments:5});
        return mesh(parent,g.rotateX(-pi/2),finish,0,y,0);
    }
    function rounded(width,length,r) {
        const x=width/2, z=length/2, s=new T.Shape();
        s.moveTo(-x+r,-z);
        s.lineTo(x-r,-z); s.quadraticCurveTo(x,-z,x,-z+r);
        s.lineTo(x,z-r); s.quadraticCurveTo(x,z,x-r,z);
        s.lineTo(-x+r,z); s.quadraticCurveTo(-x,z,-x,z-r);
        s.lineTo(-x,-z+r); s.quadraticCurveTo(-x,-z,-x+r,-z);
        return s;
    }
    function rotate(x,z,seat) {
        return [[x,z],[-z,x],[-x,-z],[z,-x]][seat%4];
    }
    const quarter = [[-7.2,0],[-7.2,-1],[-7.2,-2],[-7.2,-3],[-6.26,-3.48],[-5.24,-3.48],
        [-4.2,-3.48],[-3.48,-4.2],[-3.48,-5.24],[-3.48,-6.26],[-3,-7.2],[-2,-7.2],[-1,-7.2]];
    const runway = [-6.2,-5.2,-4.2,-3.15,-2.10];
    const track = Array.from({length:52},(_,i)=>rotate(...quarter[i%13],Math.floor(i/13)));
    function point(seat,index,step) {
        let pos;
        if (step<0) pos = [(seat===0||seat===3?-6.12:6.12)+(index%2-.5)*1.5,(seat<2?-6.12:6.12)+(Math.floor(index/2)-.5)*1.5];
        else if (step===0) pos = rotate(-5.44,-2.16,seat);
        else if (step<=50) pos = track[(seat*13+step+2)%52];
        else pos = rotate(step===56?-1.16:runway[step-51],0,seat);
        return new T.Vector3(pos[0],.23,pos[1]);
    }
    function bearing(a,b) { return Math.atan2(a.x-b.x,a.z-b.z); }

    const sun = new T.DirectionalLight(0xffecd0,2.08);
    sun.position.set(-9,13,7);
    sun.castShadow = true;
    sun.shadow.mapSize.setScalar(root.clientWidth<800?1024:1536);
    Object.assign(sun.shadow.camera,{left:-12,right:12,bottom:-12,top:12,near:.5,far:42});
    sun.shadow.normalBias = .025;
    sun.shadow.bias = -.00023;
    const rim = new T.DirectionalLight(0xb4efff,.68);
    rim.position.set(3,4,-8);
    scene.add(sun,rim,new T.HemisphereLight(0xfffdff,0x8fabff,.92));
    scene.fog = new T.Fog(0xbde6ff,65,130);
    const dome = new T.SphereGeometry(145,32,48);
    const sky = [], horizon = new T.Color(0xffebc2), blue = new T.Color(0x4bbaf8);
    const zenith = new T.Color(0x1566ce), below = new T.Color(0x579fe3), tint = new T.Color();
    for(let i=0;i<dome.attributes.position.count;i++) {
        const h=dome.attributes.position.getY(i)/145;
        tint.copy(horizon).lerp(blue,T.MathUtils.smoothstep(h,.01,.25))
            .lerp(zenith,T.MathUtils.smoothstep(h,.25,.7)).lerp(below,T.MathUtils.smoothstep(-h,0,.4));
        sky.push(tint.r,tint.g,tint.b);
    }
    dome.setAttribute('color',new T.Float32BufferAttribute(sky,3));
    mesh(scene,dome,new T.MeshBasicMaterial({vertexColors:true,side:T.BackSide,fog:false,toneMapped:false}));

    const airport = group(scene);
    const grassMap = kit.texture(1024,1024,(ctx,w,h)=>{
        ctx.fillStyle='#81c66a';
        ctx.fillRect(0,0,w,h);
        for(let i=0;i<53000;i++){
            ctx.fillStyle = i%2?'#d7f3565d':'#18804b33';
            ctx.fillRect(rand()*w,rand()*h,1+rand()*3,rand()*5);
        }
        ctx.translate(w/2,h/2);
        ctx.scale(64,64);
        for(let side=0;side<4;side++) {
            for(const [x,z,radius] of [[-1.95,-1.96,1.24],[-5.44,-2.16,.92],[-1.95,-5.22,1.58],[-2.49,-6,.77]]) {
                const shade=ctx.createRadialGradient(x,z,0,x,z,radius);
                shade.addColorStop(0,'#153847b3');
                shade.addColorStop(.55,'#10373656');
                shade.addColorStop(1,'#1a583200');
                ctx.fillStyle=shade;
                ctx.fillRect(x-radius,z-radius,2*radius,2*radius);
            }
            ctx.rotate(pi/2);
        }
    });
    grassMap.offset.set(.5,.5);
    grassMap.repeat.set(1/16,1/16);
    const turf = new T.MeshStandardMaterial({map:grassMap,roughness:1,envMapIntensity:.23});
    function outline(out) {
        const shape = new T.Shape();
        const a=7.2+out, b=3.48+out;
        shape.moveTo(-a,0);
        for(let i=0;i<4;i++){
            shape.lineTo(...rotate(-a,-2.66,i));
            shape.quadraticCurveTo(...rotate(-a,-b,i),...rotate(-6.16,-b,i));
            shape.lineTo(...rotate(-4.67,-b,i));
            shape.quadraticCurveTo(...rotate(-b,-b,i),...rotate(-b,-4.67,i));
            shape.lineTo(...rotate(-b,-6.16,i));
            shape.quadraticCurveTo(...rotate(-b,-a,i),...rotate(-2.66,-a,i));
            shape.lineTo(...rotate(0,-a,i));
        }
        return shape;
    }
    slab(airport,navy,outline(.38),-1.04,.66,.15);
    slab(airport,marine,outline(.61),-.79,.4,.085);
    slab(airport,gold,outline(.68),-.38,.09,.042);
    slab(airport,ivory,outline(.63),-.25,.18,.065);
    slab(airport,0x1e4764,outline(.55),-.024,.042,.018);
    slab(airport,turf,outline(-.58),.03,.026,.024);
    drum(airport,navy,0,-1.32,0,5.1,.72,3.5,48);
    drum(airport,gold,0,-1.72,0,3.55,.14,3.4,48);
    drum(airport,marine,0,-2.04,0,3.32,.52,2.2,48);

    function chevron(g,x,z,heading,finish=ivory,size=1) {
        const arrow=group(g,x,.211,z);
        arrow.rotation.y=heading;
        arrow.scale.setScalar(size);
        for(const side of [-1,1])
            block(arrow,finish,0,0,side*.088,.23,.024,.078).rotation.y=side*.78;
    }
    const asphalt = new T.MeshStandardMaterial({roughness:.82,envMapIntensity:.2,map:kit.texture(256,1024,(c,w,h)=>{
        c.fillStyle='#263d57'; c.fillRect(0,0,w,h);
        for(let i=0;i<12000;i++) {
            c.fillStyle=rand()>.5?'#d5e5ed25':'#03121e33';
            c.fillRect(w*rand(),h*rand(),2,2);
        }
        for(const x of [18,230]){
            c.fillStyle='#fff3c0'; c.fillRect(x,0,6,h);
            c.fillStyle='#ed9952'; c.fillRect(x+9,0,3,h);
        }
        c.fillStyle='#fdffe9';
        for(let i=0;i<7;i++) c.fillRect(121,30+i*150,14,62);
        for(let i=0;i<9;i++) c.fillRect(44+i*20,0,10,65);
    })});
    const docks = [], terminals = [];
    for(let seat=0;seat<4;seat++){
        const side=group(airport), color=teams[seat];
        side.rotation.y=-seat*pi/2;
        for(let i=0;i<13;i++){
            const [x,z]=quarter[i], finish=teams[(seat+i)%4];
            drum(side,ivory,x,.083,z,.475,.096,.496);
            drum(side,finish,x,.16,z,.401,.085,.445);
            if(i===0 || i===7) {
                chevron(side,x+(i===7?-.105:0),z,0);
                if(i===7) chevron(side,x+.105,z,0);
            } else {
                drum(side,ivory,x,.205,z,.091,.01,.091,12);
            }
        }
        for(let i=0;i<13;i++){
            const z=i*.47-2.82;
            drum(side,light,-7.8,.015,z,.043,.044,.052,8);
            block(side,navy,-7.91,-.59,z,.048,.235,.35);
            block(side,i%3?ice:light,-7.94,-.59,z,.028,.125,.24);
        }
        for(let i=0;i<3;i++){
            drum(side,navy,-7.14,-1.23,(i-1)*1.83,.73,.64,.59);
            drum(side,gold,-7.14,-1.60,(i-1)*1.83,.66,.14);
            drum(side,ice,-7.14,-1.73,(i-1)*1.83,.54,.12,.45);
        }
        // Runway threshold, approach lights and the shortcut over the opposite runway.
        const road = block(side,asphalt,-4.06,.08,0,1.31,.054,5.5);
        road.rotation.y=pi/2;
        for(const sign of [-1,1]){
            for(let i=0;i<14;i++) {
                drum(side,light,-6.55+i*.38,.136,sign*.623,.039,.071,.045,8);
                if(i<9) drum(side,color,4.2,.112,sign*(.82+i*.245),.078,.065,.085,9);
            }
            chevron(side,4.2,sign*1.65,-pi/2,color,1.35);
        }
        chevron(side,4.2,-1.95,-pi/2,color,1.35);
        for(const x of runway) {
            slab(side,ivory,rounded(.81,.84,.17),.121,.03,.022).position.x=x;
            slab(side,color,rounded(.69,.72,.11),.168,.014,.021).position.x=x;
            chevron(side,x,0,0,ivory,1.42);
        }
        drum(side,gold,-5.44,.117,-2.16,.69,.087,.73);
        drum(side,color,-5.44,.18,-2.16,.61,.055);
        ring(side,ivory,-5.44,.209,-2.16,.5,.025);
        chevron(side,-5.44,-2.16,pi-.44,ivory,1.8);
        for(let j=0;j<4;j++)
            drum(side,color,-6.14-j*.178,.11,-2.49-j*.083,.055,.055,.066,8);
        const [cx,cz]=rotate(-6.12,-6.12,seat);
        const pad=group(airport,cx,0,cz);
        slab(pad,navy,rounded(2.88,2.88,.86),-1.25,.6,.20);
        slab(pad,color,rounded(3.23,3.23,.95),-.79,.48,.115);
        slab(pad,gold,rounded(3.38,3.38,1),-.24,.08,.052);
        slab(pad,ivory,rounded(3.3,3.3,.95),-.119,.105,.05);
        slab(pad,color,rounded(3.06,3.06,.84),.025,.066,.046);
        drum(pad,copper,0,-1.6,0,1.46,.48,.85);
        drum(pad,gold,0,-1.91,0,.91,.14);
        drum(pad,ice,0,-2.06,0,.75,.16,.49);
        for(let j=0;j<4;j++) {
            const p=point(seat,j,-1);
            drum(airport,navy,p.x,.139,p.z,.701,.04);
            drum(airport,ivory,p.x,.184,p.z,.624,.09,.66);
            drum(airport,0xaccad2,p.x,.23,p.z,.328,.008);
        }
        for(const sign of [-1,1]){
            block(side,gold,-5.42+sign*.42,-.20,-4.24,.135,.21,.66);
            block(side,gold,-4.24,-.20,-5.42+sign*.42,.66,.21,.135);
        }
        const marker=ring(scene,light,cx,.2,cz,1.93,.062,56);
        docks.push(marker);
        terminals.push(side);
    }
    drum(airport,navy,0,.122,0,1.54,.15,1.65,64);
    ring(airport,gold,0,.2,0,1.51,.079,64);
    ring(airport,gold,0,.2,0,1.18,.04,56);
    for(let i=0;i<48;i++){
        const a=i*tau/48;
        block(airport,i%3?ivory:gold,1.34*Math.sin(a),.212,1.34*Math.cos(a),i%3?.026:.072,.042,i%3?.11:.20).rotation.y=a;
    }

    function tree(g,x,y,z,s) {
        drum(g,0x925135,x,y+s*.23,z,.065*s,.46*s,.09*s,7);
        for(let i=0;i<3;i++)
            drum(g,[0x086c5e,0x109865,0x71b943][i],x,y+s*(.43+.20*i),z,.02*s,.5*s,(.32-.05*i)*s,9);
    }
    function cottage(g,x,y,z,s,angle,roof) {
        const house=group(g,x,y,z);
        house.scale.setScalar(s);
        house.rotation.y=angle;
        block(house,ivory,0,.38,0,1,.76,.84);
        block(house,navy,0,.12,0,1.05,.13,.9);
        for(const sign of [-1,1]){
            block(house,roof,0,.87,sign*.25,1.18,.12,.67).rotation.x=sign*.53;
            block(house,marine,sign*.51,.51,0,.034,.25,.51);
            for(const x of [-.34,.34]) block(house,glass,x,.49,sign*.421,.155,.23,.035);
            block(house,copper,0,.29,sign*.425,.25,.51,.028);
        }
        block(house,roof,0,1.041,0,1.25,.087,.11);
        block(house,copper,.29,1.04,-.18,.13,.46,.14);
        block(house,ivory,.29,1.25,-.18,.18,.08,.20);
    }
    function tower(g,x,z,s) {
        const t=group(g,x,0,z);
        t.scale.setScalar(s);
        drum(t,navy,0,.09,0,.48,.18,.56,12);
        for(let k=0;k<5;k++) drum(t,k%2?teams[0]:ivory,0,.41+k*.46,0,.41-k*.035,.46,.445-k*.035,16);
        for(let k=0;k<3;k++){
            const r=.439-k*.063;
            block(t,navy,0,.42+k*.86,r,.145,.28,.04);
            block(t,ice,0,.45+k*.86,r+.022,.09,.17,.02);
        }
        drum(t,navy,0,2.55,0,.55,.18,.29);
        drum(t,gold,0,2.68,0,.56,.09);
        ring(t,navy,0,2.93,0,.515,.025);
        drum(t,light,0,2.99,0,.296,.56);
        for(let j=0;j<10;j++){
            const a=j*tau/10;
            drum(t,navy,Math.sin(a)*.51,2.83,Math.cos(a)*.51,.016,.23,.016,5);
            drum(t,navy,Math.sin(a)*.31,2.99,Math.cos(a)*.31,.022,.56,.022,5);
        }
        drum(t,navy,0,3.27,0,.4,.09);
        drum(t,teams[0],0,3.49,0,.054,.38,.432,16);
        oval(t,gold,0,3.72,0,.105,.12,.105);
        drum(t,navy,0,3.98,0,.021,.49,.026,6);
        block(t,teams[0],.18,4.09,0,.34,.2,.035);
    }
    for(const [i,side] of terminals.entries()){
        tree(side,-1.25,.08,-2.6,.79);
        tree(side,-1.07,.08,-2.14,.52);
        tree(side,-2.65,.08,-2.46,.69);
        tree(side,-2.71,.08,-1.94,.53);
        cottage(side,-1.95,.08,-1.96,1.02,.72,teams[i]);
        for(let j=0;j<26;j++){
            const a=rand()*tau;
            const x=Math.sin(a)*.89-1.92,z=Math.cos(a)*.9-1.89;
            oval(side,[0xffc642,0xfffaf1,0xf67455,0x388a45][j%4],x,.125,z,.066,.09,.066,6);
        }
        for(let j=0;j<5;j++) tree(side,-2.55+j*.28,.08,-5.95+.45*Math.sin(j),.42+rand()*.53);
        const control=group(side,.03,0,-1.27);
        control.scale.set(.88,.76,.84);
        drum(control,ivory,-2.25,.62,-4.63,.21,1.09,.31,10);
        drum(control,teams[i],-2.25,.90,-4.63,.237,.16,.255,10);
        drum(control,navy,-2.25,1.19,-4.63,.43,.12,.24,10);
        drum(control,glass,-2.25,1.37,-4.63,.38,.27,.32,10);
        drum(control,teams[i],-2.25,1.56,-4.63,.13,.16,.46,10);
        drum(control,ivory,-2.25,1.79,-4.63,.023,.32,.037,6);
        oval(control,light,-2.25,1.99,-4.63,.07,.08,.07,8);
        for(let j=0;j<3;j++) {
            const x=-1.5-j*.38;
            block(control,ivory,x,.28,-4.33,.37,.41,.61);
            oval(control,teams[i],x,.47,-4.33,.2,.17,.32);
            block(control,navy,x,.25,-4.016,.27,.32,.025);
        }
        drum(side,ivory,-6.15,.62,-1.22,.026,1.1,.04,8);
        for(let k=0;k<5;k++)
            drum(side,k%2?ivory:teams[0],-6.1+.127*k,1.15-.03*k,-1.22,.126-k*.015,.14,.11-k*.015,9).rotation.z=1.34;
    }
    kit.batch(airport);

    const islands=group(scene);
    function island(x,y,z,size,angle,beacon) {
        const isle=group(islands,x,y,z);
        isle.scale.setScalar(size);
        isle.rotation.y=angle;
        drum(isle,0x5a6684,0,-1.45,0,1.96,2.5,.34,12);
        for(let j=0;j<15;j++) {
            const a=tau*j/15, h=.6+2*rand(), r=.34+rand()*.45;
            const bx=Math.sin(a), bz=Math.cos(a);
            drum(isle,[0x647491,0x997865,0xb99173][j%3],bx*1.48,-.32-h/2,bz*1.48,r,h,.09,7);
            oval(isle,j%2?0x64ae5d:0xb1cb51,bx*1.67,-.14,bz*1.67,.63,.37,.64,8);
            if(j%4!==0) tree(isle,bx*1.58,.09,bz*1.58,.58+rand()*1.15);
        }
        drum(isle,0x9acc5b,0,-.13,0,1.83,.36,2.02,24);
        if(beacon) tower(isle,0,-.23,1.25);
        else tree(isle,-.27,.11,-.6,2.75);
        cottage(isle,-.65,.059,.67,.99,.29,teams[0]);
        cottage(isle,.82,.06,.4,.76,-.45,marine);
        cottage(isle,.67,.065,-.78,.92,1.81,0xffaa39);
    }
    island(11.55,-1.45,-5.73,1.21,-.6,true);
    island(-11.26,-1.2,.45,1.10,.58,true);
    island(-5,-2.2,-13.6,1.7,.5,false);
    island(4.5,-3.3,14.6,1.54,pi,true);
    island(17,-4,11,1.76,3,false);
    island(-21,-4,-12,1.74,.3,false);
    kit.batch(islands);
    islands.children.forEach(item=>{item.castShadow=false;});

    const clouds=group(scene);
    const mist = new T.MeshLambertMaterial({color:0xeef9ff,emissive:0x6892c9});
    function cloud(x,y,z,s) {
        for(let i=0;i<6;i++){
            const a=i*tau/6;
            const r=s*(.38+rand()*.47);
            oval(clouds,mist,x+Math.sin(a)*s,y+rand()*.26*s,z+Math.cos(a)*s*.52,r,r*.8,r,8);
        }
        oval(clouds,mist,x,y+s*.37,z,s,s,s*.86,10);
    }
    for(let i=0;i<36;i++) {
        const a=i*2.4, r=11+rand()*19;
        cloud(Math.sin(a)*r,-7-rand()*7,Math.cos(a)*r,2+rand()*3.5);
    }
    for(let i=0;i<19;i++) {
        const a=i*tau/19;
        cloud(48*Math.sin(a),rand()*5-6,48*Math.cos(a),3+rand()*4);
    }
    kit.batch(clouds);
    clouds.children[0].castShadow=clouds.children[0].receiveShadow=false;

    const balloons=[];
    function balloon(x,y,z,s,color,second) {
        const basket=group(scene,x,y,z);
        basket.scale.setScalar(s);
        const profile=[[.23,-1.45],[.32,-1.24],[.53,-.99],[.79,-.67],[.96,-.32],[1,.0],[.92,.42],[.73,.75],[.42,.98],[.08,1.07]];
        for(let i=0;i<12;i++){
            const skin=new T.LatheGeometry(profile.map(([r,h])=>new T.Vector2(r,h)),4,i*pi/6,pi/6);
            const p=skin.attributes.position;
            for(let j=0;j<p.count;j++) {
                const bulge=1+.046*Math.sin(pi*Math.floor(j/profile.length)/4);
                p.setXYZ(j,p.getX(j)*bulge,p.getY(j),p.getZ(j)*bulge);
            }
            skin.computeVertexNormals();
            mesh(basket,skin,i%2?ivory:color);
        }
        drum(basket,second,0,1.079,0,.11,.11,.22);
        drum(basket,second,0,-1.39,0,.318,.19,.238);
        ring(basket,gold,0,-1.29,0,.312,.036);
        ring(basket,gold,0,-.89,0,.646,.026);
        for(let k=0;k<4;k++){
            const a=(k+.5)*pi/2;
            const pos=(r,h)=>new T.Vector3(r*Math.sin(a),h,r*Math.cos(a));
            rod(basket,navy,pos(.27,-2.07),pos(.615,-.89),.015);
            oval(basket,second,Math.sin(a)*.69,-.864,Math.cos(a)*.69,.081,.109,.079);
        }
        drum(basket,copper,0,-2.21,0,.292,.38,.218,12);
        drum(basket,gold,0,-2.02,0,.32,.068);
        oval(basket,light,0,-1.61,0,.087,.18,.087);
        kit.batch(basket);
        basket.children.forEach(item=>{item.castShadow=false;});
        balloons.push({basket,x,y});
    }
    balloon(-11,3.1,-7,1.63,0xff5145,0xec9922);
    balloon(6,3.25,-13,1.36,0xe93e31,0xf7a628);
    balloon(15,1.54,3,1.52,0xf7aa19,marine);
    balloon(-6,-2.57,13,1.42,marine,teams[0]);
    balloon(-12,1.7,-23,1.1,marine,copper);

    // Longitudinal axis is -Z. Keep the propeller separate from the airframe.
    function aeroplane(color) {
        const plane=new T.Group();
        const hull=group(plane);
        const profile=[[.035,-.55],[.073,-.43],[.12,-.13],[.155,.13],[.142,.29],[.108,.37]];
        mesh(hull,new T.LatheGeometry(profile.map(p=>new T.Vector2(...p)),16),color,0,.258,0).rotation.x=-pi/2;
        drum(hull,navy,0,.258,-.335,.152,.093,.152,16).rotation.x=pi/2;
        drum(hull,ivory,0,.258,-.275,.15,.042,.15,16).rotation.x=pi/2;
        oval(hull,0xffbd3a,0,.258,-.414,.08,.08,.09);
        oval(hull,navy,0,.383,.015,.115,.12,.177,14);
        oval(hull,0x66dcff,0,.415,-.026,.103,.092,.114,12);
        oval(hull,ivory,-.043,.478,-.054,.025,.014,.051);
        oval(hull,color,0,.248,.406,.298,.036,.109);
        oval(hull,color,0,.321,.427,.039,.166,.104).rotation.x=.44;
        oval(hull,ivory,0,.39,.453,.043,.027,.096);
        for(const sign of [-1,1]) {
            const wing=group(hull,0,.217,-.074);
            wing.rotation.z=sign*.088;
            const foil=slab(wing,color,rounded(.561,.236,.079),-.02,.044,.019);
            foil.position.x=sign*.325;
            foil.rotation.y=-sign*.093;
            block(wing,ivory,sign*.485,.004,.043,.057,.087,.278).rotation.y=-sign*.093;
            drum(wing,ivory,sign*.348,.046,.025,.068,.012,.068,12);
            drum(wing,color,sign*.348,.053,.025,.042,.009,.042,12);
            rod(hull,navy,new T.Vector3(0,.187,-.14),new T.Vector3(sign*.124,.06,-.146),.017);
            drum(hull,0x11263e,sign*.123,.068,-.146,.068,.05,.068,12).rotation.z=pi/2;
            drum(hull,ivory,sign*.154,.068,-.146,.036,.015,.036,10).rotation.z=pi/2;
        }
        kit.batch(hull);
        const prop=group(plane,0,.258,-.398);
        oval(prop,navy,0,0,0,.041,.249,.018);
        for(const sign of [-1,1]) oval(prop,ivory,0,.214*sign,0,.027,.03,.018,6);
        kit.batch(prop);
        return plane;
    }
    const fleet = teams.map(aeroplane);
    const badgeInk = ['1','2','3','4','×2','×3','×4'].map(text=>new T.MeshBasicMaterial({
        map:kit.texture(96,96,c=>{
            c.fillStyle='#123452'; c.fillRect(0,0,96,96);
            c.strokeStyle='#ffe299'; c.lineWidth=6; c.beginPath(); c.arc(48,48,45,0,tau); c.stroke();
            c.fillStyle='white'; c.textAlign='center'; c.textBaseline='middle';
            c.font='bold '+(text.length===1?66:53)+'px sans-serif'; c.fillText(text,48,51);
        }),toneMapped:false
    }));
    const star=new T.Shape();
    for(let j=0;j<10;j++){
        const angle=tau*j/10,r=j%2?.217:.455;
        const x=r*Math.sin(angle),y=r*Math.cos(angle);
        if(j===0) star.moveTo(x,y); else star.lineTo(x,y);
    }
    const hitSphere = new T.SphereGeometry(.662,10,8);
    const trailBall = new T.SphereGeometry(1,6,4);
    const smoke = new T.MeshBasicMaterial({color:ivory});
    const planes = Array.from({length:16},(_,id)=>{
        const seat=Math.floor(id/4), index=id%4;
        const body=group(scene), model=fleet[seat].clone();
        body.add(model);
        const halo=ring(body,light,0,.022,0,.66,.045,32);
        const badge=mesh(body,new T.CircleGeometry(.204,24),badgeInk[index],.44,.54,.27);
        const award=slab(scene,gold,star,.255,.09,.038);
        award.position.copy(point(seat,index,-1)).y=.26;
        const target=new T.Mesh(hitSphere,light);
        target.position.y=.212;
        target.visible=false;
        body.add(target);
        const wake=group(scene);
        for(let i=0;i<10;i++) mesh(wake,trailBall,i%3?smoke:light);
        wake.visible=false;
        return {seat,index,body,model,halo,badge,award,target,wake};
    });
    const escort=fleet[0].clone();
    escort.scale.setScalar(3.1);
    escort.position.set(.5,1.3,8.6);
    scene.add(escort);

    // Round the edges while keeping the six flat contact faces.
    const die=group(scene,0,.90,0), cube=new T.BoxGeometry(1.4,1.4,1.4,10,10,10);
    const vertices=cube.attributes.position,normals=cube.attributes.normal;
    const p=new T.Vector3(), q=new T.Vector3();
    for(let i=0;i<vertices.count;i++){
        p.fromBufferAttribute(vertices,i);
        q.copy(p).clampScalar(-.535,.535);
        p.sub(q).normalize();
        normals.setXYZ(i,p.x,p.y,p.z);
        q.addScaledVector(p,.165);
        vertices.setXYZ(i,q.x,q.y,q.z);
    }
    mesh(die,cube,0xfff7de);
    const faces = [[0,1,0],[0,0,1],[1,0,0],[-1,0,0],[0,0,-1],[0,-1,0]].map((v,i)=>{
        const surface=group(die);
        surface.quaternion.setFromUnitVectors(up,new T.Vector3(...v));
        for(const n of ['4','08','048','0268','02468','023568'][i]) {
            const r=i===0?.175:.107;
            drum(surface,i===0||i===3?0xcd102c:0x132848,(n%3-1)*.356,.698,(Math.floor(n/3)-1)*.356,r,.017,r,20);
        }
        return surface.quaternion.clone().invert();
    });
    kit.batch(die);
    const dieRing=ring(scene,light,0,.25,0,1.11,.044);
    const canvas=root.querySelector('.tg-canvas');
    let previousRoll, previousTurn, preview, rollButton, tumble, hovered;
    const picking = new Map();

    function update() {
        const setup=root.dataset.preview==='true';
        const stage=root.querySelector('.flight-stage');
        const count=Number(stage?.dataset.roll||0), face=Number(stage?.dataset.face||6);
        const turn=setup?-1:Number(stage.dataset.turn);
        const reset=setup || preview!==setup || count<previousRoll;
        const rolling=!reset && !kit.reduced && count>previousRoll;
        const now=performance.now()*.001;
        const end=faces[face-1];
        if(rolling) tumble={start:now,from:die.quaternion.clone(),end};
        else if(reset || !tumble){
            tumble=null;
            die.quaternion.copy(end);
            die.position.set(0,.9,0);
        }
        preview=setup;
        escort.visible=setup;
        hover(null);
        picking.clear();
        rollButton=root.querySelector('.flight-roll:enabled');
        dieRing.visible=!!rollButton;
        docks.forEach((m,i)=>m.visible=i===turn);
        for(const plane of planes) {
            const {seat,index,body,model,badge,halo,award,target,wake}=plane;
            const button=root.querySelector('.flight-plane[data-seat="'+seat+'"][data-plane="'+(index+1)+'"]');
            const step=setup?-1:Number(button.dataset.step);
            const movable=!setup && !button.disabled;
            const stacked=!setup && +button.dataset.count>1;
            plane.hidden=!setup && button.hidden;
            const previous=plane.step;
            if(reset || previous!==step) {
                const at=point(seat,index,step);
                plane.at=at;
                plane.yaw=step<0?(-seat*pi/2-2.36):bearing(at,point(seat,index,step+1));
                plane.size=step<0?1.08:step===0?.95:.79;
                plane.step=step;
                plane.trip=null;
                wake.visible=false;
                if(!reset && !kit.reduced) {
                    const from=point(seat,index,previous);
                    const changes=[];
                    function leg(to,height,duration) {
                        const origin=changes.at(-1)?.to||from;
                        changes.push({from:origin,to,height,duration,yaw:bearing(origin,to)});
                    }
                    // Use intermediate landings only when they agree with the authoritative endpoint.
                    if(step===-1 || step===0) leg(at,step<0?2.3:1.42,step<0?.74:.68);
                    else {
                        const landing=previous+face;
                        const stops=landing===14?[14,18,30]:landing===18?[18,30,34]:
                            landing>56?[56,112-landing]:landing<50 && landing%4===2?[landing,landing+4]:[landing];
                        if(stops.at(-1)===step) {
                            for(let k=previous+1;k<=stops[0];k++) leg(point(seat,index,k),.22,.128);
                            for(let k=1;k<stops.length;k++) {
                                const leap=stops[k]-stops[k-1]===12;
                                leg(point(seat,index,stops[k]),leap?2.72:1.27,leap?.69:.43);
                            }
                        } else leg(at,1.58,.63);
                    }
                    plane.trip={changes,start:now+(step<0?.33:rolling && seat!==previousTurn?.34:0),index:0};
                    if(seat===previousTurn && (step===0 || step===56 || changes.some(l=>l.height>2))) {
                        const last=changes.at(-1);
                        const center=last.from.clone().lerp(at,.5);
                        kit.focus([center.x,.5,center.z],Math.max(13,12/kit.camera.aspect));
                    }
                }
                body.position.copy(plane.trip?plane.trip.changes[0].from:at);
                model.rotation.set(0,plane.yaw,0,'YXZ');
                model.scale.setScalar(plane.size);
            }
            award.visible=step===56 && !plane.trip;
            body.visible=!!plane.trip || (!plane.hidden && step!==56);
            halo.visible=movable;
            badge.visible=movable || stacked;
            badge.material=badgeInk[stacked?+button.dataset.count+2:index];
            if(movable) picking.set(target,button);
        }
        previousTurn=turn;
        previousRoll=count;
    }

    function hit(ray) {
        if(!ray || preview) return null;
        if(rollButton && ray.intersectObject(die,true).length) return rollButton;
        const contact=ray.intersectObjects(Array.from(picking.keys()),false)[0];
        return contact?picking.get(contact.object):null;
    }
    function hover(ray) {
        hovered=hit(ray);
        canvas.style.cursor=hovered?'pointer':'grab';
    }
    function pick(ray) { hit(ray)?.click(); }

    function advance(plane,t) {
        const {body,model,trip,wake}=plane;
        let leg=trip.changes[trip.index];
        if(t<trip.start) return;
        while(t>=trip.start+leg.duration) {
            trip.start+=leg.duration;
            leg=trip.changes[++trip.index];
            if(!leg) {
                plane.trip=null;
                wake.visible=false;
                body.position.copy(plane.at);
                model.rotation.set(0,plane.yaw,0);
                model.scale.setScalar(plane.size);
                body.visible=!plane.hidden && plane.step!==56;
                plane.award.visible=plane.step===56;
                return;
            }
        }
        const u=(t-trip.start)/leg.duration;
        function arc(v,pos) {
            pos.lerpVectors(leg.from,leg.to,v);
            pos.y+=4*leg.height*v*(1-v);
        }
        arc(u,body.position);
        const bank=Math.sin(u*pi);
        const pitch=leg.height>.5?.32:.12;
        const delta=plane.yaw-leg.yaw;
        const yaw=leg.yaw+(trip.index===trip.changes.length-1?T.MathUtils.smoothstep(u,.68,1)*Math.atan2(Math.sin(delta),Math.cos(delta)):0);
        model.rotation.set(pitch*Math.sin(tau*u),yaw,bank*pitch);
        model.scale.setScalar(plane.size+bank*(leg.height>.5?.33:.08));
        wake.visible=leg.height>.5;
        if(wake.visible) wake.children.forEach((p,i)=>{
            const v=u-(i+1)*.046;
            p.visible=v>=0;
            if(p.visible){
                arc(v,p.position);
                p.position.y+=.2;
                p.scale.setScalar(.098*(1-i*.079)*Math.min(1,(1-u)*6));
            }
        });
        if(plane.step===56 && trip.index===trip.changes.length-1) model.scale.multiplyScalar(1-u);
    }

    function frame(t) {
        const time=kit.reduced?0:t;
        if(tumble) {
            const u=T.MathUtils.clamp((t-tumble.start)/.78,0,1);
            const hop=u<.68?u/.68:u<.89?(u-.68)/.21:(u-.89)/.11;
            const y=4*hop*(1-hop)*(u<.68?1.9:u<.89?.46:.095);
            die.position.set(-Math.sin(u*tau)*.67,.90+y,-Math.sin(u*pi)*.48);
            die.quaternion.slerpQuaternions(tumble.from,tumble.end,u);
            const spin=1-(1-u)**2;
            die.rotateX(tau*spin*2); die.rotateZ(tau*spin); die.rotateY(tau*u);
            if(u===1) tumble=null;
            kit.invalidateShadow();
        }
        if(dieRing.visible) dieRing.scale.setScalar((hovered && hovered===rollButton?1.08:1)+.03*Math.sin(5*time));
        for(const plane of planes) {
            const {model,halo,badge,target}=plane;
            if(plane.trip) {
                advance(plane,t);
                kit.invalidateShadow();
            }
            if(halo.visible) {
                const hot=hovered && hovered===picking.get(target);
                halo.scale.setScalar((hot?1.16:1)+.045*Math.sin(time*5));
                if(!plane.trip) model.scale.setScalar(plane.size*(hot?1.18:1));
            }
            if(badge.visible) badge.quaternion.copy(kit.camera.quaternion);
            model.children[1].rotation.z=time*(plane.trip || halo.visible?27:3.5);
        }
        if(preview) {
            escort.rotation.set(.07,-2.33,.36+.11*Math.sin(time*.62),'YXZ');
            escort.position.y=1.34+.24*Math.sin(time*.84);
            escort.position.x=.56+.62*Math.sin(time*.51);
            escort.children[1].rotation.z=time*24;
        }
        for(const {basket,x,y} of balloons) {
            basket.position.y=y+.34*Math.sin(time*.56+x);
            basket.position.x=x+.65*Math.sin(time*.19+y);
            basket.rotation.z=.058*Math.sin(time*.55+x);
            basket.rotation.y=.11*time;
        }
        clouds.rotation.y=.004*time;
    }

    function view(aspect,setup,top) {
        if(setup) {
            const wide=aspect>1;
            const distance=wide?Math.max(23.5,40.5/aspect):18/aspect;
            const x=wide?-Math.min(5.7,2.76*aspect):0;
            const y=wide ? .44 : -distance*.113;
            return {eye:[x+.19*distance,y+distance*.46,1+distance*.87],target:[x,y,1],fov:40};
        }
        const tight=root.clientHeight<550;
        const d=Math.max(top?30.5:27.8, (top?26.5:27.5)/aspect+(top?0:3.8))*(tight?1.115:1);
        const z=top ? .18 : 36/d;
        return {eye:[0,top?d:d*.842,z+(top?.02:d*.54)],target:[0,.15,z],fov:35};
    }
    return {view,update,frame,pick,hover};
}
