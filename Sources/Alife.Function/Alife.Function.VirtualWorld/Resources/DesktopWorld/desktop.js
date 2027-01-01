const byId=id=>document.getElementById(id), bridge=window.alifeWindow;
const panel=byId('dockPanel'), dock=byId('dock'), bag=byId('bag'), people=byId('dockAvatars'), ghost=byId('ghost');
const needPanel=byId('tinyStatus'),undo=byId('undoNeed'),itemEditor=byId('itemEditor'),amount=byId('amount');
const compact=location.hash==='#compact';
let desktopWidth,desktopHeight;
const worldStatus=createWorldStatus({byId,node,icon,regions});
const roleActions=createRoleActions({byId,node,icon,send});
const attributes=[['satiety','饱食度','bread'],['hydration','水分','water'],['cleanliness','清洁度','soap'],['energy','精力','bolt']];
let state, drag, pending, lastRegions, noticeTimer, anchor;
function send(type, fields={}) {
    bridge.postMessage({type,scene:state?.scene,actor:state?.actor??null,...fields});
}
function node(tag, text='', style='') {
    const el=document.createElement(tag);
    el.className=style;el.textContent=text;
    return el;
}
function picture(src,style='') {
    const img=node('img','',style);
    img.draggable=false;img.src=src;img.alt='';
    return img;
}
function icon(value) {
    const el=node('i','','vw-icon');
    if(value.startsWith('data:image/'))el.append(picture(value));
    else if(value==='📦'||value==='🪙')el.append(node('i','',value==='📦'?'vw-crate':'vw-coin'));
    else el.textContent=value;
    return el;
}
function worldArt(w){
 const sky='<rect x="2" y="3" width="28" height="23" fill="'+w.color+'"/><path fill="#f9e8b6" d="M3 6h7v2H3zM19 4h7v2h-7z"/>';
 const base='<path d="M2 23h28v5H2z" fill="#775032"/><path d="M2 21h28v5H2z" fill="#647b45"/><path d="M3 21h25v2H3z" fill="#b1bd6c"/><path d="M4 28h24v2H4z" fill="#493e2b"/>';
 const art={
 desktop:'<path fill="#493b30" d="M5 8h22v15H5z"/><path fill="#d8c9aa" d="M7 10h18v10H7z"/><path fill="#457b91" d="M8 11h16v8H8z"/><path fill="#b5d5c7" d="M9 13h6v3H9zM20 12h3v2h-3z"/><path fill="#efc46d" d="M10 17h14v2H10z"/><path fill="#493b30" d="M14 23h4v3h5v2H9v-2h5z"/><path fill="#c1a37c" d="M4 27h24v2H4z"/>',
 house:'<path fill="#70472c" d="M6 13h20v13H6z"/><path fill="#ebcd95" d="M8 14h16v11H8z"/><path fill="#8e4b33" d="M4 15v-3h4V9h4V6h4V4h2v2h4v3h4v3h4v3z"/><path fill="#d88e55" d="M7 12h4V9h4V7h4v2h4v3h4v1H7z"/><path fill="#826347" d="M14 17h5v9h-5z"/><path fill="#6da6b6" d="M9 16h4v5H9zM20 16h4v5h-4z"/><path fill="#f4da99" d="M10 17h2v2h-2zM21 17h2v2h-2z"/>',
 house2:'<path fill="#646678" d="M6 13h20v13H6z"/><path fill="#f1e3ba" d="M8 14h16v11H8z"/><path fill="#525d83" d="M4 15v-3h4V9h4V6h4V4h2v2h4v3h4v3h4v3z"/><path fill="#9ca8d1" d="M7 12h4V9h4V7h4v2h4v3h4v1H7z"/><path fill="#9c775f" d="M14 17h5v9h-5z"/><path fill="#799db6" d="M9 16h4v5H9zM20 16h4v5h-4z"/>',
 forest:'<path fill="#715238" d="M8 15h3v11H8zM22 15h3v11h-3z"/><path fill="#2f6647" d="M9 3h3v4h2v4h3v6H3v-6h3V7h3zM21 4h4v4h2v4h3v6H17v-6h2V8h2z"/><path fill="#91bb69" d="M9 7h2v4H7v3H5v-3h2zM22 8h2v4h-2z"/><path fill="#eabb70" d="M13 23h3v3h-3zM18 22h3v3h-3z"/>',
 mine:'<path fill="#525565" d="M2 21v-6h3v-5h5V6h5V4h6v3h5v5h4v14H2z"/><path fill="#808b95" d="M6 13h4V9h5V7h5v3h5v4h-5v-3H12v3H6z"/><path fill="#2d3039" d="M10 26V16h3v-3h7v3h3v10z"/><path fill="#b28a54" d="M8 16h16v2H8zM9 18h2v9H9zM21 18h2v9h-2z"/><path fill="#d2ad75" d="M4 24h3v3H4zM25 22h3v4h-3z"/>',
 beach:'<path fill="#368da6" d="M2 15h28v11H2z"/><path fill="#ecf5d4" d="M2 19h9v2h7v2h12v2H2z"/><path fill="#e4c180" d="M2 24h28v5H2z"/><path fill="#815633" d="M21 10h2v15h-2z"/><path fill="#3d7750" d="M14 8h8V5h3v3h5v3H14zM18 12h4v3h-4z"/><path fill="#da8f7b" d="M7 26h5v2H7z"/>'
 }[w.kind];
 return '<svg viewBox="0 0 32 32" xmlns="http://www.w3.org/2000/svg" shape-rendering="crispEdges" aria-hidden="true"><rect x="1" y="2" width="30" height="28" fill="#403728"/>'+sky+base+art+'</svg>';
}

const launch=byId('dockButton');
const confirmWorld=byId('confirmWorld'),abandonedSuffix='（已遗弃）';
const scenes = {
    desktop:['desktop','#d8b977'],forest:['forest','#8cb67a'],mine:['mine','#9db0bf'],beach:['beach','#80c6cb']
};
function sceneIcon(id) {
    const [kind,color]=id.startsWith('home:')?['house','#e0a865']:scenes[id.split(':').pop()]??['house2','#acb9de'];
    return worldArt({kind,color});
}
function avatar(person) {
    return person.avatar ? picture(person.avatar,'person') : node('i',Array.from(person.name)[0],'person');
}
function position(x,y) {
    dock.style.right='auto';
    const left=Math.max(3,Math.min(Math.round(x),desktopWidth-dock.offsetWidth-4));
    const top=Math.max(5,Math.min(Math.round(y),desktopHeight-dock.offsetHeight-5));
    dock.style.left=left+'px';
    dock.style.top=top+'px';
    // 保留屏幕坐标作为拖动和收展的锚点，小窗只绘制菜单本身。
    if(compact)dock.style.transform=ghost.hidden?`translate(${-left}px,${-top}px)`:'';
}
function regions() {
    position(dock.offsetLeft,dock.offsetTop);
    const box=dock.getBoundingClientRect(),targets=[];
    const x=dock.offsetLeft-box.left,y=dock.offsetTop-box.top;
    function target(el,actor) {
        const r=el.getBoundingClientRect();
        const left=(x+Math.max(r.left,box.left))/desktopWidth,right=(x+Math.min(r.right,box.right))/desktopWidth;
        const top=(y+Math.max(r.top,byId('worldSelect').parentElement.getBoundingClientRect().bottom))/desktopHeight;
        const bottom=(y+Math.min(r.bottom,box.bottom))/desktopHeight;
        if(right>left&&bottom>top)targets.push({actor,left,right,top,bottom});
    }
    if(!panel.hidden && state){
        if(dock.dataset.page==='role'&&state.actor)target(bag,state.actor);
        if(dock.dataset.page==='overview')for(const el of people.querySelectorAll('button'))target(el,el.title);
    }
    const round=compact?Math.ceil:Math.round;
    const info={rect:[dock.offsetLeft,dock.offsetTop,round(box.width),round(box.height)],targets,scene:state?.scene??''};
    if(compact&&!ghost.hidden)info.dragScreen=[desktopWidth,desktopHeight];
    const json=JSON.stringify(info);
    if(json!==lastRegions){lastRegions=json;send('regions',info)}
}
function page(name) {
    if(name!=='delete')confirmWorld.value='';
    dock.dataset.page=name;
    for(const el of dock.querySelectorAll('.hud-view')){
        el.hidden=el.id.toLowerCase()!=='hud'+name;
        el.classList.toggle('hud-arrive',!el.hidden);
    }
    panel.scrollTop=0;
    worldStatus.updateClock();
    regions();
}
function show(open) {
    send('expand',{open});
    launch.setAttribute('aria-expanded',open);
    if(open){
        anchor=[dock.offsetLeft+dock.offsetWidth,dock.offsetTop];
        dock.classList.add('is-open');
        panel.hidden=false;
        launch.inert=true;
        panel.classList.add('hud-open');
        position(anchor[0]-dock.offsetWidth,anchor[1]);
        page('overview');
    }else{
        confirmWorld.value='';
        panel.classList.remove('hud-open');
        panel.classList.add('hud-shrink');
        Promise.allSettled(panel.getAnimations().map(a=>a.finished)).then(()=>{
            panel.classList.remove('hud-shrink');
            panel.hidden=true;
            worldStatus.updateClock();
            dock.classList.remove('is-open');
            launch.inert=false;
            byId('notice').hidden=true;
            state=null;
            position(anchor[0]-dock.offsetWidth,anchor[1]);
            regions();
        });
    }
}
function worldName(id) {
    return state.worlds[id]+(state.abandoned?.includes(id)?abandonedSuffix:'');
}
function labelWorld(el,name) {
    if(name.endsWith(abandonedSuffix))
        el.replaceChildren(node('span',name.slice(0,-abandonedSuffix.length)),node('small','已遗弃','abandoned'));
    else el.replaceChildren(node('span',name));
}
function badge(scene,name,count) {
    byId('launchIcon').innerHTML=sceneIcon(scene);
    labelWorld(byId('launchLabel'),scene==='desktop'?'桌面':name);
    launch.title=name;
    launch.setAttribute('aria-label','打开'+name);
    byId('launchCount').textContent=count;
}
function worldChoice(id) {
    const el=node('button','','world-choice'+(id===state.scene?' selected':''));
    el.title=state.worlds[id];el.innerHTML=sceneIcon(id);
    el.append(node('strong',el.title));
    el.onclick=()=>id===state.scene?page('overview'):send('view',{id});
    if(!state.abandoned?.includes(id))return el;
    const row=node('div','','abandoned-home'),remove=node('button','删除','world-remove');
    el.append(node('small','已遗弃','abandoned'));
    remove.setAttribute('aria-label','删除'+el.title);
    remove.onclick=()=>{
        byId('deleteWorldName').textContent=el.title;
        confirmWorld.value=id;
        page('delete');
    };
    row.append(el,remove);
    return row;
}
function notice(text) {
    const el=byId('notice');
    el.textContent=text;el.hidden=false;
    clearTimeout(noticeTimer);noticeTimer=setTimeout(()=>el.hidden=true,4800);
}
function byTag(id,items,reset) {
    const field=byId(id);
    const tags=[...new Set(items.flatMap(item=>item.tags??[]))].sort((a,b)=>a.localeCompare(b,'zh'));
    const tag=!reset&&tags.includes(field.value)?field.value:'';
    if(field.options.length!==tags.length+1||tags.some((value,i)=>value!==field.options[i+1].value))
        field.replaceChildren(new Option('全部标签',''),...tags.map(value=>new Option(value,value)));
    field.hidden=!tags.length;
    field.value=tag;
    return tag?items.filter(item=>item.tags?.includes(tag)):items;
}
function grantChoices(reset) {
    const field=byId('grantItem'),previous=field.value;
    const query=byId('grant').elements.namedItem('item').value.trim().toLowerCase();
    const choices=byTag('grantTag',state.catalog??[],reset).filter(item=>previous||item.name.toLowerCase().includes(query));
    field.replaceChildren(new Option('选择物品',''),...choices.map(item=>new Option(item.name,item.name)));
    if(!reset&&choices.some(item=>item.name===previous))field.value=previous;
}
function slot(item,kind) {
    const el=node('button','',kind==='place'?'slot':'scene-item');
    el.item=item;
    el.append(icon(item.icon));
    const labels=item.tags?.length?' · '+item.tags.join(' / '):'';
    el.title=item.menu?item.name:(item.title??item.name)+labels;
    el.setAttribute('aria-label',item.name);
    if(kind==='place'){
        el.append(node('b',item.id?'单件':item.quantity,'qty'));
        el.onclick=()=>{
            byId('grant').hidden=true;
            selectItem(item);
        };
    }else{
        el.append(node('span',item.name));
        if(item.menu)el.setAttribute('aria-haspopup','menu');
        else el.onclick=()=>notice(el.title);
    }
    if(kind==='take'||item.size&&kind==='place')el.dataset.drag=kind;
    return el;
}
function inspect() {
    const obj=byId('object').selectedOptions[0]?.item;
    byId('ground').hidden=!obj;
    if(!obj)return;
    byId('description').textContent=obj.title??obj.name;
}
function render(data) {
    if(panel.hidden)return;
    if(drag){
        if(state?.actor===data.actor&&state?.scene===data.scene){pending=data;return}
        pending=null;
        finish({pointerId:drag.id},true);
    }
    const {scene,worlds,people:characters,actor,needs,items,drops,objects,offer}=data;
    const changed=scene!==state?.scene, switched=actor!==state?.actor;
    state=data;
    const entities=[...objects.map(o=>({...o,interact:true})),...drops];
    const sceneName=worldName(scene);
    badge(scene,sceneName,characters.length+entities.length);
    byId('currentIcon').innerHTML=sceneIcon(scene);
    labelWorld(byId('currentWorldName'),sceneName);
    worldStatus.render(data,changed);
    roleActions.render(data,changed||switched);
    byId('roleCount').textContent=characters.length;
    const filtered=byTag('sceneTag',entities,changed);
    byId('objectCount').textContent=filtered.length===entities.length?entities.length:filtered.length+'/'+entities.length;
    people.replaceChildren(...characters.map(c=>{
        const el=node('button','','role-avatar scene-avatar');
        el.title=c.name;
        el.append(avatar(c),node('span',c.name));
        el.onclick=()=>{if(actor===c.name)page('role');else send('actor',{name:c.name})};
        return el;
    }));
    if(!characters.length)people.append(node('span','这里暂时没有角色','scene-empty'));
    const ground=byId('dockItems');
    ground.replaceChildren(...filtered.map(obj=>slot(obj,obj.pickup?'take':null)));
    if(!entities.length)ground.append(node('span','这里暂时没有物品','scene-empty'));
    byId('overviewHint').hidden=!characters.length;
    const worldIds=['desktop',...Object.keys(worlds).filter(id=>id!=='desktop')];
    byId('worldChoices').replaceChildren(...worldIds.map(worldChoice));
    if(confirmWorld.value&&!data.abandoned?.includes(confirmWorld.value))page('worlds');
    if(changed||switched){
        undo.hidden=byId('notice').hidden=byId('grant').hidden=true;
        closeItem();
        byId('actions').open=byId('shop').open=false;
        byId('ask').reset();
        byId('ask').querySelector('button').disabled=false;
    }
    if(actor){
        const person=characters.find(c=>c.name===actor),name=node('div'),location=node('small');
        labelWorld(location,sceneName);
        location.prepend(node('i','','vw-glyph pin'));
        name.append(node('strong',actor),location);
        byId('roleBanner').replaceChildren(avatar(person),name);
        renderNeeds(needs,changed||switched);
        const grid=byId('dockSlots');
        grid.replaceChildren(...byTag('bagTag',items,changed||switched).map(item=>slot(item,'place')));
        if(!itemEditor.hidden){
            const selected=itemEditor.item;
            const current=items.find(i=>i.name===selected.name && i.id===selected.id);
            if(!current)closeItem();
            else if(current.quantity!==selected.quantity&&document.activeElement!==amount)selectItem(current);
            else markItem();
        }
        if(!byId('grant').hidden)grantChoices(false);
        while(grid.childElementCount<10)grid.append(node('div','','slot empty'));
        const dest=byId('travel').elements.destination;
        const last=dest.value;
        dest.replaceChildren(...worldIds.filter(id=>id!==scene).map(id=>new Option(worldName(id),id,false,last===id)));
        byId('travel').hidden=!dest.length;
        const select=byId('object'),previous=select.value;
        select.replaceChildren(...entities.filter(obj=>obj.interact&&!obj.menu).map(obj=>{
            const entry=new Option(obj.name,obj.id,false,obj.id===previous);entry.item=obj;return entry;
        }));
        byId('actions').hidden=!dest.length&&!select.length;
        byId('actions').querySelector('summary').textContent=select.length?'桌面互动':'前往桌面';
        inspect();
        byId('offer').hidden=!offer;
        if(offer)byId('offer').firstElementChild.textContent=offer.text;
    }
    if(changed||switched)page(actor?'role':'overview');
    regions();
}
function pointer(e){
    return compact?{x:e.screenX,y:e.screenY}:{x:e.clientX,y:e.clientY};
}
function preview(drag,x,y){
    if(drag.kind!=='place')return {x,y};
    const size=drag.item.size;
    function clamp(value,span,screen){return Math.max(span/2,Math.min(screen-span/2,value))}
    drag.targets??=state.drops.filter(o=>o.size).map(o=>({
        x:clamp(o.x*desktopWidth,o.size.width,desktopWidth),
        y:clamp(o.y*desktopHeight,o.size.height,desktopHeight),
        width:o.size.width,height:o.size.height,surface:o.tags.includes('台面')
    }));
    return snapDesktop(clamp(x,size.width,desktopWidth),clamp(y,size.height,desktopHeight),
        size.width,size.height,drag.targets,desktopWidth,desktopHeight);
}
function startDrag() {
    drag.active=true;
    if(drag.kind==='window'||drag.kind==='scroll')return;
    ghost.style.width=(drag.item.size?.width??48)+'px';
    ghost.style.height=(drag.item.size?.height??48)+'px';
    ghost.replaceChildren(icon(drag.item.icon));ghost.hidden=false;
    ghost.style.left=drag.x+'px';ghost.style.top=drag.y+'px';
    if(compact)regions();
}
const pointerSource='[data-drag],[aria-haspopup=menu],#dockButton,#worldSelect,.hud-header,#fold';
// 快速甩动后浏览器可能吞掉下一次轻点，窗口把触摸点击和拖动统一在 pointerup 判定。
dock.ontouchstart=e=>{if(drag?.kind==='window')e.preventDefault()};
dock.onpointerdown=e=>{
    if(drag||e.button!==0||!e.isPrimary)return;
    const source=e.target.closest(pointerSource);
    if(!source||source.id==='fold'&&(!compact||e.pointerType!=='touch'))return;
    if(e.pointerType!=='touch'&&source.item&&!source.dataset.drag)return;
    source.setPointerCapture(e.pointerId);
    drag={source,id:e.pointerId,kind:source.dataset.drag??(source.item?'scroll':'window'),item:source.item,
        ...pointer(e),left:dock.offsetLeft,top:dock.offsetTop,scroll:panel.scrollTop};
    if(e.pointerType==='touch'&&drag.item)drag.timer=setTimeout(()=>{
        if(!drag.item?.menu){startDrag();return}
        drag.held=true;
        source.classList.add('held');
    },350);
};
dock.onpointermove=e=>{
    if(drag?.id!==e.pointerId)return;
    const {x,y}=pointer(e),dx=x-drag.x,dy=y-drag.y;
    if(!drag.active){
        if(Math.hypot(dx,dy)<6)return;
        if(drag.timer&&!drag.held){
            if(!drag.item?.menu){finish(e,true);return}
            clearTimeout(drag.timer);
            drag.kind='scroll';
        }
        startDrag();
    }
    if(drag.kind==='scroll'){panel.scrollTop=drag.scroll-dy;return}
    if(drag.kind==='window'){
        position(drag.left+dx,drag.top+dy);
        if(!panel.hidden)anchor=[dock.offsetLeft+dock.offsetWidth,dock.offsetTop];
        regions();return;
    }
    const point=preview(drag,x,y);
    ghost.style.left=point.x+'px';ghost.style.top=point.y+'px';
    dock.querySelector('.over')?.classList.remove('over');
    if(drag.kind==='take')document.elementFromPoint(x,y)?.closest('#bag,#dockAvatars button')?.classList.add('over');
};
function finish(e,cancel) {
    if(drag?.id!==e.pointerId)return;
    const current=drag;
    const {x,y}=pointer(e);
    drag=null;
    clearTimeout(current.timer);
    current.source.classList.remove('held');
    // 极快拖放可能早于全屏窗口布局，松手时统一在菜单的本地坐标命中。
    if(!ghost.hidden){
        ghost.hidden=true;
        if(compact)regions();
    }
    dock.querySelector('.over')?.classList.remove('over');
    if(!cancel&&!current.active&&current.kind==='window'&&e.pointerType==='touch')current.source.click();
    if(!cancel&&current.held&&!current.active)send('entityMenu',{id:current.item.id});
    if(!cancel&&current.active&&current.item&&current.kind!=='scroll'){
        const item=current.item;
        const target=compact?document.elementFromPoint(x-dock.offsetLeft,y-dock.offsetTop):document.elementFromPoint(x,y);
        if(current.kind==='place'&&!target?.closest('#dock')&&x>=0&&x<=desktopWidth&&y>=0&&y<=desktopHeight){
            const point=preview(current,x,y);
            send('place',{x:point.x/desktopWidth,y:point.y/desktopHeight,item:item.name,id:item.id});
        }
        if(current.kind==='take'&&target?.closest('#bag,#dockAvatars button'))
            send('take',{x:x/desktopWidth,y:y/desktopHeight,id:item.id,revision:item.revision});
    }
    if(current.active)current.source.addEventListener('click',blockClick,{once:true,capture:true});
    setTimeout(()=>current.source.removeEventListener('click',blockClick,true),0);
    if(pending){const data=pending;pending=null;render(data)}
}
function blockClick(e){e.stopImmediatePropagation()}
dock.onpointerup=e=>finish(e,false);
dock.onlostpointercapture=dock.onpointercancel=e=>finish(e,true);
dock.oncontextmenu=e=>{
    const source=e.target.closest(pointerSource);
    if(!source)return;
    e.preventDefault();
    if(source.item?.menu&&!drag&&e.pointerType!=='touch'&&!e.sourceCapabilities?.firesTouchEvents)
        send('entityMenu',{id:source.item.id});
};

launch.onclick=()=>show(true);
byId('fold').onclick=()=>show(false);
byId('worldSelect').onclick=()=>page(dock.dataset.page==='worlds'?'overview':'worlds');
byId('worldBack').onclick=byId('roleBack').onclick=()=>page('overview');
byId('cancelWorld').onclick=()=>page('worlds');
confirmWorld.onclick=()=>{
    const id=confirmWorld.value;
    if(state.abandoned?.includes(id))send('deleteWorld',{id});
    page('worlds');
};
byId('travel').onsubmit=e=>{
    e.preventDefault();
    send('travel',{destination:e.target.elements.destination.value,x:.5,y:.5});
};
byId('object').onchange=inspect;
byId('interact').onclick=()=>send('interact',{id:byId('object').value});
function renderNeeds(needs,reset){
    if(!undo.hidden && needs[undo.key]!==undo.next)undo.hidden=true;
    if(reset)needPanel.replaceChildren(...attributes.map(([key,label,glyph])=>{
        const row=node('div','','miniStatus'),value=node('input'),slider=node('input','','needSlider');
        Object.assign(value,{type:'number',min:0,max:100});
        Object.assign(slider,{type:'range',min:0,max:100});
        value.setAttribute('aria-label',label);
        slider.setAttribute('aria-label','调整'+label);
        value.onfocus=()=>value.select();
        slider.oninput=()=>value.value=slider.value;
        value.onchange=slider.onchange=()=>{
            const previous=state.needs[key];
            const next=value.value===''?previous:Math.min(100,Math.max(0,Math.round(value.valueAsNumber)));
            slider.value=value.value=next;
            if(previous===next)return;
            Object.assign(undo,{key,previous,next,hidden:false});
            send('editNeeds',{original:state.needs,needs:{...state.needs,[key]:next}});
        };
        row.append(node('i','','vw-glyph '+glyph),node('span',label),value,slider);
        return row;
    }));
    attributes.forEach(([key],index)=>{
        const row=needPanel.children[index];
        if(reset||!row.contains(document.activeElement))
            for(const input of row.querySelectorAll('input'))input.value=needs[key];
    });
}
undo.onclick=()=>{
    send('editNeeds',{original:state.needs,needs:{...state.needs,[undo.key]:undo.previous}});
    undo.hidden=true;
};
function markItem(){
    for(const button of byId('dockSlots').querySelectorAll('button')){
        button.setAttribute('aria-pressed',String(!itemEditor.hidden&&button.item?.name===itemEditor.item.name&&button.item.id===itemEditor.item.id));
    }
}
function selectItem(item){
    itemEditor.item=item;
    itemEditor.hidden=false;
    byId('bagHint').textContent=item.name+' × '+item.quantity+(item.tags?.length?' · '+item.tags.join(' / '):'');
    amount.value=item.quantity;
    amount.hidden=byId('less').hidden=byId('more').hidden=!!item.id;
    byId('less').disabled=item.quantity<=1;
    byId('more').disabled=item.quantity===2147483647;
    itemEditor.confirming=false;
    byId('removeItem').textContent='移除';
    markItem();
}
const bagHint=byId('bagHint').textContent;
function closeItem(){
    itemEditor.hidden=true;
    byId('bagHint').textContent=bagHint;
    markItem();
}
function setQuantity(quantity){
    const item=itemEditor.item;
    if(quantity!==item.quantity){
        send('quantity',{item:item.name,expected:item.quantity,id:item.id??null,quantity});
    }
    if(quantity===0)closeItem();
    else selectItem({...item,quantity});
}
amount.onfocus=()=>amount.select();
amount.onchange=()=>setQuantity(amount.value===''?itemEditor.item.quantity:Math.max(1,Math.min(2147483647,Math.round(amount.valueAsNumber))));
byId('less').onclick=()=>setQuantity(itemEditor.item.quantity-1);
byId('more').onclick=()=>setQuantity(itemEditor.item.quantity+1);
byId('removeItem').onclick=e=>{
    if(itemEditor.confirming){setQuantity(0);return}
    itemEditor.confirming=true;
    amount.hidden=byId('less').hidden=byId('more').hidden=true;
    e.target.textContent='确认移除 × '+itemEditor.item.quantity;
};
byId('cancelItem').onclick=closeItem;
byId('sceneTag').onchange=()=>render(state);
byId('bagTag').onchange=()=>{
    closeItem();
    render(state);
};
byId('add').onclick=()=>{
    closeItem();
    const grant=byId('grant');
    grant.hidden=!grant.hidden;
    if(!grant.hidden){grant.reset();grantChoices(true)}
};
byId('grantTag').onchange=()=>{
    byId('grant').elements.namedItem('item').value='';
    byId('grantItem').value='';grantChoices(false);
};
byId('grantItem').onchange=e=>byId('grant').elements.namedItem('item').value=e.target.value;
byId('grant').elements.namedItem('item').oninput=()=>{
    byId('grantItem').value='';
    grantChoices(false);
};
byId('grant').onsubmit=e=>{
    e.preventDefault();
    const form=e.target.elements;
    byId('bagTag').value='';
    send('grant',{item:form.namedItem('item').value.trim(),quantity:form.quantity.valueAsNumber});
};
byId('ask').onsubmit=e=>{
    e.preventDefault();
    e.target.querySelector('button').disabled=true;
    send('ask',{request:e.target.elements.request.value});
};
byId('offer').lastElementChild.onclick=()=>send('confirm',{id:state.offer.id});
byId('notice').onclick=e=>e.currentTarget.hidden=true;
bridge.onMessage(message=>{
    if(message.type==='badge')badge(message.scene,message.sceneName,message.count);
    if(message.type==='state')render(message);
    if(message.type==='notice')notice(message.text);
    if(message.type==='asked')byId('ask').querySelector('button').disabled=false;
    if(message.type==='roleActionDone'&&message.actor===state?.actor&&message.scene===state.scene)roleActions.done();
});
panel.onscroll=regions;
function resize(){
    const width=compact?Math.floor(screen.width):innerWidth,height=compact?Math.floor(screen.height):innerHeight;
    if(width===desktopWidth&&height===desktopHeight)return;
    if(drag)finish({pointerId:drag.id},true);
    desktopWidth=width;
    desktopHeight=height;
    if(compact){
        dock.style.setProperty('--screen-width',width+'px');
        dock.style.setProperty('--screen-height',height+'px');
    }
    regions();
}
window.onresize=resize;
if(compact){
    dock.classList.add('compact');
    screen.orientation.onchange=resize;
}
const observer=new ResizeObserver(regions);
for(const element of [dock,bag,people,byId('roleActions')])observer.observe(element);
panel.onanimationend=regions;
resize();
send('ready');
