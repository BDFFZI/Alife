function createWorld(THREE, scene, root, kit) {
    const T = THREE, pi = Math.PI, tau = 2 * pi;
    const { texture } = kit;
    const seats = [[-1,-1], [1,-1], [1,1], [-1,1]];
    let seed = 271828;
    const random = () => (seed = seed * 16807 % 2147483647) / 2147483647;
    const finish = (color, roughness, metalness = 0, options = {}) =>
        new T.MeshStandardMaterial({ color, roughness, metalness, ...options });
    const lit = color => new T.MeshBasicMaterial({ color, toneMapped: false });
    const gold = finish(0xe1ad61, .26, .73);
    const bronze = finish(0x754128, .29, .63);
    const enamel = finish(0x151521, .21, .33);
    const light = lit(0xffd791);
    const glass = finish(0x9bdfff, .08, .43, { transparent: true, opacity: .24, depthWrite: false, side: T.DoubleSide });
    const furniture = new T.Group();
    scene.add(furniture);

    function mesh(parent, geometry, material, x = 0, y = 0, z = 0, shadow = false) {
        const part = new T.Mesh(geometry, material);
        part.position.set(x, y, z);
        part.castShadow = part.receiveShadow = shadow;
        parent.add(part);
        return part;
    }
    const block = new T.BoxGeometry();
    function box(parent, material, x, y, z, width, height, depth) {
        const part = mesh(parent, block, material, x, y, z);
        part.scale.set(width, height, depth);
        return part;
    }
    function disc(parent, material, x, y, z, radius, height, segments = 40) {
        return mesh(parent, new T.CylinderGeometry(radius, radius, height, segments), material, x, y, z, true);
    }
    function turned(parent, material, x, y, z, profile, segments = 36) {
        const points = profile.map(([r,h]) => new T.Vector2(r,h));
        return mesh(parent, new T.LatheGeometry(points, segments), material, x,y,z, !material.transparent);
    }
    function round(ctx,x,y,w,h,r) {
        ctx.beginPath();
        ctx.roundRect(x,y,w,h,r);
        ctx.stroke();
    }
    function text(ctx, value, font, color, x, y, width) {
        ctx.font = font;
        ctx.fillStyle = color;
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        ctx.fillText(value, x, y, width);
    }
    function rosette(ctx,x,y,radius) {
        ctx.save();
        ctx.translate(x,y);
        for (let i=0;i<24;i++) {
            ctx.rotate(tau/24);
            ctx.beginPath();
            ctx.moveTo(0,-radius*.32);
            ctx.lineTo(radius*.105,-radius*.6);
            ctx.lineTo(0,-radius*(i%2 ? .79 : 1));
            ctx.lineTo(-radius*.105,-radius*.6);
            ctx.closePath();
            ctx.stroke();
        }
        ctx.restore();
    }

    function makeTable() {
        const walnut = texture(1024,192,(ctx,w,h) => {
            ctx.fillStyle = '#763619';
            ctx.fillRect(0,0,w,h);
            for (let i=0;i<650;i++) {
                ctx.strokeStyle = random()>.52 ? '#240b09' : '#ffad62';
                ctx.globalAlpha = random()*.34;
                ctx.lineWidth = .3+random()*1.4;
                const y = random()*h;
                ctx.beginPath();
                for (let x=0;x<=w;x+=4) {
                    const a = x*tau/w;
                    ctx.lineTo(x, y+6*Math.sin(a*2+y*.07)+3*Math.sin(a*5+y*.09)+random());
                }
                ctx.stroke();
            }
        });
        walnut.wrapS = T.RepeatWrapping;
        walnut.repeat.x = 6;
        const wood = finish(0xffffff,.29,.08,{ map:walnut });
        const leather = texture(512,128,(ctx,w,h)=>{
            ctx.fillStyle = '#271722';
            ctx.fillRect(0,0,w,h);
            for (let i=0;i<28000;i++) {
                ctx.fillStyle = i%2 ? '#794a3a4a' : '#0d020c88';
                ctx.fillRect(random()*w,random()*h,2,1.4);
            }
            ctx.lineWidth = 2;
            ctx.setLineDash([7,4]);
            ctx.strokeStyle = '#ce9c61';
            ctx.strokeRect(0,29,w,h-58);
        });
        leather.wrapS = T.RepeatWrapping;
        leather.repeat.x = 12;
        const leatherTrim = finish(0xffffff,.47,.02,{ map:leather,bumpMap:leather,bumpScale:.018 });
        const felt = texture(2048,1024,(ctx,w,h)=>{
            ctx.translate(w/2,h/2);
            ctx.scale(w/12,h/6.8);
            const grad = ctx.createRadialGradient(0,0,0,0,0,3.45);
            grad.addColorStop(0,'#127669');
            grad.addColorStop(.69,'#06584f');
            grad.addColorStop(.94,'#003b3c');
            grad.addColorStop(1,'#001e25');
            ctx.save();
            ctx.scale(1.8,1);
            ctx.fillStyle = grad;
            ctx.fillRect(-4,-4,8,8);
            ctx.restore();
            ctx.strokeStyle = '#f8cc79a6';
            ctx.lineWidth = .013;
            for (const edge of [.14,.2]) {
                ctx.beginPath();
                ctx.ellipse(0,0,6-edge,3.4-edge,0,0,tau);
                ctx.stroke();
            }
            for (let i=-2;i<=2;i++) {
                const x = i*1.22;
                ctx.strokeStyle = '#f8d68168';
                round(ctx,x-.57,-.82,1.14,1.64,.088);
                ctx.strokeStyle = '#e3ba6959';
                rosette(ctx,x,0,.36);
                ctx.save();
                ctx.scale(.01,.01);
                text(ctx,'♠','23px Georgia','#f3d07d90',100*x,0,22);
                ctx.restore();
            }
            ctx.scale(.01,.01);
            text(ctx,'T E X A S   H O L D ’ E M','bold 17px Georgia','#ffd986be',0,109,275);
            text(ctx,'5     ◆     10','bold 14px Georgia','#ffde9ca0',0,138,105);
            ctx.strokeStyle = '#f8c57570';
            rosette(ctx,0,221,52);
            text(ctx,'♠','32px Georgia','#e9c07c',0,221,32);
            for (const side of [-1,1]) {
                ctx.save();
                ctx.scale(side,1);
                for (let i=0;i<4;i++) {
                    ctx.beginPath();
                    ctx.moveTo(332+i*8,-75);
                    ctx.lineTo(396+i*8,0);
                    ctx.lineTo(332+i*8,75);
                    ctx.stroke();
                }
                ctx.restore();
            }
            const pixels = ctx.getImageData(0,0,w,h);
            for (let i=0;i<pixels.data.length;i+=4) {
                const grain = random()*22-11;
                for(let k=0;k<3;k++) pixels.data[i+k]+=grain;
            }
            ctx.putImageData(pixels,0,0);
        });
        const cloth = finish(0xffffff,.91,0,{ map:felt, bumpMap:felt,bumpScale:.012 });
        const top = disc(furniture,cloth,0,-.06,0,1,.12,128);
        top.scale.set(6,1,3.4);
        const {position,uv} = top.geometry.attributes;
        for (let i=0;i<position.count;i++)
            uv.setXY(i,.5+.5*position.getX(i),.5-.5*position.getZ(i));
        // Sweep each rail section around the same oval, preserving its thickness.
        function rail(material, profile) {
            const band = turned(furniture, material, 0,0,0,profile,128);
            const {position,uv} = band.geometry.attributes;
            for(let i=0;i<position.count;i++){
                const a = tau*uv.getX(i);
                position.setXYZ(i, position.getX(i)+6*Math.sin(a),position.getY(i),position.getZ(i)+3.4*Math.cos(a));
            }
            band.geometry.computeVertexNormals();
        }
        rail(wood,[[.64,-.66],[.78,-.58],[.82,-.18],[.82,.055],[.78,.095],[.35,.095],[.33,-.15]]);
        rail(gold,[[.78,-.58],[.81,-.56],[.81,-.49],[.79,-.48]]);
        rail(gold,[[.815,-.04],[.84,0],[.84,.065],[.805,.1],[.765,.1],[.75,.09]]);
        rail(bronze,[[.45,.085],[.45,.13],[.415,.14],[.38,.1]]);
        rail(leatherTrim,[[.42,.085],[.425,.19],[.374,.261],[.31,.285],[.16,.285],[.08,.26],[.025,.2],[.02,.08]]);
        rail(gold,[[.064,.065],[.045,.135],[.015,.15],[-.018,.11],[-.018,-.06]]);
        rail(light,[[.817,-.18],[.825,-.16],[.825,-.142],[.817,-.136]]);
        for (let i=0;i<32;i++) {
            const a = tau*i/32;
            box(furniture,gold,6.6*Math.sin(a),.098,4*Math.cos(a),.115,.009,.115).rotation.y=a+pi/4;
        }
        disc(furniture,enamel,0,-.47,0,1,.4,96).scale.set(6.67,1,4.07);
        for (const x of [-3,3]) {
            turned(furniture,wood,x,-3.2,0,[[1.18,0],[1.12,.12],[.67,.34],[.44,.7],[.41,1.6],[.62,2.24],[1.16,2.55]]);
            for(const [y,r] of [[-3.06,1.16],[-2.58,.52],[-1.14,.6]]) disc(furniture,gold,x,y,0,r,.09);
        }
    }
    makeTable();

    const ranks = ['2','3','4','5','6','7','8','9','10','J','Q','K','A'];
    const suits = '♠♥♣♦';
    const faces = texture(8*224,7*312,ctx => {
        for (let i=0;i<=52;i++) {
            ctx.save();
            ctx.translate(i%8*224+112, Math.floor(i/8)*312+156);
            ctx.fillStyle = '#fff9e9';
            ctx.fillRect(-112,-156,224,312);
            ctx.lineWidth = 2;
            if (i===52) {
                ctx.fillStyle='#66102b';
                ctx.fillRect(-98,-142,196,284);
                ctx.strokeStyle='#efa54780';
                ctx.save();
                ctx.beginPath();
                ctx.rect(-98,-142,196,284);
                ctx.clip();
                for(let j=-240;j<=240;j+=15) {
                    ctx.beginPath();
                    ctx.moveTo(j-142,-142);
                    ctx.lineTo(j+142,142);
                    ctx.moveTo(j-142,142);
                    ctx.lineTo(j+142,-142);
                    ctx.stroke();
                }
                ctx.restore();
                ctx.strokeStyle='#ffce71';
                round(ctx,-92,-136,184,272,5);
                round(ctx,-86,-130,172,260,30);
                ctx.beginPath();
                ctx.arc(0,0,75,0,tau);
                ctx.fill();
                ctx.stroke();
                rosette(ctx,0,0,71);
                text(ctx,'♠','58px Georgia','#ffdb81',0,0,47);
                for(const sign of [-1,1]) rosette(ctx,0,sign*103,23);
            } else {
                const rank = ranks[i%13], suit = suits[Math.floor(i/13)];
                const ink = suit==='♥'||suit==='♦' ? '#c20e2c' : '#07142e';
                for(let j=0;j<2;j++) {
                    text(ctx,rank,'bold 74px Arial',ink,-70,-101,rank==='10' ? 65 : 53);
                    text(ctx,suit,'58px Georgia',ink,-70,-49,47);
                    ctx.rotate(pi);
                }
                ctx.strokeStyle = '#d1a557';
                if ('JQK'.includes(rank)) {
                    for(let j=0;j<2;j++) {
                        ctx.beginPath();
                        ctx.moveTo(-38,-62);
                        ctx.lineTo(-44,-103);
                        ctx.lineTo(-20,-83);
                        ctx.lineTo(0, rank==='K' ? -122 : -105);
                        ctx.lineTo(20,-83);
                        ctx.lineTo(44,-103);
                        ctx.lineTo(38,-62);
                        ctx.closePath();
                        ctx.fillStyle = '#d49c3a';
                        ctx.fill();
                        ctx.fillStyle = ink;
                        ctx.fillRect(-37,-59,74,6);
                        ctx.rotate(pi);
                    }
                } else if (rank==='A') rosette(ctx,0,0,102);
                text(ctx,suit,rank==='A' ? '145px Georgia' : '115px Georgia',ink,0,0,97);
            }
            ctx.restore();
        }
    });
    const cardStock = finish(0xffffff,.64,0,{ map:faces });
    const outline = new T.Shape();
    outline.moveTo(-.425,-.706);
    for(const sign of [1,-1]) {
        outline.lineTo(.425*sign,-.706*sign);
        outline.quadraticCurveTo(.5*sign,-.706*sign,.5*sign,-.631*sign);
        outline.lineTo(.5*sign,.631*sign);
        outline.quadraticCurveTo(.5*sign,.706*sign,.425*sign,.706*sign);
    }
    const cardShape = new T.ExtrudeGeometry(outline, { depth:.018,bevelThickness:.004,bevelSize:.004,bevelSegments:1,curveSegments:4 });
    cardShape.translate(0,0,-.009);
    cardShape.rotateX(-pi/2);
    const cards = Array.from({length:13}, () => mesh(scene,cardShape.clone(),cardStock,0,0,0,true));
    // Hidden hands use the back tile on both sides, including while the previous deal is in motion.
    function printCard(card, face) {
        const front = face ? 13*suits.indexOf(face[0])+ranks.indexOf(face.slice(1)) : 52;
        const { uv, position } = card.geometry.attributes;
        for(let i=0;i<uv.count;i++) {
            const tile = position.getY(i)>0 ? front : 52;
            uv.setXY(i, (tile%8+.5+position.getX(i)*.96)/8,
                1-(Math.floor(tile/8)+.5+position.getZ(i)*.68)/7);
        }
        uv.needsUpdate = true;
    }

    const chipValues = [100,25,5,1];
    const chips = chipValues.map((value,index) => {
        const map = texture(256,320,ctx=>{
            const paint = ['#20223b','#0a83b4','#c81439','#f2a21e'][index];
            ctx.fillStyle = paint;
            ctx.fillRect(0,0,256,320);
            ctx.fillStyle='#fffae2';
            for(let i=0;i<8;i++) ctx.fillRect(i*32+10,256,12,64);
            ctx.translate(128,128);
            for(let i=0;i<8;i++) {
                ctx.rotate(tau/8);
                ctx.fillRect(-17,-128,34,31);
                ctx.fillRect(-4,-94,8,9);
            }
            for(const radius of [83,75,56]) {
                ctx.strokeStyle = radius===75 ? '#ffe292' : '#fff4ce';
                ctx.lineWidth = radius===75 ? 6 : 3;
                ctx.beginPath();
                ctx.arc(0,0,radius,0,tau);
                ctx.stroke();
            }
            text(ctx,value,'bold 54px Georgia','#fffbea',0,1,99);
        });
        const g = new T.CylinderGeometry(.218,.218,.064,32);
        const { uv,normal,position } = g.attributes;
        for(let i=0;i<uv.count;i++) {
            if(normal.getY(i)===0) uv.setY(i,.025+uv.getY(i)*.15);
            else uv.setXY(i,.5+position.getX(i)/.44,.6-position.getZ(i)/.55);
        }
        const stack = new T.InstancedMesh(g,finish(0xffffff,.42,.12,{map}),96);
        stack.castShadow = stack.receiveShadow = true;
        stack.frustumCulled = false;
        stack.count = 0;
        scene.add(stack);
        return stack;
    });
    const pose = new T.Object3D();
    function pile(amount,x,z,scale,angle=0,y=0) {
        // Break two hundreds into lower denominations to keep chips in play for small bets.
        const high = Math.max(0,Math.floor(amount/100)-2);
        amount -= high*100;
        const mid = Math.max(0,Math.floor(amount/25)-2);
        amount -= mid*25;
        const counts = [high,mid,Math.floor(amount/5),amount%5];
        let level=0, column=0;
        const columns = [[0,0],[-.48,0],[.48,0],[-.24,.43],[.24,.43]];
        for(let i=0;i<counts.length;i++){
            const stack = chips[i];
            if (i>0 && level>0 && counts[i]>0 && column<2) { column++; level=0; }
            for(let j=0;j<counts[i];j++) {
                if(level===13) {column++; level=0;}
                const [u,v] = columns[column];
                pose.position.set(x+scale*(u*Math.cos(angle)+v*Math.sin(angle)+.008*Math.cos(level*5)),
                    y+(.5+level)*.065*scale,z+scale*(v*Math.cos(angle)-u*Math.sin(angle)+.008*Math.sin(level*4)));
                pose.rotation.y = angle+.42*Math.sin(level*1.8);
                pose.scale.setScalar(scale);
                pose.updateMatrix();
                stack.setMatrixAt(stack.count++,pose.matrix);
                level++;
            }
        }
    }
    const bank = seats.map(([x,z])=>[3.98*x,1.48*z]);
    function stacks(state, travel, fraction) {
        for(const stack of chips) stack.count=0;
        for (let i=0;i<4;i++) {
            const [x,z] = bank[i];
            const delta = travel?.[i] || 0;
            pile(state.stack[i]-Math.max(0,delta),x,z,.92,x*z*.12);
            if(delta) {
                const p = delta>0 ? fraction : 1-fraction;
                pile(Math.abs(delta),x*p,-1.85+(z+1.85)*p,.81,1.4*p,Math.sin(pi*p)*.85);
            }
        }
        const inFlight = travel ? travel.reduce((sum,d)=>sum+Math.min(0,d),0) : 0;
        pile(state.pot+inFlight,0,-1.85,.84);
        for(const stack of chips) stack.instanceMatrix.needsUpdate=true;
    }

    const beacon = lit(0xff3468);
    function skyline() {
        scene.fog = new T.FogExp2(0x464171,.0105);
        const dusk = texture(8,512,(ctx,w,h)=>{
            const grad=ctx.createLinearGradient(0,0,0,h);
            for(const [stop,color] of [[0,'#030722'],[.36,'#0c1540'],[.46,'#363678'],[.51,'#c56987'],[.56,'#3d345d'],[1,'#031127']])
                grad.addColorStop(stop,color);
            ctx.fillStyle=grad;
            ctx.fillRect(0,0,w,h);
        });
        mesh(scene,new T.SphereGeometry(150,48,48),new T.MeshBasicMaterial({side:T.BackSide,map:dusk,fog:false,toneMapped:false}));
        const city = new T.Group();
        const windows = texture(1024,1024,(ctx,w,h)=>{
            ctx.fillStyle='#0e1737';
            ctx.fillRect(0,0,w,h);
            for(let y=0;y<h;y+=16) {
                const color = ['#ffcf97','#abd6ff','#ffe6b8','#77aaff','#ffd5cf'][Math.floor(random()*5)];
                const lightRatio = random()*.65+.08;
                for (let x=0;x<w;x+=12) {
                    ctx.fillStyle=random()<lightRatio ? color : '#374672';
                    ctx.globalAlpha=.23+random()*.77;
                    ctx.fillRect(x+1,y+1,9,10);
                    ctx.fillStyle='#030824';
                    ctx.fillRect(x+1,y+9,9,2);
                }
            }
        });
        windows.wrapS = windows.wrapT = T.RepeatWrapping;
        const facade = new T.MeshBasicMaterial({map:windows,vertexColors:true,toneMapped:false});
        const roof = lit(0x121932);
        const neons = [lit(0x4ae4ff),lit(0xff7795),lit(0xc0b1ff),light];
        function tower(x,z,w,d,base,top,angle,neon,landmark) {
            const g = new T.BoxGeometry(w,top-base,d);
            const { uv,normal } = g.attributes;
            const colors = [];
            const sx = random(), sy=random();
            for(let i=0;i<uv.count;i++) {
                const tone = normal.getY(i)!==0 ? .05 : normal.getX(i)===0 ? 1.22 : .53;
                colors.push(tone,tone,tone);
                uv.setXY(i,sx+uv.getX(i)*w*.058,sy+uv.getY(i)*(top-base)*.057);
            }
            g.setAttribute('color',new T.Float32BufferAttribute(colors,3));
            mesh(city,g,facade,x,(base+top)*.5,z).rotation.y=angle;
            box(city,roof,x,top+.11,z,w+.05,.24,d+.05).rotation.y=angle;
            if(neon) {
                box(city,neon,x,top+.25,z,w+.075,.09,d+.075).rotation.y=angle;
                for(const sign of [-1,1]) {
                    const corner = w*.495*sign;
                    box(city,neon,x+corner*Math.cos(angle)+d*.5*Math.sin(angle), top-1.8,
                        z-corner*Math.sin(angle)+d*.5*Math.cos(angle),.055,3.6,.055);
                }
            }
            if(landmark) {
                for(let j=1;j<=4;j++) {
                    const r=w*(.5-j*.082);
                    box(city,roof,x,top+j*.66,z,2*r,.68,2*r).rotation.y=angle;
                    box(city,neon,x,top+j*.66+.31,z,2*r+.03,.16,2*r+.03).rotation.y=angle;
                }
                mesh(city,new T.ConeGeometry(.19,4,8),neon,x,top+4.9,z);
                box(city,beacon,x,top+6.94,z,.12,.16,.12);
            } else box(city,roof,x,top+.44,z,w*.62,.52,d*.53).rotation.y=angle;
        }
        for(let ring=0;ring<5;ring++) {
            const r = [18,27,39,56,79][ring], n=Math.floor(tau*r/4.3);
            for(let i=0;i<n;i++) {
                const a = (i+ring*.37)*tau/n;
                const distance = r+random()*2;
                const landmark = ring===2 && i%7===0;
                const top = landmark ? 6+random()*6 : -9+ring*2.3+random()*12;
                const neon = landmark || random()<.47 ? neons[Math.floor(random()*4)] : null;
                tower(distance*Math.sin(a),distance*Math.cos(a),2.1+random()*1.5,2+random()*2,-32,top,a+.3,neon,landmark);
            }
        }
        scene.add(kit.batch(city));
    }
    skyline();

    const wall = [];
    function penthouse() {
        const marble = texture(1024,1024,(ctx,w,h)=>{
            ctx.fillStyle='#151425';
            ctx.fillRect(0,0,w,h);
            for(let i=0;i<180;i++){
                const x=random()*w,y=random()*h;
                const grad=ctx.createRadialGradient(x,y,1,x,y,115);
                grad.addColorStop(0,i%3 ? '#3e5b9626' : '#ac67822a');
                grad.addColorStop(1,'#15142500');
                ctx.fillStyle=grad;
                ctx.fillRect(x-115,y-115,230,230);
            }
            ctx.strokeStyle='#cf987c4a';
            ctx.lineWidth=1.5;
            for(let i=0;i<=w;i+=128){
                ctx.beginPath();
                ctx.moveTo(0,i);
                ctx.lineTo(w,i);
                ctx.moveTo(i,0);
                ctx.lineTo(i,h);
                ctx.stroke();
            }
        });
        disc(furniture,finish(0xffffff,.22,.27,{map:marble}),0,-3.31,0,10.15,.22,96);
        for (const r of [7.95,8.03,9.68,9.9])
            mesh(furniture,new T.TorusGeometry(r,.024,5,96),r>9.8?light:gold,0,-3.195,0).rotation.x=pi/2;
        // The camera can cross the glazing while orbiting. Only cut away the near panes.
        const pane = finish(0x809bfa,.14,.33,{transparent:true,opacity:.065,depthWrite:false});
        const frame = finish(0x161a34,.34,.52);
        const span = 20*Math.tan(pi/16);
        for (let i=0;i<16;i++) {
            const a = i*tau/16;
            const bay = new T.Group();
            bay.position.set(10*Math.sin(a),0,10*Math.cos(a));
            bay.rotation.y=a;
            box(bay,pane,0,3.35,0,span,13,.04);
            box(bay,frame,span/2,3.35,0,.12,13,.18);
            box(bay,gold,span/2,3.35,-.095,.032,13,.018);
            box(bay,frame,0,-3,0,span,.42,.42);
            box(bay,light,0,-2.77,-.12,span,.032,.073);
            if(i%4===1) {
                for(let j=-1;j<=1;j++) {
                    const x=j*.65, y=1.13+(j+1)*.65;
                    box(bay,bronze,x,(10+y)/2,-.65,.025,10-y,.025);
                    disc(bay,gold,x,y+.47,-.65,.17,.38,12);
                    disc(bay,light,x,y,-.65,.123,.85,12);
                    turned(bay,glass,x,y,-.65,[[.14,-.6],[.26,-.52],[.26,.35],[.17,.45]],16);
                }
            }
            wall.push(bay);
            scene.add(kit.batch(bay));
        }
    }
    penthouse();
    const key = new T.DirectionalLight(0xffecd4,2.55);
    key.position.set(-4,10,4);
    key.castShadow = true;
    Object.assign(key.shadow.camera,{left:-8,right:8,top:7,bottom:-7,near:.25,far:25});
    key.shadow.camera.updateProjectionMatrix();
    key.shadow.mapSize.set(1024,1024);
    key.shadow.bias = -.00016;
    key.shadow.normalBias = .008;
    const rim = new T.DirectionalLight(0x779aff,1.6);
    rim.position.set(1,3,-7);
    scene.add(key,rim,new T.HemisphereLight(0xffefd9,0xaf7481,.69));

    const orange = finish(0xff6d09,.3,.12,{emissive:0x8d1c00});
    const cherry = finish(0xbd0428,.15);
    const berry = new T.SphereGeometry(.081,14,10);
    const drink = finish(0xec2851,.16,.08,{ emissive:0x810723 });
    for(const side of [-1,1]) {
        const x=side*5.14, z=side*.12;
        disc(furniture,bronze,x,.012,z,.46,.024);
        disc(furniture,enamel,x,.029,z,.42,.02);
        turned(furniture,glass,x,.036,z,[[0,0],[.32,.01],[.32,.04],[.047,.1],[.037,.75],[.12,.82],
            [.57,1.34],[.57,1.37],[.55,1.37],[.092,.85],[0,.81]]);
        turned(furniture,drink,x,.036,z,[[.07,.85],[.449,1.26],[0,1.26]]);
        for (const [h,r] of [[.09,.3],[1.41,.57]]) mesh(furniture,new T.TorusGeometry(r,.013,6,36),gold,x,h,z).rotation.x=pi/2;
        disc(furniture,glass,x,.5,z,.042,.79,16);
        box(furniture,gold,x+.09,1.45,z,.022,.85,.022).rotation.z=.93;
        for(let j=0;j<2;j++) mesh(furniture,berry,cherry,x+.17*j,1.51-.123*j,z);
        const slice = disc(furniture,orange,x-.41,1.41,z+.21,.2,.066,24);
        slice.rotation.set(pi/2,.45,.12);
        const flesh=disc(furniture,light,x-.41,1.41,z+.21,.175,.069,24);
        flesh.rotation.copy(slice.rotation);
    }
    kit.batch(furniture);

    const marker = new T.Group();
    disc(marker,gold,0,.04,0,.252,.08);
    disc(marker,finish(0xffffff,.4,0,{map:texture(128,128,ctx=>{
        ctx.fillStyle='#fff1c1';
        ctx.fillRect(0,0,128,128);
        text(ctx,'D','bold 88px Georgia','#231424',64,69,90);
    })}),0,.078,0,.225,.015);
    marker.rotation.y=pi/2;
    scene.add(marker);
    const halo = new T.MeshBasicMaterial({color:0xffc355,transparent:true,opacity:.8,depthWrite:false});
    const turn = mesh(scene,new T.TorusGeometry(1,.018,6,64),halo);
    turn.rotation.x = -pi/2;
    turn.scale.set(1.29,.98,1);
    let state, movement;
    function read() {
        const preview = root.dataset.preview==='true';
        const hands = Array.from(root.querySelectorAll('.holdem-seat'));
        const face = el=>el.getAttribute('aria-label');
        const board = Array.from(root.querySelectorAll('.holdem-board .holdem-face'),face);
        return {
            preview,
            board: preview ? ['♣10','♦J','♠Q','♥K','♠A'] : board,
            hands: seats.map((_,i)=>hands[i] ? Array.from(hands[i].querySelectorAll('.holdem-face'),face) : []),
            folded: seats.map((_,i)=>hands[i]?.classList.contains('holdem-folded')),
            stack: seats.map((_,i)=>preview ? 900 : Number(hands[i].dataset.stack)),
            pot:preview ? 400 : Number(root.querySelector('.holdem-pot').dataset.pot),
            active:hands.findIndex(el=>el.classList.contains('holdem-current')),
            dealer:preview ? 0 : hands.findIndex(el=>el.querySelector('.holdem-dealer')),
            finished:!!root.querySelector('.holdem-finished')
        };
    }
    function update() {
        const next=read();
        const deal = !state || state.preview!==next.preview || state.finished && !next.finished;
        const animate = !kit.reduced && !!state && !next.preview;
        const delta = next.stack.map((n,i)=>n-(state?.stack[i]||0));
        if (deal || delta.some(n=>n!==0)) {
            movement = !deal && animate ? {age:0,delta:next.finished ? delta.map(n=>Math.max(n,0)) : delta} : null;
            stacks(next,movement?.delta,0);
        }
        state=next;
        const dealer=seats[next.dealer];
        marker.position.set(dealer[0]*.9,.005,dealer[1]*1.48);
        turn.visible=next.active>=0;
        if(turn.visible) {
            const [x,z]=seats[next.active];
            turn.position.set(2.2*x,.014,2.02*z);
        }
        for(let i=0;i<cards.length;i++) {
            const card=cards[i], shared=i<5, seat=(i-5)>>1, side=(i%2 ? -1:1);
            const face=shared ? next.board[i] : next.hands[seat][(i-5)%2];
            const folded=!shared && next.folded[seat];
            const old=card.userData;
            if(!deal && old.face===face && old.folded===folded) continue;
            card.visible=!shared || !!face;
            printCard(card,face);
            const [x,z]=shared ? [0,0] : seats[seat];
            const scale=shared ? 1.07 : folded ? .74 : 1;
            const delay=shared ? (i<3 ? i*.11 : 0) : (deal ? seat*.07+(side+1)*.14 : 0);
            card.scale.setScalar(scale);
            card.userData={
                x:shared ? (i-2)*1.22 : x*2.2+side*(folded ? .125 : face ? .486 : .39),
                z:shared ? 0 : z*(folded ? 2.28 : 2.02),
                yaw:shared ? 0 : -side*(folded ? .06 : .132),
                height:shared ? .024 : side<0 ? .028 : .065,
                face,folded,deal:deal||shared,
                age:animate && card.visible && (face||deal||folded) ? -delay : .55
            };
            place(card);
        }
    }
    function place(card) {
        const data=card.userData;
        const p=T.MathUtils.smoothstep(data.age,0,.55);
        const lift=Math.sin(p*pi);
        const start=data.deal ? 1-p : 0;
        card.position.set(data.x*(1-start),data.height+lift*(data.face ? .66 : .34)+start*.36,
            data.z*(1-start)-start*.96);
        card.rotation.set(0,data.yaw+start*1.3,data.face ? pi*(1-p) : 0,'YXZ');
    }
    function frame(t,dt) {
        const eye=kit.camera.position;
        for (const bay of wall) bay.visible = eye.x*bay.position.x+eye.z*bay.position.z<96;
        if(kit.reduced) return;
        beacon.color.setRGB(1,.09+.08*Math.sin(t*3),.12);
        halo.opacity=.68+.29*Math.sin(4*t);
        let moving=false;
        for (const card of cards) {
            if(!card.visible || card.userData.age>=.55) continue;
            card.userData.age+=dt;
            place(card);
            moving=true;
        }
        if(movement) {
            movement.age+=dt;
            const p=T.MathUtils.smoothstep(movement.age,state.finished ? .58 : 0, state.finished ? 1.28 : .52);
            if(p===1) movement=null;
            stacks(state,movement?.delta,p);
            moving=true;
        }
        if(moving) kit.invalidateShadow();
    }
    function view(aspect,preview,top) {
        if(preview && !top) {
            if(aspect<1) return {eye:[2.4,5.4,11.1],target:[0,-1.4,.35],fov:59};
            return {eye:[2.5,4.1,10.55],target:[-2.23,.91,0],fov:41};
        }
        const angle=top ? pi/2 : aspect<1 ? .99 : .725;
        const distance=15.5;
        const height=Math.max((top?5.64:4.5), (aspect<1 ? 5.25:7.62)/aspect);
        return {eye:[0,distance*Math.sin(angle),distance*Math.cos(angle)+.27],target:[0,0,.27],
            fov:360/pi*Math.atan(height/distance)};
    }
    function pick(raycaster) {
        const hit=raycaster.intersectObjects(cards,false).find(({object})=>object.visible && object.userData.face);
        if(hit) kit.focus(hit.object.position.toArray(),Math.min(7,5/kit.camera.aspect));
    }
    return { update,frame,view,pick };
}
