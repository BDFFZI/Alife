function createWorldStatus({byId,node,icon,regions}) {
    const panel=byId('dockPanel'),clock=byId('worldClock');
    const daylight=byId('worldDaylight'),count=byId('worldTaskCount'),tasks=byId('worldTasks');
    const environment=byId('worldEnvironment'),resources=byId('worldResources');
    const digits=value=>String(value).padStart(2,'0');
    const date=value=>digits(value.getMonth()+1)+'/'+digits(value.getDate());
    const time=value=>digits(value.getHours())+':'+digits(value.getMinutes());
    let timer,stock,jobs,images;

    function localTime(next,now) {
        const tomorrow=new Date(now);
        tomorrow.setDate(now.getDate()+1);
        const day=next.toDateString()===now.toDateString()?'今天':
            next.toDateString()===tomorrow.toDateString()?'明天':date(next);
        return day+' '+time(next);
    }

    function remaining(ms) {
        if(ms<=0)return '待结算';
        if(ms<60000)return '不到1分钟';
        const minutes=Math.ceil(ms/60000);
        if(minutes<60)return '还需'+minutes+'分钟';
        const hours=Math.floor(minutes/60),rest=minutes%60;
        return '还需'+hours+'小时'+(rest?rest+'分':'');
    }

    function updateClock() {
        clearTimeout(timer);
        if(panel.hidden||byId('hudOverview').hidden||document.hidden)return;
        const now=new Date();
        const today=now.getFullYear()+'/'+date(now),local=time(now);
        if(clock.textContent!==today+' '+local){
            clock.firstElementChild.textContent=today;
            clock.lastElementChild.textContent=local;
            const hour=now.getHours(),minutes=hour*60+now.getMinutes();
            daylight.dataset.phase=hour<5||hour>=19?'night':hour<8?'dawn':hour<17?'day':'dusk';
            daylight.style.setProperty('--elapsed',minutes/1440*100+'%');
            daylight.setAttribute('aria-valuenow',minutes);
            daylight.setAttribute('aria-valuetext',local);
        }
        let delay=60000-now.getTime()%60000;
        if(stock){
            const next=new Date(stock.nextAt*1000);
            resources.lastElementChild.textContent=stock.count>=stock.limit?'已满':
                next>now?localTime(next,now)+' 补充':'待结算';
            if(next>now)delay=Math.min(delay,next-now);
        }
        for(const row of tasks.children){
            const ms=row.at-now;
            const text=remaining(ms);
            if(row.lastElementChild.textContent!==text)row.lastElementChild.textContent=text;
            row.title=row.taskLabel+' · '+localTime(row.at,now)+':'+digits(row.at.getSeconds());
            // 任务按自己的截止时刻换分，恰好剩 60 秒时下一秒进入「不到1分钟」。
            if(ms>0)delay=Math.min(delay,ms===60000?1000:ms%60000||60000);
        }
        timer=setTimeout(updateClock,delay);
    }
    document.addEventListener('visibilitychange',updateClock);

    function showTasks() {
        const visible=count.getAttribute('aria-expanded')==='true'?jobs:jobs.slice(0,1);
        while(tasks.childElementCount>visible.length)tasks.lastElementChild.remove();
        visible.forEach((job,index)=>{
            const row=tasks.children[index]??tasks.appendChild(node('li'));
            row.at=new Date(job.at*1000);
            const image=images.get(job.id);
            if(row.taskLabel===job.label&&row.image===image)return;
            row.image=image;
            row.taskLabel=job.label;
            row.replaceChildren(node('span',job.label),node('b'));
            if(image)row.prepend(icon(image));
        });
        updateClock();
    }

    count.onclick=()=>{
        count.setAttribute('aria-expanded',count.getAttribute('aria-expanded')!=='true');
        showTasks();
        tasks.scrollTop=0;
        regions();
    };

    function render(data,changed) {
        environment.hidden=!data.environment;
        if(data.environment){
            const {light,humidity}=data.environment;
            for(const [index,value] of [light,humidity].entries()){
                const row=environment.children[index];
                row.querySelector('b').textContent=value;
                row.querySelector('progress').value=value;
            }
        }
        stock=data.resources;
        resources.hidden=!stock;
        if(stock)resources.querySelector('b').textContent=stock.count+' / '+stock.limit;
        jobs=data.tasks??[];
        images=jobs.length?new Map(data.drops.map(drop=>[drop.id,drop.icon])):null;
        count.textContent='任务 '+jobs.length;
        count.hidden=!jobs.length;
        count.disabled=jobs.length<2;
        if(changed||count.disabled)count.setAttribute('aria-expanded',false);
        tasks.hidden=!jobs.length;
        showTasks();
    }
    return {render,updateClock};
}
