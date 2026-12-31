function createWindow(THREE) {
    const group = new THREE.Group();
    // Local +Z faces into the study, local X runs along the wall towards world -Z.
    group.position.set(-20, 0, -9);
    group.rotation.y = Math.PI / 2;
    const { sin, cos, PI, sqrt } = Math;
    const tau = 2 * PI;
    const vector = (x, y, z) => new THREE.Vector3(x, y, z);
    let seed = 1438;
    function random() {
        seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
        return seed / 4294967296;
    }

    const pixels = new Uint8Array(256 * 256 * 4);
    for (let i = 0; i < pixels.length; i += 4) {
        const x = i % 1024 * tau / 1024, y = Math.floor(i / 1024) * tau / 256;
        const wave = sin(8*x + 4*cos(3*y) + sin(17*y)) + .6*sin(7*y - 12*x + 5*sin(y));
        const value = 194 + 17 * wave + 54 * random();
        pixels[i] = pixels[i+1] = pixels[i+2] = value;
        pixels[i+3] = 255;
    }
    const grain = new THREE.DataTexture(pixels, 256, 256);
    grain.wrapS = grain.wrapT = THREE.RepeatWrapping;
    grain.generateMipmaps = true;
    grain.minFilter = THREE.LinearMipmapLinearFilter;
    grain.magFilter = THREE.LinearFilter;
    grain.needsUpdate = true;

    const stone = new THREE.MeshStandardMaterial({ vertexColors:true, map:grain, bumpMap:grain, bumpScale:.044, roughness:.87 });
    const brass = new THREE.MeshStandardMaterial({ vertexColors:true, metalness:.74, roughness:.32 });
    const iron = new THREE.MeshStandardMaterial({ color:0x211d20, metalness:.64, roughness:.49 });
    const glass = new THREE.MeshBasicMaterial({ vertexColors:true, map:grain });
    const velvet = new THREE.MeshPhysicalMaterial({
        vertexColors:true, roughness:.91, sheen:.7, sheenColor:0xac4435, sheenRoughness:.78
    });
    const limestone = 0xcab38c, light = 0xe9d3ac, shade = 0x856d52, gold = 0xe4ac53, bronze = 0x986337;
    const ivory = 0xfff1c7, honey = 0xffa52d, saffron = 0xffce53, blue = 0x214ba2, azure = 0x338dd9, ruby = 0xbd3327;
    const batches = new Map();
    function add(material, geometry, tint = 0xffffff, intensity = 1) {
        if (!batches.has(material)) batches.set(material, { positions:[], normals:[], colors:[], uv:[], indices:[] });
        const batch = batches.get(material);
        const offset = batch.positions.length / 3;
        const { position, normal, color } = geometry.attributes;
        const base = new THREE.Color(tint).multiplyScalar(intensity);
        for (let i = 0; i < position.count; i++) {
            const x = position.getX(i), y = position.getY(i), z = position.getZ(i);
            batch.positions.push(x,y,z);
            batch.normals.push(normal.getX(i),normal.getY(i),normal.getZ(i));
            if (material !== iron) {
                const k = color ? color.getX(i) : 1;
                batch.colors.push(base.r*k,base.g*k,base.b*k);
            }
            if (material === glass || material === stone) batch.uv.push(.48*x+.28*z,.48*y+.21*z);
        }
        if (geometry.index) {
            for (const index of geometry.index.array) batch.indices.push(index+offset);
        } else {
            for (let i = 0; i < position.count; i++) batch.indices.push(i+offset);
        }
    }

    function block(material, color, x,y,z,w,h,d) {
        add(material,new THREE.BoxGeometry(w,h,d).translate(x,y,z),color);
    }
    function rod(material,color,a,b,radius,segments=8) {
        const direction = b.clone().sub(a);
        const g = new THREE.CylinderGeometry(radius,radius,direction.length(),segments);
        g.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(vector(0,1,0),direction.normalize()));
        add(material,g.translate((a.x+b.x)/2,(a.y+b.y)/2,(a.z+b.z)/2),color);
    }
    function cord(material,color,points,radius) {
        const curve = new THREE.CatmullRomCurve3(points);
        add(material,new THREE.TubeGeometry(curve,points.length*(radius<.04?1:2),radius,6),color);
    }
    function ring(material,color,x,y,z,r,t,n=48) {
        add(material,new THREE.TorusGeometry(r,t,6,Math.min(n,r>.9?48:24)).translate(x,y,z),color);
    }
    function knop(material,color,x,y,z,r) {
        add(material,new THREE.SphereGeometry(r,r<.09?7:12,r<.09?4:7).translate(x,y,z),color);
    }
    function relief(material,color,points,z,depth,bevel=0) {
        const shape = new THREE.Shape(points.map(([x,y]) => new THREE.Vector2(x,y)));
        const g = new THREE.ExtrudeGeometry(shape,{
            depth, bevelEnabled:bevel>0, bevelSize:bevel, bevelThickness:bevel, bevelSegments:1
        });
        add(material,g.translate(0,0,z),color,material===glass ? 1.65+random()*.63 : 1);
    }
    function pane(color,points,z=-.15) {
        relief(glass,color,points,z,.055);
    }
    function disk(color,x,y,z,r) {
        add(glass,new THREE.CylinderGeometry(r,r,.06,48).rotateX(PI/2).translate(x,y,z),color,1.95);
    }
    function diamond(color,x,y,w,h,z) {
        pane(color,[[x-w,y],[x,y+h],[x+w,y],[x,y-h]],z);
    }
    function turned(material,color,x,z,profile) {
        add(material,new THREE.LatheGeometry(profile.map(([r,y]) => new THREE.Vector2(r,y)),16).translate(x,0,z),color);
    }

    // Two circular arcs per ogive. Individual wedge stones follow the same centres as the mouldings.
    function arch(cx, spring, half, rise) {
        const radius = (half*half+rise*rise)/(2*half);
        const sweep = Math.asin(rise/radius);
        return (side,t,offset=0) => [cx+side*(half-radius+(radius+offset)*cos(t*sweep)),spring+(radius+offset)*sin(t*sweep)];
    }
    function rib(point,side,offset,z,r,material,color) {
        const path = Array.from({ length:17 },(_,i) => vector(...point(side,i/16,offset),z));
        cord(material,color,path,r);
    }
    const outside = arch(0,9.05,5.49,9.18);
    const sides = [-1,1];
    for (const side of sides) {
        const arc = Array.from({length:33},(_,i) => outside(side,i/32));
        relief(stone,shade,[...arc,[0,19.04],[side*6.02,19.04],[side*6.02,9.05]],-.48,.55);
        relief(stone,limestone,[[side*5.49,-5],[side*6.02,-5],[side*6.02,9.05],[side*5.49,9.05]],-.48,.56);
        for (let i=0;i<15;i++) {
            const a = i/15+.0016, b = (i+1)/15-.0016;
            relief(stone, i%3===1 ? limestone : light, [outside(side,a,-.04),outside(side,b,-.04),
                outside(side,b,.59),outside(side,a,.59)],.09,.34,.016);
        }
        for (const [offset,z,r,color] of [[-.08,.27,.145,light],[.09,.45,.08,shade],[.23,.474,.105,limestone],[.54,.398,.146,light]]) {
            rib(outside,side,offset,z,r,stone,color);
            rod(stone,color,vector(side*(5.49+offset),-4.63,z),vector(side*(5.49+offset),9.05,z),r,14);
        }
        for (let i=0;i<8;i++) block(stone,i%2?limestone:light,side*5.82,-3.9+i*1.71,.204,.71,1.69,.35);
        for (const x of [side*5.51,side*5.96]) {
            turned(stone,light,x,.49,[[.27,-4.76],[.31,-4.38],[.24,-4.22],[.14,-4.09],[.14,8.14],
                [.25,8.26],[.195,8.34],[.32,8.78],[.35,8.94],[.33,9.05]]);
            for (const y of [-4.12,8.25,8.89]) {
                add(brass,new THREE.TorusGeometry(y<0?.18:y<8.3?.245:.344,.034,6,16).rotateX(PI/2).translate(x,y,.49),bronze);
            }
        }
        for (let i=0;i<8;i++) {
            const a = (i+.46)/8;
            const [x,y] = outside(side,a,.249);
            knop(brass,gold,x,y,.573,.074);
        }
    }
    for (const [y,w,h,d,c] of [[-5.51,12.05,.23,.97,shade],[-5.29,12.59,.22,1.37,limestone],
        [-5.056,12.91,.28,1.69,light],[-4.839,12.63,.154,1.46,limestone]]) {
        block(stone,c,0,y,.3,w,h,d);
    }
    relief(stone,light,[[-.28,18.72],[0,17.92],[.28,18.72],[.39,19.04],[-.39,19.04]],.25,.43,.045);

    // Recessed, rolled glass with lead came, under a separate load-bearing iron grille.
    const opening = [[-5.49,-4.8],[5.49,-4.8]];
    for (let i=0;i<=32;i++) opening.push(outside(1,i/32));
    for (let i=31;i>=0;i--) opening.push(outside(-1,i/32));
    pane(ivory,opening,-.29);

    function wheel(cx,cy,r,count) {
        const p = (angle,distance) => [cx+r*distance*cos(angle), cy+r*distance*sin(angle)];
        disk(blue,cx,cy,-.075,r);
        ring(stone,light,cx,cy,.13,r,.055*r);
        ring(brass,bronze,cx,cy,.212,r*.946,r*.018);
        ring(iron,0,cx,cy,.025,r*.813,r*.022);
        for (let i=0;i<count;i++) {
            const a = i*tau/count, half = PI/count;
            for (const step of [-.5,.5]) {
                const b = a+step*half;
                pane((i+step+.5)%2?honey:ivory,[p(b-.46*half,.835),p(b+.46*half,.835),
                    p(b+.46*half,.933),p(b-.46*half,.933)],-.036);
            }
            const petal = [p(a,.163),p(a-.81*half,.486),p(a-.83*half,.64),
                p(a-.55*half,.735),p(a,.789),p(a+.55*half,.735),p(a+.83*half,.64),p(a+.81*half,.486)];
            pane(i%2?ivory:saffron,petal,-.028);
            pane(i%2?honey:azure,[p(a,.294),p(a-.51*half,.583),p(a,.733),p(a+.51*half,.583)],.036);
            pane(ivory,[p(a,.386),p(a-.25*half,.58),p(a,.672),p(a+.25*half,.58)],.095);
            const edge = petal.map(([x,y]) => vector(x,y,.057));
            cord(iron,0,[...edge,edge[0]],.014*r);
            const [x,y] = p(a+half,.695);
            knop(brass,gold,x,y,.034,.039*r);
            if (i%2===0) {
                rod(iron,0,vector(...p(a+half,.16),.19),vector(...p(a+half,.962),.19),.018*r);
            }
        }
        disk(ruby,cx,cy,.177,r*.193);
        ring(brass,gold,cx,cy,.22,.202*r,.029*r);
        for (let i=0;i<8;i++) {
            const a=i*tau/8;
            pane(ivory,[p(a-.34,.048),p(a,.167),p(a+.34,.048)],.216);
        }
        knop(brass,gold,cx,cy,.247,r*.064);
    }
    wheel(0,13.42,3.02,12);
    wheel(0,17.224,.59,6);
    for (const side of sides) {
        // Foiled spandrels between the three smaller arches and the rose.
        for (const [cx,cy,w,h,angle] of [[1.93,10.15,.527,.647,-.43],[3.62,13.1,.38,.79,.18],
            [1.24,16.788,.31,.54,.89],[4.943,9.813,.222,.483,.28]]) {
            const point = (u,v) => [side*(cx+w*u*cos(angle)-h*v*sin(angle)),cy+w*u*sin(angle)+h*v*cos(angle)];
            const leaf = [point(0,1),point(.506,.536),point(1,.071),point(.71,-.631),point(0,-1),
                point(-.71,-.631),point(-1,.071),point(-.506,.536)];
            pane(blue,leaf,-.183);
            pane(honey,[point(0,.8),point(.62,-.128),point(0,-.782),point(-.62,-.128)],-.105);
            const border = leaf.map(([x,y])=>vector(x,y,-.041));
            cord(iron,0,[...border,border[0]],.033);
            knop(brass,gold,...point(0,0),-.026,.097);
        }
        wheel(3.99*side,11.19,.992,8);
        const x = side*1.79;
        block(stone,limestone,x,1.31,.101,.267,12.17,.595);
        rod(stone,light,vector(x,-4.74,.439),vector(x,7.37,.439),.102,12);
        turned(stone,light,x,.236,[[.252,-4.78],[.23,-4.54],[.15,-4.31],[.15,6.93],
            [.21,7.01],[.17,7.09],[.27,7.28],[.265,7.38]]);
    }

    function heraldry(cx,cy) {
        disk(blue,cx,cy,.017,1.256);
        ring(iron,0,cx,cy,.114,1.255,.048);
        ring(brass,gold,cx,cy,.093,1.15,.036);
        for (let i=0;i<16;i++) {
            const a = i*tau/16;
            diamond(i%2?ivory:saffron,cx+.996*cos(a),cy+.996*sin(a),.075,.075,.058);
        }
        const motif = [[0,.93],[.207,.574],[.088,.105],[.243,.347],[.463,.464],[.667,.375],
            [.736,.122],[.593,-.084],[.524,.113],[.385,.118],[.197,-.146],
            [.379,-.381],[.233,-.417],[.106,-.344],[.153,-.607],[0,-.827]];
        const fleur = motif.concat(motif.slice(1,-1).reverse().map(([x,y])=>[-x,y]));
        pane(saffron,fleur.map(([x,y])=>[cx+x,cy+y]),.065);
        block(brass,gold,cx,cy-.195,.155,.686,.116,.082);
        diamond(ruby,cx,cy-.195,.126,.116,.205);
    }
    for (const cx of [-3.58,0,3.58]) {
        const top = arch(cx,7.33,1.789,2.934);
        const outline = [[cx-1.765,-4.76],[cx+1.765,-4.76]];
        for (let i=0;i<=24;i++) outline.push(top(1,i/24));
        for (let i=23;i>=0;i--) outline.push(top(-1,i/24));
        pane(blue,outline,-.215);
        for (const side of sides) {
            rib(top,side,0,.227,.156,stone,light);
            rib(top,side,-.195,.104,.049,brass,bronze);
            const x = cx + side*1.435;
            rod(iron,0,vector(cx+side*1.283,-4.75,.021),vector(cx+side*1.283,7.36,.021),.041);
            for (let j=0;j<15;j++) {
                const y=-4.331+.791*j;
                diamond(j%2?honey:ivory,x,y,.129,.369,-.129);
            }
        }
        for (let j=0;j<7;j++) {
            const y = -3.88+j*1.604;
            for (const x of [cx-.619,cx+.619]) {
                diamond(j%2?ivory:saffron,x,y,.605,.784,-.135);
                diamond(j%2?azure:blue,x,y,.234,.354,-.078);
                diamond(ivory,x,y,.136,.219,-.018);
            }
            diamond(j%2?honey:ivory,cx,y+.801,.601,.782,-.135);
            diamond(blue,cx,y+.801,.265,.337,-.074);
            diamond(saffron,cx,y+.801,.131,.204,-.013);
            for (const side of sides) {
                const x = cx+side*1.237;
                for (const dy of [-.802,.802]) rod(iron,0,vector(cx,y,.006),vector(x,y+dy,.006),.03,6);
            }
        }
        wheel(cx,8.368,1.077,8);
        heraldry(cx,cx===0?3.34:1.736);
        for (let j=0;j<8;j++) {
            const y = -4.682 + 1.604*j;
            block(iron,0,cx,y,.292,3.412,.078,.116);
            for (const side of sides) knop(brass,bronze,cx+side*.619,y,.374,.071);
        }
        block(iron,0,cx,7.32,.292,3.412,.081,.116);
        for (const side of sides) {
            block(iron,0,cx+side*.619,1.328,.326,.065,12.016,.105);
            knop(brass,gold,cx+side*.619,7.32,.36,.085);
        }
    }

    // The gathered drapes use the same curved surface for velvet, woven borders and piping.
    rod(brass,bronze,vector(-8.88,19.72,1.38),vector(8.88,19.72,1.38),.133,16);
    const pleat = (u,v) => tau*(6*u+.11*sin(PI*u)*sin(tau*v)+.09*sin(v*11+5*u));
    function drape(side,u,v,offset=0) {
        const y = 19.54-30*v;
        const height = (y-1.1)/18.44;
        const above = Math.max(0,height), below = Math.max(0,-height);
        const breadth = 1.01 + 4.92*above**2 + 3.11*below**.72;
        const edge = 6.542 - 4.06*above**2.18 - 1.77*below**.82;
        const phase = pleat(u,v);
        const amplitude = .075+.284*(1-Math.exp(-7*Math.abs(height)));
        const fold = cos(phase)+.21*sin(2*phase);
        const gather = Math.min(1,v*12);
        const depth = 1.38 + .36*sin(v*PI) + gather*(.14 + amplitude*fold + .15*sin(PI*u) + .18*below);
        const hem = v**13 * (.20*cos(phase)-.097*sin(3*PI*u));
        return vector(side*(edge+u*breadth),y+hem,depth+offset);
    }
    function weave(side,u0,u1,v0,v1,n,m,offset,material,tint) {
        const positions=[], colors=[], indices=[];
        for (let i=0;i<=m;i++) {
            const v = v0+(v1-v0)*i/m;
            for (let j=0;j<=n;j++) {
                const u = u0+(u1-u0)*j/n;
                const point = drape(side,u,v,offset);
                positions.push(point.x,point.y,point.z);
                const tone = .64+.32*cos(pleat(u,v));
                colors.push(tone,tone,tone);
                if (i===0 || j===0) continue;
                const k = i*(n+1)+j;
                if (side===1) indices.push(k-n-2,k-1,k,k-n-2,k,k-n-1);
                else indices.push(k-n-2,k,k-1,k-n-2,k-n-1,k);
            }
        }
        const g=new THREE.BufferGeometry();
        g.setAttribute('position',new THREE.Float32BufferAttribute(positions,3));
        g.setAttribute('color',new THREE.Float32BufferAttribute(colors,3));
        g.setIndex(indices);
        g.computeVertexNormals();
        add(material,g,tint);
    }
    for (const side of sides) {
        const x=side*7.045;
        knop(brass,gold,side*8.92,19.72,1.38,.288);
        rod(brass,bronze,vector(side*7.96,19.72,.02),vector(side*7.96,19.72,1.38),.115);
        for (let i=0;i<=6;i++) {
            const point = drape(side,i/6,0);
            add(brass,new THREE.TorusGeometry(.241,.049,6,16).rotateY(PI/2).translate(point.x,19.72,1.38),gold);
        }
        weave(side,0,1,0,1,84,48,0,velvet,0x8e1427);
        weave(side,.011,.04,0,1,4,48,.032,brass,gold);
        weave(side,.052,.06,0,1,2,48,.033,brass,gold);
        weave(side,0,1,.972,.984,84,2,.024,brass,gold);
        weave(side,0,1,.991,.997,84,2,.027,brass,gold);
        for (const u of [0,1]) {
            const edge = Array.from({length:49},(_,j) => drape(side,u,j/48));
            cord(velvet,0x661126,edge,.095);
            cord(brass,gold,edge.map(p=>vector(p.x,p.y,p.z+.092)),.043);
        }
        cord(brass,gold,Array.from({length:49},(_,j)=>drape(side,.066,j/48,.043)),.024);
        for (let j=0;j<3;j++) {
            const points=[];
            for (let i=0;i<=24;i++) {
                const a=tau*i/24;
                points.push(vector(x+.586*cos(a),1.214-.145*j-.114*sin(a)+.07*cos(a),1.917+.39*sin(a)));
            }
            cord(brass,j===1?bronze:gold,points,.083);
        }
        for (const j of [0,1]) {
            const tx=x-side*(.61+.32*j),ty=-.37-.648*j;
            cord(brass,gold,[vector(x,1.03,2.32),vector(tx,.842,2.57),vector(tx,ty+.2,2.49)],.055);
            knop(brass,bronze,tx,ty+.123,2.49,.14);
            turned(brass,gold,tx,2.49,[[.188,ty-.27],[.22,ty-.18],[.16,ty-.025],[.06,ty+.069]]);
            for (let i=0;i<13;i++) {
                const a=tau*i/13;
                rod(brass,i%3?gold:bronze,vector(tx+.134*cos(a),ty-.208,2.49+.134*sin(a)),
                    vector(tx+.252*cos(a),ty-1.013+.07*cos(i*5),2.49+.252*sin(a)),.054,5);
            }
        }
    }

    velvet.side = THREE.DoubleSide;
    for (const [material,batch] of batches) {
        const g = new THREE.BufferGeometry();
        g.setAttribute('position',new THREE.Float32BufferAttribute(batch.positions,3));
        g.setAttribute('normal',new THREE.Float32BufferAttribute(batch.normals,3));
        if (batch.colors.length) g.setAttribute('color',new THREE.Float32BufferAttribute(batch.colors,3));
        if (batch.uv.length) g.setAttribute('uv',new THREE.Float32BufferAttribute(batch.uv,2));
        g.setIndex(batch.indices);
        const mesh = new THREE.Mesh(g,material);
        mesh.castShadow = mesh.receiveShadow = material !== glass;
        group.add(mesh);
    }
    return group;
}
