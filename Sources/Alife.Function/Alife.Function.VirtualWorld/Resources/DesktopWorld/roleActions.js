function createRoleActions({byId,node,icon,send}) {
    const panel=byId('roleActions'),selector=byId('roleTarget'),commands=byId('roleCommands');
    let model,inventory,choiceKey;

    function command(target,label,item,image,caption='',confirm=false) {
        const button=node('button'),text=node('span'),title=node('strong',label);
        if(item)button.dataset.item=item;
        text.append(title);
        if(caption)text.append(node('small',caption));
        button.append(icon(image),text);
        button.onclick=()=>{
            if(confirm&&!button.classList.contains('confirm')){
                button.classList.add('confirm');
                title.textContent='确认'+label;
                return;
            }
            button.classList.remove('confirm');
            title.textContent=label;
            commands.disabled=true;
            send('roleAction',{id:target?.id??null,revision:target?.revision??0,item:item??null});
        };
        commands.append(button);
        return button;
    }

    function recipe(target,plan,icons) {
        const stock=model.stock,available=plan.materials.filter(item=>stock[item]>0);
        const needed=plan.reusable?1:plan.quantity;
        const quantity=needed>1?' ×'+needed:'';
        const product=[plan.product,...(plan.additional??[]).map(i=>i.name+' ×'+i.quantity)].join('、');
        const hours=Math.floor(plan.minutes/60),minutes=plan.minutes%60;
        const duration=(hours?hours+'小时':'')+(minutes?minutes+'分':'');
        for(const item of available.length?available:[null]){
            const material=item||plan.materials.join(' / ');
            const caption=material+quantity+(plan.reusable?'（保留）':'')+(plan.extra?' + '+plan.extra:'');
            const button=command(target,product,item,icons.get(item)??target.icon,caption);
            button.className='recipe';
            const missing=[],shortage=needed-(item?stock[item]:0);
            if(shortage>0){
                const name=item||(plan.materials.length===1?plan.materials[0]:'主料');
                missing.push(name+(needed>1?' ×'+shortage:''));
            }
            if(plan.extra&&!stock[plan.extra])missing.push(plan.extra);
            button.disabled=missing.length>0;
            button.append(node('small',button.disabled?'缺'+missing.join('、'):duration));
        }
    }

    function choices() {
        const target=model.targets.find(t=>t.id===selector.value);
        const key=JSON.stringify([selector.value,target?.revision,target?.actions,target?.recipes,model.stock,model.supplies]);
        if(key===choiceKey)return;
        choiceKey=key;
        commands.replaceChildren();
        if(!selector.value)return;
        const icons=new Map(inventory.map(item=>[item.name,item.icon]));
        if(!target){
            for(const item of model.supplies)command(null,item,item,icons.get(item),'×'+model.stock[item]);
            return;
        }
        for(const {label,item,confirm} of target.actions){
            const missing=item&&!model.stock[item];
            const button=command(target,label,item,icons.get(item)??target.icon,missing?'缺'+item:item,confirm);
            button.disabled=!!missing;
        }
        for(const plan of target.recipes??[])recipe(target,plan,icons);
    }

    function update() {
        if(panel.hidden||!panel.open)return;
        const names=new Map(),options=[['','选择互动对象']];
        if(model.supplies.length)options.push(['supplies','给角色补给']);
        for(const target of model.targets){
            const index=(names.get(target.name)??0)+1;
            names.set(target.name,index);
            options.push([target.id,target.name+(index>1?' · '+index:'')]);
        }
        if(options.length!==selector.length||options.some(([id,label],i)=>selector[i].value!==id||selector[i].label!==label)){
            const previous=selector.value;
            selector.replaceChildren(...options.map(([id,label])=>new Option(label,id,false,id===previous)));
        }
        choices();
    }
    selector.onchange=choices;
    panel.ontoggle=update;

    function render(data,reset) {
        model=data.roleActions;
        inventory=data.items;
        panel.hidden=!model||!model.targets.length&&!model.supplies.length;
        if(reset||panel.hidden){
            panel.open=false;
            selector.replaceChildren();
            commands.replaceChildren();
            commands.disabled=false;
            choiceKey=null;
        }
        update();
    }
    return {render,done:()=>commands.disabled=false};
}
