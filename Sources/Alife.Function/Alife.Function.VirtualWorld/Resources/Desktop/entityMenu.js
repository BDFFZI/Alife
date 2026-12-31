function createEntityMenu({actions,byId,art,send,regionSnapshot,profileWindow,center}){
    const body=byId('entityBody'),icon=byId('entityIcon'),choices=byId('entityChoices');
    const stats=byId('entityStats'),details=byId('entityDetails'),hint=byId('hint');
    const gauges={
        水分:['need-water','blue'],湿度:['water','blue'],光照:['sunflower','gold'],肥力:['compost','leaf'],
        品质:['gold','gold'],饱食:['wheat','gold'],心情:['need-care','pink'],健康:['herbs','leaf'],
        开采:['pickaxe','gold'],砍伐:['axe','gold']
    };
    let target,source,anchor,choiceKey,lastBounds;

    function node(tag,text='',style=''){
        const el=document.createElement(tag);
        el.textContent=text;el.className=style;
        return el;
    }
    function picture(path){
        const frame=node('span','','itemArt');
        art(frame,path);
        return frame;
    }
    function cover(){
        if(!target.pot){icon.replaceChildren(picture(target.icon));return}
        const plant=node('span','','plantPreview');
        plant.dataset.kind='plant';
        for(const key of ['--trim','--level','--soil'])plant.style.setProperty(key,source.style.getPropertyValue(key));
        plant.append(source.querySelector('.sprite').cloneNode(true),source.querySelector('.pot').cloneNode(true));
        icon.replaceChildren(plant);
    }
    function gauge({label,value,max}){
        const [asset,color]=gauges[label]??['leaf','leaf'];
        const row=node('div','','gauge '+color),bar=node('progress');
        bar.setAttribute('aria-label',label);
        bar.max=max;bar.value=value;
        row.append(picture('../Icons/'+asset+'.png'),node('span',label),node('b',max===100?value:value+'/'+max),bar);
        return row;
    }
    function close(){
        if(!actions.dataset.target)return;
        delete actions.dataset.target;
        actions.hidden=true;
        send('inspect',null);
        regionSnapshot();
    }
    function renderChoices(){
        const {profile,recipes}=target;
        const key=JSON.stringify([profile.playerActions,recipes]);
        if(choiceKey===key)return;
        choiceKey=key;
        choices.replaceChildren();
        if(profile.playerActions.length){
            const grid=node('div','','commandGrid');
            for(const {key,label,icon} of profile.playerActions){
                const button=node('button');
                button.dataset.command=key;
                button.append(picture(icon),node('strong',label));
                button.onclick=()=>send('player',target.id,{action:key,revision:target.profile.revision});
                grid.append(button);
            }
            choices.append(grid);
        }
        if(!recipes?.length)return;
        const list=node('section','','recipes');
        list.append(node('h3','制作配方'));
        for(const recipe of recipes){
            const extra=recipe.extra?' + '+recipe.extra:'';
            const quantity=recipe.quantity>1?' ×'+recipe.quantity:'';
            const product=[recipe.product,...(recipe.additional||[]).map(i=>i.name+' ×'+i.quantity)].join('、');
            const label=recipe.materials.join(' / ')+quantity+(recipe.reusable?'（保留）':'')+extra;
            const row=node('div'),text=node('span');
            text.append(node('strong',product),node('small',label));
            const hours=Math.floor(recipe.minutes/60),minutes=recipe.minutes%60;
            const duration=node('small',(hours?hours+'小时':'')+(minutes?minutes+'分':''));
            row.append(picture(profile.icons[recipe.product]),text,duration);
            list.append(row);
        }
        choices.append(list);
    }
    function position(){
        if(actions.hidden)return;
        const width=profileWindow?Math.floor(screen.width):innerWidth;
        const height=profileWindow?Math.floor(screen.height):innerHeight;
        if(profileWindow){
            actions.style.setProperty('--screen-width',width+'px');
            actions.style.setProperty('--screen-height',height+'px');
            const point=center(target,width,height);
            anchor=new DOMRect(point.x-target.width/2,point.y-target.height/2,target.width,target.height);
        }
        const w=actions.offsetWidth,h=actions.offsetHeight;
        let x=anchor.right+6,y=anchor.top+(anchor.height-h)/2;
        if(x+w>width-5){
            x=anchor.left-w-6;
            if(x<5){
                x=anchor.left+(anchor.width-w)/2;
                y=anchor.top<height-anchor.bottom?anchor.bottom+6:anchor.top-h-6;
            }
        }
        x=Math.max(5,Math.min(x,width-w-5));
        y=Math.max(5,Math.min(y,height-h-5));
        if(profileWindow){
            const bounds={x:Math.round(x),y:Math.round(y),width:w,height:h};
            const key=JSON.stringify(bounds);
            if(key!==lastBounds){lastBounds=key;send('profileBounds',target.id,{bounds})}
            return;
        }
        actions.style.left=x+'px';
        actions.style.top=y+'px';
        regionSnapshot();
    }
    function update(obj){
        if(!obj){close();return}
        if(!obj.profile)return;
        target=obj;
        const profile=obj.profile;
        cover();
        byId('entityName').textContent=obj.name;
        byId('category').textContent=profile.category;
        byId('amount').textContent='× '+obj.quantity;
        stats.replaceChildren(...profile.stats.map(gauge));
        details.replaceChildren(...profile.details.flatMap(({label,value})=>[node('dt',label),node('dd',value)]));
        const generic=obj.hint===obj.name+' × '+obj.quantity;
        hint.textContent=generic||stats.childElementCount||details.childElementCount||obj.recipes?.length?'':obj.hint;
        renderChoices();
        actions.hidden=false;
        position();
    }
    function open(obj,element){
        source=element;anchor=element.getBoundingClientRect();choiceKey=lastBounds=null;
        actions.dataset.target=obj.id;
        actions.hidden=true;
        regionSnapshot();
        body.scrollTop=0;
        if(!profileWindow)send('inspect',obj.id);
    }
    byId('dismiss').onclick=close;
    new ResizeObserver(position).observe(actions);
    return {open,update,close,position};
}
