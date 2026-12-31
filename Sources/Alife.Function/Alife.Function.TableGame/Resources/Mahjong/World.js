function createWorld(THREE, scene, root, kit) {
    const T = THREE, pi = Math.PI, half = pi / 2, tau = pi * 2;
    const mobile = root.clientWidth < 780 || matchMedia('(pointer: coarse)').matches;
    let seed = 1936;
    const random = () => (seed = Math.imul(seed, 1664525) + 1013904223 >>> 0) / 4294967296;
    const font = 'KaiTi,STKaiti,"Noto Serif SC",serif';
    const finish = (color, roughness, metalness = 0, map = null) =>
        new T.MeshStandardMaterial({color, roughness, metalness, map});
    const lit = (color, map = null) => new T.MeshBasicMaterial({color, map, toneMapped: false});
    const cube = new T.BoxGeometry(), bead = new T.SphereGeometry(1, 12, 8);
    function group(parent, x = 0, y = 0, z = 0, yaw = 0) {
        const unit = new T.Group();
        unit.position.set(x, y, z);
        unit.rotation.y = yaw;
        parent.add(unit);
        return unit;
    }
    function mesh(parent, geometry, material, x, y, z) {
        const part = new T.Mesh(geometry, material);
        part.position.set(x, y, z);
        parent.add(part);
        return part;
    }
    function box(parent, mat, x, y, z, w, h, d) {
        const part = mesh(parent, cube, mat, x, y, z);
        part.scale.set(w, h, d);
        return part;
    }
    function orb(parent, mat, x, y, z, rx, ry, rz) {
        const part = mesh(parent, bead, mat, x, y, z);
        part.scale.set(rx, ry, rz);
        return part;
    }
    function drum(parent, mat, x, y, z, radius, h, segments = 32, bottom = radius) {
        return mesh(parent, new T.CylinderGeometry(radius, bottom, h, segments), mat, x, y, z);
    }
    function ring(parent, mat, x, y, z, radius, tube, vertical = false, segments = 40) {
        const part = mesh(parent, new T.TorusGeometry(radius, tube, 6, segments), mat, x, y, z);
        if (!vertical) part.rotation.x = half;
        return part;
    }
    function lathe(parent, mat, x, y, z, path, sides = 24) {
        return mesh(parent, new T.LatheGeometry(path.map(([r,h]) => new T.Vector2(r,h)), sides), mat, x,y,z);
    }
    function circle(ctx, x, y, r, color, stroke = 0) {
        ctx.beginPath();
        ctx.arc(x,y,r,0,tau);
        if (stroke) {
            ctx.strokeStyle = color;
            ctx.lineWidth = stroke;
            ctx.stroke();
        } else {
            ctx.fillStyle = color;
            ctx.fill();
        }
    }
    function text(ctx, value, x, y, size, color) {
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        ctx.font = 'bold ' + size + 'px ' + font;
        ctx.fillStyle = color;
        ctx.fillText(value,x,y);
    }

    // One atlas for all 34 faces, the concealed face and the enamel backs.
    const atlas = kit.texture(960, 1280, ctx => {
        const ink = '#10172a', red = '#bd0816', green = '#006644', blue = '#0b3481', ivory = '#fff9e5';
        const pips = [[],[],[1,7],[0,4,8],[0,2,6,8],[0,2,4,6,8],[0,2,3,5,6,8],
            [1,3,5,6,7,8,10],[0,2,3,5,6,8,9,11],[0,1,2,3,4,5,6,7,8]];
        ctx.fillStyle = ivory;
        ctx.fillRect(0,0,960,1280);
        for (let tile = 0; tile < 36; tile++) {
            ctx.save();
            ctx.translate(tile % 6 * 160, Math.floor(tile / 6) * 208);
            ctx.translate(80,104);
            if (tile < 9) {
                text(ctx,'一二三四五六七八九'[tile],0,-41,97,ink);
                text(ctx,'萬',0,47,101,red);
            } else if (tile === 9) {
                for (const [r,c] of [[62,blue],[51,ivory],[47,green],[27,ivory],[23,red],[9,ivory],[6,red]])
                    circle(ctx,0,0,r,c);
                for (let i=0;i<20;i++) {
                    ctx.rotate(tau/20);
                    circle(ctx,0,37,4.5,ivory);
                }
            } else if (tile === 18) {
                // Sparrow on a bamboo twig.
                ctx.fillStyle = red;
                ctx.fill(new Path2D('M-48 71L-48 64H-15L-7 24H2L-7 64H20L11 25H20L30 64H54V71Z M-2 -55L-43 -80L4 -73L-2 -90L25 -73Z M42 -54L68 -39L40 -35Z'));
                ctx.fillStyle = green;
                ctx.fill(new Path2D('M-62 59Q-47 -23 -8 -29C-42 -83 61 -95 47 -36Q21 -29 43 3C51 28 10 47 -20 29L-56 75Z'));
                ctx.fillStyle = blue;
                ctx.fill(new Path2D('M-59 48Q-36 -40 17 -11Q2 26 -59 48Z'));
                circle(ctx,25,-51,11,ivory);
                circle(ctx,28,-51,7,ink);
                ctx.strokeStyle=ivory;
                ctx.lineWidth=4;
                ctx.stroke(new Path2D('M-43 28L-14 -8M-28 26L0 -3M8 -28L30 -35M17 18L31 10'));
            } else if (tile < 27) {
                const n = tile % 9 + 1;
                for (const index of pips[n]) {
                    const x = (index%3-1)*(n>=7 ? 43 : 34);
                    const y = (Math.floor(index/3)-(n===8 || n===7 ? 1.5 : 1))*(n>=7 && n<=8 ? 44 : 57);
                    const color = index===4 || (n>=6 && index<3) || n===2 && index===7
                        ? red : tile>=18 ? green : n===3 && index===0 || n===6 && index>5 ? green : blue;
                    if (tile<18) {
                        const r = n<6 ? 27 : n===6 ? 24 : 19;
                        circle(ctx,x,y,r,color);
                        circle(ctx,x,y,r*.66,ivory);
                        circle(ctx,x,y,r*.48,color);
                        circle(ctx,x,y,r*.16,ivory);
                    } else {
                        ctx.save();
                        ctx.translate(x,y);
                        ctx.scale(n<7 ? 1.18 : 1,n===7 || n===8 ? .8 : 1.07);
                        ctx.fillStyle=color;
                        ctx.fill(new Path2D('M-14 -24H14V-17H10V-4H14V4H10V17H14V24H-14V17H-10V4H-14V-4H-10V-17H-14Z'));
                        ctx.fillStyle=ivory;
                        ctx.fillRect(-5,-16,4,11);
                        ctx.fillRect(-5,5,4,11);
                        ctx.restore();
                    }
                }
            } else if (tile<33) {
                ctx.scale(1,1.17);
                text(ctx,'東南西北中發'[tile-27],0,6,132,tile===31 ? red : tile===32 ? green : ink);
            } else if (tile===33) {
                ctx.strokeStyle=blue;
                ctx.lineWidth=10;
                ctx.strokeRect(-48,-68,96,136);
                ctx.lineWidth=4;
                ctx.setLineDash([14,6]);
                ctx.strokeRect(-37,-57,74,114);
            } else if (tile===35) {
                const enamel = ctx.createRadialGradient(-32,-65,1,0,0,140);
                enamel.addColorStop(0,'#149482');
                enamel.addColorStop(1,'#003638');
                ctx.fillStyle=enamel;
                ctx.fillRect(-80,-104,160,208);
                const gilt='#bdad66';
                ctx.strokeStyle=gilt;
                ctx.lineWidth=2.5;
                ctx.stroke(new Path2D('M-58 -61Q-39 -61 -39 -81H39Q39 -61 58 -61V61Q39 61 39 81H-39Q-39 61 -58 61Z'));
                circle(ctx,0,0,40,gilt,2.4);
                for (let i=0;i<8;i++) {
                    ctx.rotate(pi/4);
                    ctx.stroke(new Path2D('M0 -7Q-15 -24 0 -35Q15 -24 0 -7Z'));
                    circle(ctx,0,49,3,gilt);
                }
            }
            ctx.restore();
        }
    });

    // Rings share vertices around a bevel. Face UVs are offset per instance, never copied from other hands.
    function tileSet() {
        const positions=[], normals=[], colors=[], uv=[], triangles=[];
        const jade=new T.Color(0x066055), cream=new T.Color(0xfffaed);
        const edgeCount=16;
        function section(z,r,slope,color,face) {
            const start=positions.length/3;
            for (let j=0;j<edgeCount;j++) {
                const angle=Math.floor(j/4)*half+j%4*pi/6;
                const c=Math.cos(angle), s=Math.sin(angle);
                const x=(j<4 || j>=12 ? .42 : -.42)+r*c;
                const y=(j<8 ? .59 : -.59)+r*s;
                positions.push(x,y,z);
                normals.push(c*Math.cos(slope),s*Math.cos(slope),Math.sin(slope));
                colors.push(color.r,color.g,color.b);
                if (face===1) uv.push(2+(80+144*x)/960,1-(104-142*y)/1280);
                else if (face===-1) uv.push((880-144*x)/960,1-(1144-142*y)/1280);
                else uv.push(.72,.12);
                const a=start+j, b=start+(j+1)%edgeCount;
                if (start) triangles.push(a-edgeCount,b-edgeCount,b, a-edgeCount,b,a);
            }
            if (face) {
                for (let j=1;j<edgeCount-1;j++)
                    if (face===1) triangles.push(start,start+j,start+j+1);
                    else triangles.push(start,start+j+1,start+j);
            }
        }
        const white = new T.Color(0xffffff);
        section(-.34,.024,-half,white,-1);
        section(-.34,.024,-half,jade,0);
        section(-.322,.064,-.76,jade,0);
        section(-.28,.08,0,jade,0);
        section(-.135,.08,0,jade,0);
        section(-.129,.08,0,cream,0);
        section(.27,.08,0,cream,0);
        section(.32,.06,.78,cream,0);
        section(.34,.016,half,cream,0);
        section(.34,.016,half,white,1);
        const geometry=new T.BufferGeometry();
        geometry.setIndex(triangles);
        for (const [name,values] of [['position',positions],['normal',normals],['color',colors],['uv',uv]])
            geometry.setAttribute(name,new T.Float32BufferAttribute(values,name==='uv' ? 2 : 3));
        geometry.setAttribute('faceCell',new T.InstancedBufferAttribute(new Float32Array(136*2),2));
        const material=finish(0xffffff,.39,0,atlas);
        material.vertexColors=true;
        material.onBeforeCompile=shader=>{
            shader.vertexShader='attribute vec2 faceCell;\n'+shader.vertexShader.replace('#include <uv_vertex>',
                '#include <uv_vertex>\n if(uv.x>1.5) vMapUv += faceCell - vec2(2.0,0.0);');
        };
        const tiles=new T.InstancedMesh(geometry,material,136);
        tiles.instanceMatrix.setUsage(T.DynamicDrawUsage);
        tiles.castShadow=tiles.receiveShadow=true;
        tiles.boundingSphere=new T.Sphere(new T.Vector3(),8);
        return tiles;
    }

    const woodMap = kit.texture(512,256,(ctx,w,h)=>{
        const image=ctx.createImageData(w,h);
        for (let x=0;x<w;x++) for (let y=0;y<h;y++) {
            const v=y+.8*Math.sin(x*.037+y*.13)+4*Math.sin(x*.011+y*.058);
            const grain=1+.14*Math.sin(v*.67)+.08*Math.sin(v*3.2)+random()*.09+.12*Math.sin(v*.19);
            const i=4*(y*w+x);
            image.data[i]=grain*100;
            image.data[i+1]=grain*40;
            image.data[i+2]=grain*22;
            image.data[i+3]=255;
        }
        ctx.putImageData(image,0,0);
    });
    const wood=finish(0xffffff,.32,.07,woodMap), ebony=finish(0x321413,.4,.07);
    const brass=finish(0xe6a44e,.29,.67), bronze=finish(0x925127,.37,.53);
    const lacquer=finish(0x063534,.25,.22), silk=finish(0x781c1e,.77);
    const feltMap=kit.texture(1024,1024,(ctx,w,h)=>{
        const pixels=ctx.createImageData(w,h);
        for (let y=0;y<h;y++) for (let x=0;x<w;x++) {
            const i=(y*w+x)*4;
            const value=1.19+random()*.24+.046*Math.sin((x+y)*2.1)+.032*Math.cos((x-y)*2.1)
                -1.12*((x/w-.5)**2+(y/h-.5)**2)-.47*Math.exp(-Math.min(x,w-x,y,h-y)/14);
            pixels.data[i]=11*value;
            pixels.data[i+1]=92*value;
            pixels.data[i+2]=76*value;
            pixels.data[i+3]=255;
        }
        ctx.putImageData(pixels,0,0);
        ctx.translate(512,512);
        const thread='#dcc078';
        ctx.globalAlpha=.72;
        ctx.strokeStyle=thread;
        ctx.lineWidth=2;
        ctx.strokeRect(-488,-488,976,976);
        ctx.strokeRect(-482,-482,964,964);
        for (let k=0;k<4;k++) {
            ctx.rotate(half);
            ctx.save();
            ctx.translate(-475,-475);
            for (let j=0;j<2;j++) {
                ctx.stroke(new Path2D('M0 94V34H34V0H94 M0 26V0H26V26H9V9H18V18 M0 115Q0 52 55 55Q52 0 115 0'));
                ctx.transform(0,1,1,0,0,0);
            }
            ctx.rotate(pi/4);
            for (let j=0;j<7;j++) {
                ctx.save();
                ctx.rotate((j-3)*.36);
                ctx.stroke(new Path2D('M0 86Q-17 122 0 143Q17 122 0 86Z'));
                ctx.restore();
            }
            ctx.restore();
        }
        ctx.globalAlpha=.18;
        for (const r of [146,158,288,297]) circle(ctx,0,0,r,thread,2);
        for (let k=0;k<32;k++) {
            ctx.rotate(tau/32);
            ctx.stroke(new Path2D('M0 112Q-43 200 0 276Q43 200 0 112 M0 192L-11 219L0 252L11 219Z'));
            circle(ctx,0,292,4,thread);
        }
    });
    const felt=finish(0xffffff,.96,0,feltMap);
    felt.bumpMap=feltMap;
    felt.bumpScale=.014;
    const table=group(scene), play=group(scene);
    function slab(parent, material, w, d, bottom, height, radius) {
        const shape=new T.Shape(), a=w/2-radius, b=d/2-radius;
        shape.absarc(a,b,radius,0,half);
        shape.absarc(-a,b,radius,half,pi);
        shape.absarc(-a,-b,radius,pi,pi+half);
        shape.absarc(a,-b,radius,pi+half,tau);
        const g=new T.ExtrudeGeometry(shape,{depth:height,curveSegments:4,bevelSize:.025,bevelThickness:.025,bevelSegments:2});
        const uv=g.attributes.uv;
        for (let i=0;i<uv.count;i++) uv.setXY(i,uv.getX(i)/w+.5,uv.getY(i)/d+.5);
        const block=mesh(parent,g,material,0,bottom,0);
        block.rotation.x=-half;
        block.receiveShadow=true;
        return block;
    }
    slab(table,ebony,12,12,-.82,.54,.57);
    slab(table,bronze,12.12,12.12,-.63,.045,.6);
    slab(table,wood,12.16,12.16,-.54,.45,.62);
    slab(table,brass,12.19,12.19,-.2,.024,.63);
    slab(table,brass,11.05,11.05,-.06,.008,.23);
    slab(table,felt,10.98,10.98,-.21,.185,.22);
    // The playing surface is recessed in the rail.
    for (let side=0;side<4;side++) {
        const rail=group(table,0,0,0,side*half);
        box(rail,wood,0,.009,5.79,10.94,.172,.54);
        for (const z of [5.56,6]) box(rail,brass,0,.101,z,10.87,.014,.021);
        box(rail,ebony,0,-.91,5.49,10.63,.54,.36);
        box(rail,bronze,0,-1.18,5.5,10.6,.07,.39);
        for (let i=-6;i<=6;i++) {
            const x=i*.78;
            box(rail,bronze,x,-.91,5.68,.245,.245,.064).rotation.z=pi*.25;
            box(rail,ebony,x,-.91,5.72,.136,.136,.044).rotation.z=pi*.25;
            box(rail,brass,x,.103,5.78,.082,.014,.082).rotation.y=pi*.25;
        }
        const leg=group(rail,5.33,0,5.33);
        lathe(leg,wood,0,0,0,[[.4,-4.45],[.42,-4.25],[.25,-4.12],[.32,-3.94],[.23,-3.65],
            [.31,-1.83],[.43,-1.62],[.35,-1.43],[.48,-1.28],[.49,-.72]],8).castShadow=true;
        for (const y of [-1.58,-4.3]) drum(leg,brass,0,y,0,.44,.075,8);
        drum(rail,bronze,5.53,.073,5.53,.44,.08,12);
        drum(rail,lacquer,5.53,.123,5.53,.366,.033,12);
        ring(rail,brass,5.53,.144,5.53,.293,.018,false,16);
        for (let k=0;k<4;k++)
            box(rail,brass,5.53,.15,5.53,.42,.028,.05).rotation.y=k*pi/4;
    }
    kit.batch(table);

    const compass=group(play);
    drum(compass,bronze,0,.038,0,1.103,.076,48);
    drum(compass,lacquer,0,.081,0,1.053,.062,48);
    for (const r of [.47,.54,.99,1.062]) ring(compass,brass,0,.11,0,r,.019);
    for (let i=0;i<48;i++) {
        const spoke=group(compass,0,0,0,tau*i/48);
        box(spoke,brass,0,.113,.952,.018,.018,i%3 ? .05 : .105);
    }
    kit.batch(compass);
    const windMap=kit.texture(512,512,ctx=>{
        ctx.fillStyle='#052f2d';
        ctx.fillRect(0,0,512,512);
        ctx.translate(256,256);
        for (const wind of '東南西北') {
            text(ctx,wind,0,194,88,'#ffe09d');
            ctx.rotate(-half);
        }
        for(let i=0;i<12;i++) {
            ctx.rotate(pi/6);
            ctx.fillStyle=i%2 ? '#c38643' : '#edcf84';
            ctx.fill(new Path2D('M0 -12Q-21 -57 0 -103Q21 -57 0 -12Z'));
        }
        circle(ctx,0,0,14,'#cc5631');
    });
    const face=mesh(play,new T.CircleGeometry(.939,56),finish(0xffffff,.54,.18,windMap),0,.114,0);
    face.rotation.x=-half;
    const pointer=group(play);
    const lightGold=lit(0xffcb65);
    box(pointer,lightGold,0,.136,1.036,.195,.032,.195).rotation.y=pi/4;
    ring(pointer,lightGold,0,.126,.72,.212,.017);
    kit.batch(pointer);

    const tiles=tileSet(), faceCells=tiles.geometry.attributes.faceCell;
    play.add(tiles);
    const contactMap=kit.texture(64,80,(ctx,w,h)=>{
        ctx.fillStyle='black';
        ctx.shadowBlur=5;
        ctx.shadowColor='black';
        ctx.fillRect(8,9,w-16,h-18);
    });
    const contacts=new T.InstancedMesh(new T.PlaneGeometry(1,1),
        new T.MeshBasicMaterial({map:contactMap,transparent:true,opacity:.51,depthWrite:false}),136);
    contacts.boundingSphere=tiles.boundingSphere;
    play.add(contacts);
    const marker=ring(play,lightGold,0,0,0,.335,.02);
    const ripple=ring(play,new T.MeshBasicMaterial({color:0xffcf6d,transparent:true,depthWrite:false}),0,0,0,1,.018);
    const selection=group(play);
    for (const x of [-.33,.33]) for (const z of [-.36,.36]) {
        box(selection,lightGold,x,.027,z*.77,.032,.018,.19);
        box(selection,lightGold,x*.77,.027,z,.18,.018,.032);
    }
    kit.batch(selection);
    const dummy=new T.Object3D(), tint=new T.Color();
    let pieces=[], hovered=null, last=null, highlighted=null, rotation=0, viewer=-1, board=null;
    let impact=2, motion=0, sweep=0, lifting=false;
    const canvas=root.querySelector('.tg-canvas');
    const position=(side,x,y,z,tilt,size)=>({
        x:x*Math.cos(side*half)+z*Math.sin(side*half), y, z:z*Math.cos(side*half)-x*Math.sin(side*half),
        yaw:side*half, tilt, size
    });
    function update() {
        const current=root.querySelector('.mj-board');
        const setup=root.dataset.preview==='true';
        const nextViewer=current ? +current.dataset.viewer : 0;
        const turn=current ? +current.dataset.turn : -1;
        const remaining=current ? +current.dataset.wall : 83;
        const fresh=board!==current;
        const previous=new Map();
        if (!fresh) for (const p of pieces) previous.set(p.key,p);
        const oldLast=last;
        const buttons=current ? current.querySelectorAll('.mj-hand button') : [];
        const oldSelected=highlighted;
        board=current;
        pieces=[];
        last=highlighted=null;
        pointer.visible=turn>=0;
        pointer.rotation.y=turn*half;
        if (nextViewer>=0 || fresh) {
            const end=-Math.max(nextViewer,0)*half;
            const delta=end-play.rotation.y;
            rotation=play.rotation.y+Math.atan2(Math.sin(delta),Math.cos(delta));
            if (fresh || kit.reduced) play.rotation.y=rotation;
        }
        const reveal=!setup && nextViewer>=0 && (fresh || nextViewer!==viewer);
        viewer=nextViewer;
        let duration=0;
        function add(key,tile,target,from,delay=0,arc=0) {
            const old=previous.get(key);
            const moving=from && !kit.reduced;
            const p={key,target,from:moving ? from : target,delay,arc:moving ? arc : 0,
                lift:old?.lift ?? 0};
            const face=tile<0 ? 34 : tile;
            faceCells.setXY(pieces.length,face%6/6,-Math.floor(face/6)*208/1280);
            if (moving) duration=Math.max(duration,delay+.38);
            pieces.push(p);
            return p;
        }
        // The live wall exposes a count only. The break travels backwards along the four sides.
        function wallSlot(i) {
            const stack=Math.floor(i/2);
            return position(stack%4, (Math.floor(stack/4)-5)*.424,(i%2+.5)*.282,3.89,half,.41);
        }
        for (let i=0;i<remaining;i++) add('w'+i,-1,wallSlot(i));
        for (let side=0;side<4;side++) {
            const seat=current?.querySelector('[data-seat="'+side+'"]');
            const count=seat ? +seat.dataset.count : side===0 ? 14 : 13;
            const own=side===viewer;
            const melds=seat ? seat.querySelectorAll('.mj-meld') : [];
            const pitch=own ? .63 : .565, size=pitch-.023;
            const width=count*pitch+melds.length*1.57;
            const start=-width/2;
            for (let i=0;i<count;i++) {
                const button=own ? buttons[i] : null;
                const value=button ? +button.querySelector('.mj-tile').dataset.tile : -1;
                const selected=button?.getAttribute('aria-pressed')==='true';
                const drawn=button?.classList.contains('mj-drawn');
                const x=start+(i+.5)*pitch+(drawn ? .19 : 0);
                const key='h'+side+':'+i;
                const target=position(side,x,own ? .457 : .38,4.81,own ? -.81 : -.09,size);
                const old=previous.get(key);
                let from;
                if (own && reveal) from=position(side,x,.28,4.81,half,size);
                else if (!fresh && !old && drawn) from=wallSlot(remaining);
                else if (old && (old.target.x!==target.x || old.target.z!==target.z)) from=old.target;
                const p=add(key,value,target,from,own && reveal ? i*.022 : 0,drawn && !old ? .79 : .16);
                if (!own) p.lift=0;
                p.button=button;
                if (selected) highlighted=p;
            }
            const river=seat ? seat.querySelectorAll('.mj-river .mj-tile') : [];
            let row=0, col=0;
            for (let i=0;i<river.length;i++) {
                if (col===6+row) { col=0; row++; }
                const target=position(side,(col++-(5+row)/2)*.417,.138,1.546+row*.57,-half,.4);
                const key='r'+side+':'+i;
                const latest=river[i].parentElement.classList.contains('mj-last');
                let from;
                if (!fresh && !previous.has(key))
                    from=oldSelected?.target ?? position(side,0,.52,4.76,-.4,.55);
                const p=add(key,+river[i].dataset.tile,target,from,0,1.03);
                if (latest) last=p;
            }
            for (let i=0;i<melds.length;i++) {
                const exposed=melds[i].querySelectorAll('.mj-tile');
                for (let j=0;j<exposed.length;j++) {
                    const x=start+count*pitch+.4+i*1.57+(j===3 ? 1 : j)*.47;
                    const value=+exposed[j].dataset.tile;
                    const target=position(side,x,j===3 ? .466 : .156,4.78,value<0 ? half : -half,.455);
                    const key='m'+side+':'+i+':'+j;
                    let from;
                    if (!fresh && !previous.has(key))
                        from=j===1 && oldLast ? oldLast.target : position(side,x-1,.65,4.84,.11,.5);
                    add(key,value,target,from,j*.063,.6);
                }
            }
        }
        if (hovered && !pieces.some(p=>p.button===hovered && !hovered.disabled)) hover(null);
        tiles.count=contacts.count=pieces.length;
        faceCells.needsUpdate=true;
        if (last && last.key!==oldLast?.key && !fresh && !kit.reduced) impact=0;
        motion=0;
        sweep=duration;
        pose(0);
    }
    function pose(dt) {
        motion+=dt;
        const drag=kit.reduced ? 1 : 1-Math.exp(-dt*21);
        play.rotation.y+=(rotation-play.rotation.y)*drag;
        if (Math.abs(play.rotation.y-rotation)<.001) play.rotation.y=rotation;
        lifting=false;
        for (let i=0;i<pieces.length;i++) {
            const p=pieces[i], a=p.from, b=p.target;
            const progress=a===b ? 1 : T.MathUtils.smoothstep(motion,p.delay,p.delay+.38);
            const mix=(u,v)=>u+(v-u)*progress;
            const lift=p===highlighted ? .28 : p.button && p.button===hovered ? .115 : 0;
            p.lift+=(lift-p.lift)*drag;
            if (Math.abs(p.lift-lift)>.001) lifting=true;
            else p.lift=lift;
            const x=mix(a.x,b.x), z=mix(a.z,b.z), size=mix(a.size,b.size);
            const height=mix(a.y,b.y)+p.arc*Math.sin(pi*progress)+p.lift;
            const tilt=mix(a.tilt,b.tilt)-p.lift*.34;
            dummy.position.set(x,height,z);
            dummy.rotation.set(tilt,mix(a.yaw,b.yaw),0,'YXZ');
            dummy.scale.setScalar(size);
            dummy.updateMatrix();
            tiles.setMatrixAt(i,dummy.matrix);
            tiles.setColorAt(i,tint.setHex(p===highlighted ? 0xffdc7c : p===last ? 0xffeab6 : 0xffffff));
            dummy.position.y=.008;
            dummy.rotation.set(-half,b.yaw,0,'YXZ');
            dummy.scale.set(size*1.36,size*(.99+Math.abs(Math.sin(tilt))*.78),1);
            dummy.updateMatrix();
            contacts.setMatrixAt(i,dummy.matrix);
        }
        tiles.instanceMatrix.needsUpdate=contacts.instanceMatrix.needsUpdate=tiles.instanceColor.needsUpdate=true;
        marker.visible=!!last && (kit.reduced || impact>=.31);
        if (last) marker.position.set(last.target.x,.019,last.target.z);
        selection.visible=!!highlighted;
        if (highlighted) {
            selection.position.set(highlighted.target.x,0,highlighted.target.z);
            selection.rotation.y=highlighted.target.yaw;
        }
        kit.invalidateShadow();
    }
    function hit(ray) {
        if (!ray || viewer<0) return null;
        const contact=ray.intersectObject(tiles,false)[0];
        const button=contact && pieces[contact.instanceId].button;
        return button && !button.disabled ? button : null;
    }
    function hover(ray) {
        const button=hit(ray);
        if (button===hovered) return;
        hovered=button;
        canvas.style.cursor=button ? 'pointer' : '';
        lifting=true;
    }
    function pick(ray) {
        hit(ray)?.click();
    }

    // Rosewood gallery, open fretwork and pleated palace lamps.
    const floor=group(scene);
    const floorWood=finish(0x9d808a,.54,.12,woodMap);
    box(floor,ebony,0,-4.58,0,24,.2,24);
    for (let j=-14;j<=14;j++) for (let i=-3;i<=3;i++)
        box(floor,floorWood,i*4+(j%2)*2,-4.5,j*.84,3.986,.09,.825).receiveShadow=true;
    for (const sign of [-1,1]) {
        for (const r of [7.42,7.74]) {
            box(floor,bronze,0,-4.45,r*sign,2*r,.02,.048);
            box(floor,bronze,r*sign,-4.45,0,.048,.02,2*r);
        }
    }
    for (let i=0;i<4;i++) {
        const chair=group(floor,0,0,0,i*half);
        const stool=group(chair,0,-2.15,7.7);
        drum(stool,wood,0,-.18,0,1.45,.31,12);
        drum(stool,bronze,0,0,0,1.43,.084,12);
        drum(stool,silk,0,.106,0,1.35,.18,24,1.43).receiveShadow=true;
        ring(stool,brass,0,.20,0,1.27,.02);
        ring(stool,ebony,0,-1.61,0,1.18,.095,false,12);
        for (let j=0;j<6;j++) {
            const foot=group(stool,0,0,0,j*pi/3);
            drum(foot,wood,0,-1.25,1.15,.15,2.1,8,.099);
        }
    }
    kit.batch(floor);
    const lampMap=kit.texture(512,256,(ctx,w,h)=>{
        const gradient=ctx.createLinearGradient(0,0,0,h);
        for (const [k,c] of [[0,'#8e1820'],[.12,'#ee4221'],[.48,'#ffba54'],[.85,'#f64c1e'],[1,'#8f1423']])
            gradient.addColorStop(k,c);
        ctx.fillStyle=gradient;
        ctx.fillRect(0,0,w,h);
        for(let i=0;i<w;i+=4) {
            ctx.fillStyle=i%64 ? '#87121726' : '#6f1a1599';
            ctx.fillRect(i,0,i%64 ? 1 : 3,h);
        }
        for (const y of [20,232]) {
            ctx.fillStyle='#ffe393';
            ctx.fillRect(0,y,w,3);
            for (let i=0;i<16;i++) circle(ctx,16+i*32,y===20?36:219,9,'#ffd981',2);
        }
        for(let i=0;i<4;i++) {
            const x=i*128+64;
            circle(ctx,x,128,55,'#ac261c',3);
            text(ctx,'福',x,132,83,'#931b16');
        }
    });
    const paper=lit(0xffffff,lampMap);
    function lantern(parent,x,y,z) {
        const unit=group(parent,x,y,z);
        drum(unit,bronze,0,2.91,0,.045,3.34,8);
        lathe(unit,paper,0,0,0,[[.49,-1.08],[.86,-.84],[1,-.39],[1,.39],[.86,.84],[.49,1.08]],16);
        for (const dir of [-1,1]) {
            drum(unit,ebony,0,1.14*dir,0,.63,.17,12);
            for (const [r,h] of [[.65,1.06],[.61,1.22],[.873,.84]])
                ring(unit,brass,0,h*dir,0,r,.037,false,16);
            drum(unit,brass,0,1.32*dir,0,.33,.16,12);
        }
        for (let k=0;k<8;k++) {
            const strip=group(unit,0,0,0,k*pi/4);
            box(strip,bronze,0,0,1,.036,.8,.045);
            for(const dir of [-1,1]) {
                box(strip,bronze,0,.615*dir,.93,.04,.49,.05).rotation.x=-dir*.302;
                box(strip,bronze,0,.96*dir,.68,.04,.45,.05).rotation.x=-dir*.98;
            }
            if (k%2===0) {
                drum(strip,brass,0,-1.36,.53,.021,.4,6);
                orb(strip,brass,0,-1.57,.53,.098,.12,.098);
                drum(strip,silk,0,-1.96,.53,.049,.67,8,.121);
            }
        }
        orb(unit,brass,0,-1.58,0,.19,.23,.19);
        drum(unit,silk,0,-2.24,0,.083,1.02,8,.177);
    }
    function screen(parent,x,z,yaw) {
        const stand=group(parent,x,-.24,z,yaw);
        for (let i=-1;i<=1;i++) {
            const leaf=group(stand,i*2.15,0,.53*Math.abs(i),-i*.46);
            for (const sign of [-1,1]) {
                box(leaf,wood,sign*1.085,.07,0,.155,8.53,.21);
                box(leaf,brass,sign*.968,.57,.05,.035,6.88,.08);
                orb(leaf,brass,sign*1.085,4.39,0,.127,.19,.127);
            }
            for(const h of [-3.83,-2.33,3.94,4.23]) box(leaf,wood,0,h,0,2.2,.18,.22);
            box(leaf,ebony,0,-3.05,0,2,1.34,.18);
            box(leaf,bronze,0,-3.05,.104,1.72,1.02,.066);
            box(leaf,wood,0,-3.05,.147,1.61,.93,.06);
            // Linked open diamonds above and below a carved peony.
            for (const sign of [-1,1]) {
                for (let j=0;j<3;j++) {
                    const y=.8+sign*(1.24+.745*j);
                    for (const dx of [-.75,0,.75])
                        for(const dir of [-1,1])
                            box(leaf,wood,dx,y,0,.091,1.04,.137).rotation.z=dir*pi/4;
                    box(leaf,bronze,0,y,.078,.21,.21,.05).rotation.z=pi/4;
                }
                box(leaf,wood,sign*.84,.8,0,.09,1.96,.145);
            }
            ring(leaf,wood,0,.8,0,.846,.099,true,24);
            ring(leaf,brass,0,.8,.088,.84,.022,true,24);
            for (let j=0;j<8;j++) {
                const angle=j*pi/4;
                const petal=ring(leaf,wood,.456*Math.sin(angle),.8+.456*Math.cos(angle),0,.308,.076,true,12);
                petal.scale.x=.56;
                petal.rotation.z=-angle;
            }
            orb(leaf,brass,0,.8,.033,.2,.2,.112);
        }
    }
    const walls=[];
    for (let i=0;i<4;i++) {
        const wall=group(scene,0,0,0,i*half);
        walls.push(wall);
        box(wall,wood,0,-3.58,-11.6,23.4,1.84,.44);
        box(wall,ebony,0,-2.52,-11.46,23.4,.31,.75);
        box(wall,brass,0,-2.38,-11.1,23.4,.05,.08);
        for (let j=-3;j<=3;j++) {
            const x=j*3.3;
            box(wall,ebony,x,2.83,-11.57,.18,10.52,.27);
            for (const y of [-1.94,5.06,6.66,7.76])
                box(wall,wood,x,y,-11.47,3.33,.147,.21);
            for (const dir of [-1,1]) {
                box(wall,brass,x+.12*dir,2.83,-11.51,.027,10.52,.16);
                box(wall,wood,x+.79*dir,5.89,-11.48,.14,2.22,.16).rotation.z=pi*.25*dir;
            }
        }
        for (const dir of [-1,1]) {
            drum(wall,wood,dir*8.82,1.92,-10.1,.388,12.8,16);
            for(const y of [-3.8,-3.5,-1.68,4.95,5.3,6.52]) drum(wall,brass,dir*8.82,y,-10.1,.443,.095,16);
        }
        if (i%2) {
            screen(wall,0,-9.5,0);
            const lamp=group(wall,i===1 ? -4.25 : 4.25,1.28,-8.39);
            lamp.scale.setScalar(.71);
            lantern(lamp,0,0,0);
        }
        else {
            for (const dir of [-1,1]) {
                screen(wall,dir*8.67,-8.45,-dir*pi/4);
                lantern(wall,dir*6.35,2.37,-8.82);
            }
        }
        kit.batch(wall);
    }

    const chinaMap=kit.texture(512,128,(ctx,w,h)=>{
        ctx.fillStyle='#f3f3e7';
        ctx.fillRect(0,0,w,h);
        ctx.strokeStyle='#153573';
        for(let x=0;x<w;x+=64) {
            ctx.save();
            ctx.translate(x,60);
            ctx.lineWidth=4;
            ctx.stroke(new Path2D('M0 0C19 -55 43 50 64 0M0 -14Q-28 -58 0 -46Q26 -53 0 -14Z'));
            circle(ctx,0,0,14,'#143979');
            circle(ctx,0,0,6,'#fff6df');
            ctx.restore();
        }
        for(const y of [11,18,102,111]) {
            ctx.fillStyle='#133665';
            ctx.fillRect(0,y,w,4);
        }
    });
    const china=finish(0xffffff,.2,.06,chinaMap), tea=finish(0x692803,.14,.1);
    const teaSet=group(scene);
    const steam=[];
    for (const dir of [-1,1]) {
        const tray=group(teaSet,dir*7.89,-.22,dir*2.79,-dir*.28);
        drum(tray,wood,0,-.27,0,1.46,.38,24).castShadow=true;
        drum(tray,ebony,0,-2.35,0,.32,3.74,8,.54);
        drum(tray,wood,0,-4.07,0,1.22,.3,12);
        ring(tray,brass,0,-.093,0,1.43,.04);
        const cup=group(tray,-.49,0,.56);
        lathe(cup,china,0,0,0,[[.03,-.079],[.29,-.06],[.62,.046],[.62,.08],[.05,.006]]);
        lathe(cup,china,0,0,0,[[.17,.027],[.2,.14],[.34,.23],[.425,.58],[.447,.633],[.412,.634],[.36,.32],[.03,.2]]).castShadow=true;
        ring(cup,brass,0,.631,0,.431,.014);
        drum(cup,tea,0,.534,0,.397,.023);
        steam.push(cup.localToWorld(new T.Vector3(0,.58,0)));
        const pot=group(tray,.32,.01,-.31,.38);
        lathe(pot,china,0,0,0,[[.24,-.069],[.34,.07],[.54,.26],[.56,.55],[.39,.77],[.28,.79],
            [.33,.84],[.16,.92],[.033,.94]]).castShadow=true;
        ring(pot,china,.55,.46,0,.325,.077,true,20);
        const spout=drum(pot,china,-.66,.56,0,.094,.75,14,.19);
        spout.rotation.z=.88;
        ring(pot,brass,0,.83,0,.311,.019);
        orb(pot,brass,0,1.015,0,.117,.1,.117);
    }
    kit.batch(teaSet);
    const steamPoints=new Float32Array(2*24*3);
    const vapor=new T.Points(new T.BufferGeometry(),new T.PointsMaterial({
        color:0xffedca,opacity:.065,size:.126,transparent:true,depthWrite:false,
        map:kit.texture(32,32,ctx=>{
            const haze=ctx.createRadialGradient(16,16,0,16,16,16);
            haze.addColorStop(0,'white');
            haze.addColorStop(1,'transparent');
            ctx.fillStyle=haze;
            ctx.fillRect(0,0,32,32);
        })
    }));
    vapor.geometry.setAttribute('position',new T.BufferAttribute(steamPoints,3));
    vapor.frustumCulled=false;
    scene.add(vapor);

    // Three concentric streets of stepped towers, with individual lit bays and projecting neon signs.
    scene.background=new T.Color(0x0b1831);
    scene.fog=new T.FogExp2(0x122b4a,.014);
    const city=group(scene);
    const masonry=[0x1c2a41,0x0e1829,0x281931].map(c=>finish(c,.66));
    const cornice=finish(0x353447,.48,.17);
    const lamps=[0xffd690,0xff8758,0x58cfe3,0x9bbcff,0x52688d].map(c=>lit(c));
    const signNames=['夜上海','金陵飯店','百樂門','霞飛路','海上花','大世界'];
    const neon=signNames.map((name,i)=>lit(0xffffff,kit.texture(128,512,(ctx,w,h)=>{
        const glow=['#ff3954','#ffb834','#16e5fe'][i%3];
        ctx.fillStyle='#18132a';
        ctx.fillRect(0,0,w,h);
        ctx.shadowColor=glow;
        ctx.shadowBlur=14;
        ctx.strokeStyle=glow;
        ctx.lineWidth=6;
        ctx.strokeRect(7,7,w-14,h-14);
        for(let j=0;j<name.length;j++) {
            const y=34+(j+.5)*(h-60)/name.length;
            text(ctx,name[j],64,y,100,glow);
            text(ctx,name[j],64,y,95,'#fff6e8');
        }
    })));
    const clock=lit(0xffffff,kit.texture(128,128,ctx=>{
        circle(ctx,64,64,64,'#ffd597');
        ctx.translate(64,64);
        ctx.fillStyle='#302036';
        for(let i=0;i<12;i++) {
            ctx.rotate(pi/6);
            ctx.fillRect(-3,44,6,14);
        }
        ctx.rotate(-1);
        ctx.fillRect(-4,-35,8,39);
        ctx.rotate(2.17);
        ctx.fillRect(-3,-46,6,52);
    }));
    for (let row=0;row<3;row++) {
        const count=[15,22,32][row];
        for (let i=0;i<count;i++) {
            const angle=tau*(i+(row===0 ? .16 : random()*.7))/count;
            const radius=[20,32,49][row]+random()*3;
            const width=radius*tau/count*(.62+random()*.28);
            const depth=width*.75;
            const tower=row===0 && i%5===0;
            const h=tower ? .35 : [-3.6,-.2,2.5][row]+random()*(4+row*3.6);
            const building=group(city,-Math.sin(angle)*radius,0,-Math.cos(angle)*radius,angle);
            const stone=masonry[(i+row)%3];
            box(building,stone,0,(h-22)/2,0,width,h+22,depth);
            box(building,cornice,0,h,0,width+.24,.32,depth+.22);
            const trim=lamps[i%4];
            box(building,trim,0,h-.36,depth/2,width,.071,.06);
            for(let j=0;j<3;j++) {
                const w=width*(.79-.19*j);
                box(building,stone,0,h+.62+1.18*j,0,w,1.2,w*.8);
                box(building,j===0 ? trim : cornice,0,h+1.15+1.18*j,0,w+.13,.095,w*.8+.13);
            }
            const bays=row===2 ? 4 : 8;
            for(let j=0;j<bays;j++) {
                const x=width*((j+.5)/bays-.5);
                if (!row) box(building,cornice,x-width/bays*.46,(h-22)/2,depth/2,.128,h+22,.25);
                for(let y=h-1.42;y>-21;y+=-1.46) {
                    if (random()<.39) continue;
                    box(building,lamps[random()<.47 ? i%4 : Math.floor(random()*5)],x,y,depth/2+.031,
                        width/bays*.58,.75,.061);
                }
            }
            if (tower) {
                box(building,stone,0,h+4,0,2.7,3.9,2.7);
                drum(building,clock,0,h+4.36,1.38,1.1,.23).rotation.x=half;
                for(const s of [-1,1]) box(building,lamps[0],s*1.27,h+4,1.4,.075,3.8,.12);
                drum(building,lamps[0],0,h+6.9,0,.19,2.21,4,2.1).rotation.y=pi/4;
                drum(building,trim,0,h+8.48,0,.044,1.68,6);
                box(building,neon[0],3.18,.08,depth/2+.18,1.69,6.76,.35);
                for (const dx of [-1.27,1.27]) box(building,lamps[1],dx,h-4,depth/2+.28,.078,8.2,.1);
            } else if (row===0) {
                const signX=width*.37;
                box(building,neon[i%6],signX,h-1.3,depth/2+.46,1.77,7.08,.46);
                for(const sign of [-1,1])
                    box(building,trim,-width*.4+sign*.17,h-3.5,depth/2+.17,.072,9,.125);
            }
        }
    }
    kit.batch(city);
    const rainCount=mobile ? 780 : 1800;
    const rain=new Float32Array(rainCount*6), drops=[];
    for (let i=0;i<rainCount;i++) {
        const angle=random()*tau, r=12.4+random()*12;
        drops.push([Math.cos(angle)*r,Math.sin(angle)*r,random()*24,8+random()*6,.2+random()*.66]);
    }
    const rainMesh=new T.LineSegments(new T.BufferGeometry(),new T.LineBasicMaterial({
        color:0xbde8ff,opacity:.28,transparent:true,depthWrite:false
    }));
    rainMesh.geometry.setAttribute('position',new T.BufferAttribute(rain,3));
    rainMesh.frustumCulled=false;
    scene.add(rainMesh);

    scene.add(new T.HemisphereLight(0xffead3,0x90778f,.81));
    const key=new T.DirectionalLight(0xffdeb0,1.78);
    key.position.set(-5.3,11,3.52);
    key.castShadow=true;
    key.shadow.mapSize.setScalar(mobile ? 1024 : 2048);
    Object.assign(key.shadow.camera,{left:-9,right:9,top:9,bottom:-9,near:.5,far:28});
    key.shadow.normalBias=.013;
    key.shadow.bias=-.00021;
    scene.add(key);
    const moon=new T.DirectionalLight(0x73c6ff,1.12);
    moon.position.set(3,4,-9);
    scene.add(moon);
    const pool=new T.PointLight(0xffebc7,48,10);
    pool.position.set(0,5.5,1.6);
    scene.add(pool);
    const sconces=[];
    for (const dir of [-1,1]) {
        const glow=new T.PointLight(0xff6325,68,11);
        glow.position.set(7.54*dir,1.52,-5.86);
        scene.add(glow);
        sconces.push(glow);
    }
    function frame(t,dt) {
        if (kit.reduced) t=0;
        for(let i=0;i<4;i++) {
            const eye=kit.camera.position;
            walls[i].visible=eye.z*Math.cos(i*half)+eye.x*Math.sin(i*half)>-7.3;
        }
        if (motion<sweep || lifting || play.rotation.y!==rotation) pose(dt);
        impact+=dt;
        ripple.visible=!!last && impact>.29 && impact<.86;
        if (ripple.visible) {
            const k=(impact-.29)/.57;
            ripple.position.set(last.target.x,.024,last.target.z);
            ripple.scale.setScalar(.25+k*.63);
            ripple.material.opacity=1-k;
        }
        if (last && impact>.31) marker.visible=true;
        for(let i=0;i<2;i++) {
            sconces[i].intensity=51+2*Math.sin(t*2.2+3*i)+1.7*Math.sin(t*3.2);
            const source=steam[i];
            for(let k=0;k<24;k++) {
                const u=(k/24+t*.57)%1, offset=(24*i+k)*3;
                steamPoints[offset]=source.x+u*.18*Math.sin(u*7+t*2)+u*u*.18;
                steamPoints[offset+1]=source.y+u*1.06;
                steamPoints[offset+2]=source.z+u*.14*Math.cos(u*8+t);
            }
        }
        vapor.geometry.attributes.position.needsUpdate=true;
        let at=0;
        for (let i=0;i<rainCount;i++) {
            const [x,z,phase,speed,length]=drops[i];
            if (x*kit.camera.position.x+z*kit.camera.position.z>0) continue;
            const y=10-(phase+t*speed)%24;
            rain[at]=x-y*.111;
            rain[at+1]=y;
            rain[at+2]=z;
            rain[at+3]=rain[at]+length*.111;
            rain[at+4]=y-length;
            rain[at+5]=z;
            at+=6;
        }
        rainMesh.geometry.setDrawRange(0,at/3);
        rainMesh.geometry.attributes.position.needsUpdate=true;
    }
    function view(aspect,preview,top) {
        if (preview) return aspect<1
            ? {eye:[2,7,15],target:[0,-1,0],fov:49}
            : {eye:[1.54,5.48,16],target:[-2.32,1,0],fov:36};
        const framing = scale => 360 / Math.PI * Math.atan(Math.tan(35*Math.PI/360)*scale);
        if (top) return {eye:[0,23,.015],target:[0,0,0],fov:framing(1/Math.min(1,aspect))};
        const scale=Math.max(1,.2+.91/aspect);
        return {eye:[0,11.42,13.42],target:[0,0,.94],fov:framing(scale)};
    }
    return {update,frame,pick,hover,view};
}
