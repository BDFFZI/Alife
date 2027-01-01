"""White-box DOM tests using both plugin pages with a simulated native bridge."""
import base64
import json
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright

workspace = Path(__file__).resolve().parents[2]
plugins = workspace / "Sources/Alife.Function"
resources = plugins / "Alife.Function.VirtualWorld/Resources"
hud = plugins / "Alife.Function.VirtualWorld/Resources/DesktopWorld"
output = Path(sys.argv[1]).resolve()
output.mkdir(parents=True, exist_ok=True)
edge = Path(r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe")
width, height = 1080, 720


def profile(category, stats=(), details=(), actions=(), icons=None):
    return dict(category=category, stats=[dict(label=k,value=v,max=m) for k,v,m in stats],
                details=[dict(label=k,value=v) for k,v in details],
                revision=0,playerActions=[dict(key=k,label=v,icon=f"../Icons/{a}.png") for k,v,a in actions],
                icons={name:f"../Icons/{asset}.png" for name,asset in (icons or {}).items()})


def entity(id, name, icon, x, y, kind, w, h, action=False, pot=None):
    return dict(id=id, name=name, icon=icon, x=x/width, y=y/height, kind=kind, width=w, height=h,
                quantity=1, hint="水分 55 · 肥力 60", action=action, pot=pot, profile=profile("物品"))


def patch(id, x, y):
    return entity(id, "草地", "../Icons/grass.png", x, y, "ground", 48, 48)


def icon_url(name):
    return "data:image/png;base64,"+base64.b64encode((resources/f"Icons/{name}.png").read_bytes()).decode()


def send(page, data):
    page.evaluate("data=>window.receive(data)", data)


def last(page, kind):
    message = page.evaluate("kind=>sent.filter(m=>m.type===kind).at(-1)", kind)
    assert message, kind
    return message


def drag_to(page, source, point):
    box = source.bounding_box()
    page.mouse.move(box["x"] + box["width"]/2, box["y"] + box["height"]/2)
    page.mouse.down()
    page.mouse.move(*point, steps=8)
    return page.locator("#ghost").bounding_box()


def verify_drop(page, origin, target, expected, kind="move"):
    ghost = drag_to(page, origin, target)
    preview = (ghost["x"] + ghost["width"]/2, ghost["y"] + ghost["height"]/2)
    assert preview == expected, (preview, expected)
    page.mouse.up()
    result = last(page, kind)
    assert abs(result["x"]*width-preview[0]) < .01 and abs(result["y"]*height-preview[1]) < .01
    return result


with sync_playwright() as pw:
    browser = pw.chromium.launch(headless=True, executable_path=str(edge))
    errors = []

    def open_page(path):
        page = browser.new_page(viewport={"width":width, "height":height},has_touch=True,timezone_id="Asia/Shanghai")
        if path.parent == hud:
            page.clock.install(time="2026-12-31T15:59:00Z")
            page.clock.pause_at("2026-12-31T15:59:30Z")
        page.on("pageerror", lambda error: errors.append(str(error)))
        page.add_init_script("""window.sent=[];let latest,inspected;
        window.alifeWindow={
          postMessage(m){
            sent.push(m);
            if(m.type==='inspect'){
              inspected=m.id;
              if(inspected&&!window.delayInspect)queueMicrotask(()=>receive(latest));
            }
          },
          onMessage(f){window.receive=msg=>{
            if(msg.type!=='state'||!document.getElementById('entities'))return f(msg);
            latest=msg;
            f({...msg,objects:msg.objects.map(obj=>obj.id===inspected?obj:{...obj,profile:null})});
          }}
        };""")
        page.goto(path.as_uri())
        assert page.evaluate("typeof snapDesktop==='function'")
        return page

    page = open_page(resources/"Desktop/index.html")
    page.add_style_tag(path=workspace/"Sources/Alife.Client/Alife.Client/wwwroot/alife-theme.css")
    assert page.locator("#dock").count() == 0
    first, second = patch("first", 307, 327), patch("second", 577, 330)
    hen = entity("hen","鸡","../Icons/chicken-walk-0.png",526,496,"animal",48,32,action=True)
    pot = entity("pot","种有小麦的花盆","../Icons/wheat-stage2.png",192,198,"plant",58,46,
                 action=True,pot=dict(vessel="soil",planted=True,water=55,trim=3))
    table = entity("table","桌子","🪵",530,140,"furniture",56,34)
    egg = entity("egg","鸡蛋","🥚",685,190,"item",40,40)
    gardening=[("tend","照料","need-care"),("water","浇水","watering-can")]
    comfort=[("comfort","安抚","need-care")]
    pot["profile"] = profile("种植 · 花盆",actions=gardening)
    hen["profile"] = profile("养殖",actions=comfort)
    state = dict(type="state",scene="desktop",objects=[first,second,hen,pot,table,egg])
    assert last(page, "viewport") == dict(type="viewport", width=width, height=height)
    # The native sprite does not forward unpressed mouse moves. Only active pet jobs get a WebView hit area.
    task = dict(table, native=True, progress=dict(total=300, remaining=240, ticket="oak"))
    natural = dict(hen, native=True)
    send(page,dict(state,objects=[task,natural]))
    assert page.locator(".meter").count()==1 and page.locator(".assistable").count()==1
    assert len(last(page,"regions")["areas"])==1
    page.mouse.move(506,140)
    page.mouse.move(552,140,steps=5)
    page.wait_for_timeout(120)
    assert page.evaluate("sent.every(m=>m.type!=='assist')")
    page.mouse.move(508,140,steps=4)
    assert last(page,"assist")==dict(type="assist",id="table",scene="desktop",ticket="oak")
    page.mouse.down()
    page.mouse.move(548,140,steps=4)
    page.mouse.move(508,140,steps=4)
    page.mouse.up()
    assert last(page,"move")["id"]=="table"
    send(page,dict(state,objects=[table,natural]))
    assert page.locator(".meter").count()==0 and page.locator(".assistable").count()==0
    for x in [549,506,542,511]:
        page.mouse.move(x,140,steps=3)
    assert page.evaluate("sent.filter(m=>m.type==='assist').length") == 1
    page.evaluate("sent.length=0")
    native = [dict(first, native=True), dict(second, native=True)]
    send(page, dict(state, objects=native))
    assert last(page, "regions")["areas"] == []
    assert not page.locator("[data-id=first] img").is_visible()

    def pointer(kind, target, x, y, button=0, touch=False):
        send(page, dict(type="pointer", kind=kind, id=target, x=x, y=y, button=button, touch=touch))

    menu = page.locator("#actions")

    def check_menu(obj, screenshot):
        assert menu.is_visible() and menu.get_attribute("data-target")==obj["id"]
        assert page.locator("#entityName").inner_text()==obj["name"]
        assert page.locator("#category").text_content()==obj["profile"]["category"]
        assert page.locator("#entityStats progress").evaluate_all("els=>els.map(el=>[el.value,el.max])")==[
            [s["value"],s["max"]] for s in obj["profile"]["stats"]]
        assert menu.evaluate("""el=>{
            const r=el.getBoundingClientRect();
            return r.left>=0 && r.right<=innerWidth && r.top>=0 && r.bottom<=innerHeight && el.scrollWidth<=el.clientWidth;
        }""")
        box = menu.bounding_box()
        assert any(0<=box["x"]-x<1 and 0<=box["y"]-y<1 and w>=box["width"] and h>=box["height"]
                   for x,y,w,h in last(page,"regions")["areas"])
        menu.screenshot(path=output/f"menu-{screenshot}.png",omit_background=True)

    pointer("Down", "second", 577, 330)
    pointer("Move", "second", 360, 330)
    assert page.locator("#ghost img").is_visible()
    pointer("Up", "second", 360, 330)
    moved = last(page, "move")
    assert moved["x"]*width == 355 and moved["pointerX"]*width == 360
    for obj in native:
        for event in ("Down","Up"):
            pointer(event, obj["id"], obj["x"]*width, obj["y"]*height)
    assert menu.is_hidden() and page.locator("#hint").is_hidden()
    pointer("Down", "second", 577, 330)
    pointer("Move", "second", 597, 366)
    assert page.locator("#ghost .entity").count() == 2
    pointer("Cancel", "second", 597, 366)
    assert page.locator("#ghost").count() == 0 and last(page,"move") == moved
    pointer("Down", "second", 577, 330)
    pointer("Move", "second", 597, 366)
    pointer("Up", "second", 597, 366)
    assert len(last(page,"move")["members"]) == 2
    pointer("Down", "first", 307, 327, button=2)
    assert page.locator("#actions").is_visible() and len(last(page, "regions")["areas"]) == 1
    page.locator("#dismiss").click()
    pointer("Down", "second", 577, 330, touch=True)
    page.wait_for_timeout(560)
    pointer("Up", "second", 577, 330, touch=True)
    assert page.locator("#actions").is_visible()
    page.locator("#dismiss").click()
    pointer("Down","first",307,327,touch=True)
    pointer("Cancel","first",307,327,touch=True)
    pointer("Down","second",577,330,touch=True)
    pointer("Move","second",592,330,touch=True)
    page.wait_for_timeout(550)
    assert menu.is_hidden() and page.locator("#ghost").is_visible()
    pointer("Cancel","second",592,330,touch=True)
    pointer("Down","first",307,327,button=2)
    send(page, dict(state, scene="empty", objects=[]))
    assert menu.is_hidden() and not last(page,"regions")["areas"]
    page.evaluate("sent.length=0")
    send(page, state)
    assert page.locator(".entity").count() == 6
    surface = page.locator("[data-id=pot] .surface").bounding_box()
    assert (surface["x"] + surface["width"]/2, surface["y"] + surface["height"]/2) == (192, 183)
    crop = page.locator("[data-id=pot] .sprite img").bounding_box()
    assert (crop["x"]+crop["width"]/2, crop["y"]+crop["height"]-3) == (192,183)
    bottle = entity("bottle","水培花瓶","../Icons/hydro-pot.png",width,0,"plant",58,46,
                    action=True,pot=dict(vessel="hydro",planted=False,water=65,trim=0))
    send(page,dict(state,objects=[bottle]))
    bottle_art = page.locator(".pot.hydro")
    assert "hydro-pot.png" in bottle_art.evaluate("e=>getComputedStyle(e).backgroundImage")
    assert bottle_art.bounding_box()["x"] == width-58
    # Native pots and plants share one surface and hit target. WebView still paints their menu and drag copies.
    pots = [
        dict(pot,icon="../Icons/wheat-stage1.png"),
        dict(bottle,id="lotus",name="种有荷花的水培花瓶",icon="../Icons/lotus-stage1.png",
             pot=dict(bottle["pot"],planted=True)),
        dict(pot,id="empty",name="花盆",icon="../Icons/pot.png",pot=dict(pot["pot"],planted=False,trim=0)),
        bottle,
    ]
    pots = [dict(obj,x=(192+i*80)/width,y=198/height) for i,obj in enumerate(pots)]
    send(page,dict(state,objects=[dict(hen,x=pot["x"],y=pot["y"]),*pots,dict(table,x=pot["x"],y=pot["y"])]))
    assert page.evaluate("""document.elementsFromPoint(192,182)
        .filter(el=>el.matches('.entity,[data-kind=plant] .pot,[data-kind=plant] .sprite'))
        .map(el=>el.dataset.kind||el.className)""")==["animal","sprite","pot","plant","furniture"]
    send(page,dict(state,objects=[dict(obj,native=True) for obj in pots]))
    assert not last(page,"regions")["areas"]
    assert page.locator("#entities .pot:visible,#entities .sprite img:visible").count()==0
    pointer("Down","pot",192,198,button=2)
    assert page.locator("#entityIcon .pot").is_visible() and page.locator("#entityIcon .sprite img").is_visible()
    page.locator("#dismiss").click()
    for i,obj in enumerate(pots):
        for event in ("Down","Up"):
            pointer(event,obj["id"],192+i*80,198,touch=True)
    assert page.locator('#entities [aria-pressed=true]').count()==4
    pointer("Down","pot",192,198,touch=True)
    pointer("Move","pot",192,325,touch=True)
    assert page.locator("#ghost .pot:visible").count()==4 and page.locator("#ghost .pot.hydro:visible").count()==2
    assert page.locator("#ghost .sprite img:visible").count()==2
    page.screenshot(path=output/"plant-drag.png",clip=dict(x=150,y=245,width=325,height=115),omit_background=True)
    pointer("Cancel","pot",192,325,touch=True)
    assert page.locator("#ghost").count()==0
    send(page,dict(state,objects=[]))
    send(page,state)
    assert page.evaluate("document.elementFromPoint(20,220).closest('.entity')===null")
    assert all(w*h < width*height*.12 for x,y,w,h in last(page,"regions")["areas"])

    areas=last(page,"regions")["areas"]
    hen["need"]="../Icons/wheat.png"
    pot["need"]="../Icons/need-water.png"
    send(page,state)
    assert page.locator(".need").count()==2
    assert all(not text for text in page.locator(".need").all_inner_texts())
    assert page.locator("[data-id=hen] .need img").get_attribute("src")==hen["need"]
    assert page.locator("[data-id=pot] .need img").get_attribute("src")==pot["need"]
    assert page.locator(".need").first.evaluate("e=>getComputedStyle(e).pointerEvents")=="none"
    assert last(page,"regions")["areas"]==areas
    page.wait_for_function("Array.from(document.images).every(i=>i.complete && i.naturalWidth)")
    page.screenshot(path=output/"care.png",omit_background=True)
    send(page,dict(state,objects=[dict(hen,x=0,y=0,need="../Icons/need-mood.png"),dict(pot,x=1,y=0)]))
    for bubble in page.locator(".need").all():
        box=bubble.bounding_box()
        assert box["x"]>=0 and box["x"]+box["width"]<=width and box["y"]>=0
    hen.pop("need");pot.pop("need")
    send(page,state)
    assert page.locator(".need").count()==0

    # Adjoining edges and overlapping furniture connect. A corner or a gap does not.
    tiles=[patch(str(i),240+48*i,300) for i in range(3)]
    room=dict(state,objects=tiles+[dict(table,x=288/width,y=300/height,icon="../Icons/table.png"),
                                 patch("corner",384,348),patch("gap",240,350)])
    send(page,room)
    pressed=page.locator("#entities [aria-pressed=true]")
    start=page.locator('[data-id="0"]')
    end=page.locator('[data-id="2"]')
    start.dblclick()
    assert pressed.count()==4 and page.locator("#actions").is_hidden()
    assert not page.evaluate("sent.some(m=>['take','interact'].includes(m.type))")
    page.locator("[data-id=gap]").click()
    assert pressed.count()==5
    page.wait_for_timeout(460)
    page.locator("[data-id=gap]").click()
    send(page,room)
    assert pressed.count()==4
    drag_to(page,end,(930,610))
    assert page.locator("#ghost .entity").count()==4
    page.screenshot(path=output/"move-selection.png",omit_background=True)
    page.mouse.move(10,10)
    page.mouse.up()
    group=last(page,"move")["members"]
    assert {m["id"] for m in group}=={"0","1","2","table"}
    assert all(abs((m["x"]-m["fromX"])*width+216)<.01 and abs((m["y"]-m["fromY"])*height+276)<.01 for m in group)
    start.dblclick()
    assert pressed.count()==0
    start.click()
    end.click()
    assert pressed.count()==2
    drag_to(page,start,(600,320))
    send(page,dict(room,scene="other"))
    page.mouse.up()
    assert pressed.count()==0 and page.locator("#ghost").count()==0
    assert page.evaluate("sent.filter(m=>m.members).length")==1
    page.mouse.move(240,300)
    page.mouse.down()
    page.wait_for_timeout(550)
    page.mouse.up()
    assert pressed.count()==1 and page.locator("#actions").is_hidden()
    page.wait_for_timeout(460)
    start.click()
    assert pressed.count()==0
    touch=page.context.new_cdp_session(page)
    touch.send("Input.dispatchTouchEvent",dict(type="touchStart",touchPoints=[dict(x=240,y=300)]))
    page.wait_for_timeout(600)
    touch.send("Input.dispatchTouchEvent",dict(type="touchEnd",touchPoints=[]))
    assert page.locator("#actions").is_visible() and pressed.count()==0
    page.locator("#dismiss").click()
    touch.send("Input.dispatchTouchEvent",dict(type="touchStart",touchPoints=[dict(x=240,y=300)]))
    touch.send("Input.dispatchTouchEvent",dict(type="touchCancel",touchPoints=[]))
    page.wait_for_timeout(550)
    assert menu.is_hidden() and pressed.count()==0

    # Snap pieces of different sizes together, then drag from the end of the chain.
    row=[entity("clay","黏土堆","../Icons/clay-pile.png",180,258,"item",76,60,True),
         entity("stump","树桩","../Icons/stump.png",540,264,"item",68,48,True),
         entity("grass1","草丛","../Icons/tuft.png",680,258,"item",76,60,True),
         entity("grass2","草丛","../Icons/tuft.png",820,258,"item",76,60,True)]
    line=dict(state,objects=row)
    send(page,line)
    for obj,x,y in zip(row[1:],[252,324,400],[264,258,258]):
        moved=verify_drop(page,page.locator(f'[data-id={obj["id"]}]'),(x+4,y),(x,y))
        obj.update(x=moved["x"],y=moved["y"])
        send(page,line)
    page.locator("[data-id=stump]").dblclick()
    assert pressed.count()==4
    drag_to(page,page.locator("[data-id=grass2]"),(720,398))
    page.screenshot(path=output/"snapped-row.png",clip=dict(x=110,y=200,width=680,height=260),omit_background=True)
    page.mouse.up()
    moved=last(page,"move")["members"]
    assert len(moved)==4
    assert all(abs((m["x"]-m["fromX"])*width-320)<.01 and abs((m["y"]-m["fromY"])*height-140)<.01 for m in moved)

    # The lamp is submitted first. Its foot overlaps the tabletop by 8px, off center.
    stand=entity("stand","床头柜","../Icons/nightstand.png",350,319.5,"surface",44,39)
    lamp=entity("lamp","床头灯","../Icons/bedside-lamp.png",550,310,"furniture",31,44)
    bedside=dict(state,objects=[lamp,stand])
    send(page,bedside)
    point=(354,286)
    moved=verify_drop(page,page.locator("[data-id=lamp]"),point,point)
    lamp.update(x=moved["x"],y=moved["y"])
    send(page,bedside)
    assert page.evaluate("document.elementFromPoint(354,305).closest('[data-id]').dataset.id")=="lamp"
    assert page.evaluate("document.elementFromPoint(354,324).closest('[data-id]').dataset.id")=="stand"
    page.locator("[data-id=stand]").dblclick()
    assert pressed.count()==2

    station=entity("station","熔炉","../Icons/furnace.png",520,430,"furniture",100,110,action=True)
    station["hint"]="铁矿石 + 煤炭 → 铁锭 · 2小时\n铜矿石 + 煤炭 → 铜锭 · 1小时30分钟"
    station["profile"]=profile("家具 · 工坊",details=[("配方","共2种")],icons={"铁锭":"iron-bar","铜锭":"copper-bar","饮用水":"water"})
    station["recipes"]=[dict(materials=["铁矿石"],extra="煤炭",product="铁锭",minutes=120,quantity=1),
                        dict(materials=["铜矿石"],extra="煤炭",product="铜锭",minutes=90,quantity=1)]
    smithing=dict(state,objects=[station])
    send(page,smithing)
    page.locator("[data-id=station]").click(button="right")
    assert page.locator(".recipes>div").count()==2
    assert "铁矿石 + 煤炭" in page.locator(".recipes").inner_text()
    assert "1小时30分" in page.locator(".recipes").inner_text()
    assert page.locator("#entityChoices button").count()==0
    check_menu(station,"recipe")
    station["recipes"]=[]
    station["profile"]["details"]=[dict(label="成品",value="铁锭"),dict(label="状态",value="可收取")]
    send(page,smithing)
    assert page.locator(".working").count()==1
    station["need"]="../Icons/iron-bar.png"
    send(page,smithing)
    assert page.locator(".working").count()==0
    assert page.locator(".need img").get_attribute("src")==station["need"]
    page.locator("[data-id=station]").click(button="right")
    assert "可收取" in page.locator("#entityDetails").inner_text()
    assert page.locator("#entityChoices").is_hidden()
    kiln = dict(station,id="kiln",name="窑炉",icon="../Icons/kiln.png",need=None,
                recipes=[dict(materials=["木材"],extra="煤炭",product="烘干木料",minutes=2160,quantity=12)],
                profile=profile("家具 · 工坊",icons={"烘干木料":"woodpile","饮用水":"water"}))
    kiln_state = dict(smithing,objects=[kiln])
    send(page,kiln_state)
    page.locator("[data-id=kiln]").click(button="right")
    assert "木材 ×12 + 煤炭" in page.locator(".recipes").inner_text()
    assert page.locator(".recipes button").count()==0
    check_menu(kiln,"kiln")
    page.wait_for_timeout(500)
    send(page,state)

    # HUD bag -> empty desktop near the first tile. Both pages use VirtualWorld's script.
    panel = open_page(hud/"index.html")
    panel.locator("#dockButton").click()
    icon = icon_url("grass")
    avatar = icon_url("rabbit")
    size = dict(width=48,height=48)
    worlds = {"desktop":"主人的桌面","home:真央":"真央的家","management:forest":"森林","management:mine":"矿洞","management:beach":"海岸"}
    inventory = dict(type="state",scene="desktop",worlds=worlds,actor="真央",
        environment=dict(light=100,humidity=50),resources=None,tasks=[],
        people=[dict(name="真央",avatar=avatar)],needs=dict(satiety=80,hydration=70,cleanliness=92,energy=84),
        items=[dict(name="草地",icon=icon,quantity=2,id=None,size=size)],objects=[],
        drops=[dict(first,icon=icon,size=size,pickup=True,menu=True,title="草地")])
    inventory["items"][0]["tags"]=["地块","养殖"]
    inventory["items"].append(dict(name="胡萝卜种子",icon=icon_url("carrot-seed"),quantity=1,size=size,id=None,tags=["种植","种子"]))
    inventory["catalog"]=[dict(name="床",tags=["家具","睡眠"]),dict(name="椅子",tags=["家具","座椅"]),dict(name="鸡",tags=["养殖"])]
    inventory["drops"][0]["tags"]=["地块"]
    send(panel,inventory)
    panel.locator("#bagTag").click(trial=True)
    clock = panel.locator("#worldClock")
    environment = panel.locator("#worldEnvironment")
    stock = panel.locator("#worldResources")
    assert clock.is_hidden()
    assert panel.locator("#roleBanner img").get_attribute("src")==avatar
    assert environment.is_hidden() and stock.is_hidden()
    panel.select_option("#bagTag","地块")
    assert panel.locator("#dockSlots [aria-label='胡萝卜种子']").count()==0
    send(panel,inventory)
    assert panel.input_value("#bagTag")=="地块"
    bag_item = panel.locator("#dockSlots [aria-label='草地']")
    bag_item.hover()
    verify_drop(panel,bag_item,(361,321),(355,327),"place")
    assert last(panel,"place")["item"]=="草地"
    assert last(panel,"regions")["targets"][0]["actor"]=="真央"

    send(panel,dict(inventory,
        items=[dict(name="床头灯",icon=icon_url("bedside-lamp"),quantity=1,size=dict(width=31,height=44),id=None,tags=["家具"])],
        drops=[dict(stand,icon=icon_url("nightstand"),size=dict(width=44,height=39),menu=True,tags=["家具","柜架","台面"])]))
    verify_drop(panel,panel.locator("#dockSlots [aria-label='床头灯']"),point,point,"place")
    send(panel,inventory)

    panel.locator("#add").click()
    panel.select_option("#grantTag","家具")
    assert panel.locator("#grantItem option").all_text_contents()==["选择物品","床","椅子"]
    panel.select_option("#grantItem","床")
    panel.locator("#grant button").click()
    assert last(panel,"grant")["item"]=="床"
    panel.locator("#roleBack").click()
    help_panel=panel.locator("#gestureHelp")
    assert help_panel.is_visible()
    help_panel.locator("summary").click()
    assert "拖动" in help_panel.inner_text()
    panel.wait_for_timeout(350)
    panel.locator("#dock").screenshot(path=output/"gestures.png",omit_background=True)
    help_panel.locator("summary").click()
    panel.select_option("#sceneTag","地块")
    assert panel.locator("#dockItems [aria-label='草地']").count()==1

    def check_layout(name):
        panel.locator("#dock").screenshot(path=output/f"hud-{name}.png",animations="disabled",omit_background=True)
        assert panel.locator("#dock, #dockPanel, #worldTime, #worldTasks, #worldEnvironment, #worldResources, #fold").evaluate_all("""
          elements=>elements.every(el=>{
            const r=el.getBoundingClientRect();
            return r.left>=0 && r.right<=innerWidth && r.top>=0 && r.bottom<=innerHeight && el.scrollWidth<=el.clientWidth+1;
          })""")

    def check_overview(data, status=None):
        scene, values, supply = data["scene"], data["environment"], data["resources"]
        light, humidity = values["light"], values["humidity"]
        assert panel.locator("#currentWorldName").inner_text()==worlds[scene]
        assert environment.is_visible() and "局部灯光" in environment.get_attribute("title")
        assert environment.locator("b").all_text_contents()==[str(light),str(humidity)]
        assert environment.locator("progress").evaluate_all("els=>els.map(e=>[e.value,e.max])")==[[light,100],[humidity,100]]
        assert stock.is_visible()==(supply is not None)
        if supply:
            assert stock.locator("span").all_text_contents()==[f"资源 {supply['count']} / {supply['limit']}",status]
        check_layout(scene.removeprefix("management:").split(":")[0])

    check_overview(inventory)
    assert "时间" in panel.locator("#hudOverview .hud-group#worldTime h3").inner_text()
    assert clock.is_visible() and clock.text_content()=="2026/12/31 23:59"
    person = panel.locator("#dockAvatars button")
    assert person.locator("img").get_attribute("src")==avatar
    tile = panel.locator("#dockItems [aria-haspopup=menu]")
    tile.click()
    assert panel.locator("#notice").is_hidden()
    tile.click(button="right")
    request = last(panel,"entityMenu")
    assert request["scene"]=="desktop" and request["id"]=="first"
    send(page,dict(request,scene="other"))
    send(page,dict(request,id="gone"))
    assert menu.is_hidden()
    send(page,request)
    assert menu.is_visible() and menu.get_attribute("data-target")=="first"
    page.locator("#dismiss").click()
    panel_touch = panel.context.new_cdp_session(panel)
    tile_box = tile.bounding_box()
    point = dict(x=tile_box["x"]+12,y=tile_box["y"]+12)
    panel_touch.send("Input.dispatchTouchEvent",dict(type="touchStart",touchPoints=[point]))
    panel.clock.fast_forward(400)
    panel_touch.send("Input.dispatchTouchEvent",dict(type="touchEnd",touchPoints=[]))
    assert panel.evaluate("sent.filter(m=>m.type==='entityMenu').length")==2
    box = person.bounding_box()
    drag_to(panel,panel.locator("#dockItems [data-drag]"),(box["x"]+box["width"]/2,box["y"]+box["height"]/2))
    panel.mouse.up()
    taken = last(panel,"take")
    target, = last(panel,"regions")["targets"]
    assert taken["id"]=="first" and target["actor"]=="真央"
    assert target["left"]<=taken["x"]<=target["right"] and target["top"]<=taken["y"]<=target["bottom"]
    person.click()
    assert panel.locator("#itemEditor").is_hidden()
    bag_item.click()
    panel.locator("#more").click()
    assert last(panel,"quantity")==dict(type="quantity",scene="desktop",actor="真央",item="草地",id=None,expected=2,quantity=3)
    panel.locator("#roleBack").click()

    def visit(scene, light, humidity, items, stock_info=None, status=None, tasks=()):
        panel.locator("#worldSelect").click()
        assert clock.is_hidden() and panel.locator("#worldTasks").is_hidden()
        panel.locator(f"#worldChoices button[title='{worlds[scene]}']").click()
        assert last(panel,"view")["id"]==scene
        data = dict(type="state",scene=scene,worlds=worlds,actor=None,people=[],objects=[],tasks=tasks,
            drops=[dict(id=asset,name=name,icon=icon_url(asset)) for name,asset in items],
            environment=dict(light=light,humidity=humidity),resources=stock_info)
        send(panel,data)
        assert panel.locator("#dockAvatars .scene-empty").is_visible() and not last(panel,"regions")["targets"]
        check_overview(data,status)
        return data

    def check_daylight(minutes,phase):
        bar = panel.locator("#worldDaylight[role=progressbar]")
        assert bar.get_attribute("data-phase")==phase and int(bar.get_attribute("aria-valuenow"))==minutes
        assert bar.get_attribute("aria-valuetext")==clock.locator("b").text_content()
        assert bar.locator(".day-sun").is_visible()==(phase!="night")
        assert bar.locator(".day-moon").is_visible()==(phase=="night")
        assert bar.locator(".day-marker").evaluate("""el=>{
            const track=el.parentNode.getBoundingClientRect(), marker=el.getBoundingClientRect();
            return marker.left>=track.left-1 && marker.right<=track.right+1;
        }""")

    # The native scene supplies tasks in deadline order, independent of the item order.
    now = panel.evaluate("Math.floor(Date.now()/1000)")
    forest = [("苹果树","apple-tree"),("橡树","oak"),("橡树苗","oak-sapling"),("风车","windmill"),
              ("烤箱","oven"),("熔炉","furnace"),("纺车","spinning-wheel"),("工作台","workbench")]
    jobs = [dict(id=asset,label=label,at=now+delay) for asset,label,delay in [
        ("oak","砍伐橡树",45),("windmill","制作面粉",180),("spinning-wheel","制作麻线",1200),
        ("furnace","制作铁锭",3600),("oven","面包出炉",8100),("workbench","制作木屋框架",25200)]]
    visit("management:forest",75,65,forest,dict(count=3,limit=10,nextAt=now+90),"明天 00:01 补充",jobs)
    count = panel.locator("#worldTaskCount")
    rows = panel.locator("#worldTasks li:visible")
    check_daylight(1439,"night")
    assert rows.count()==1 and str(len(jobs)) in count.inner_text()
    assert rows.first.locator("img").get_attribute("src")==icon_url("oak")
    assert "不到1分钟" in rows.first.inner_text() and "00:00:15" in rows.first.get_attribute("title")
    count.click()
    assert rows.locator("span").all_text_contents()==[job["label"] for job in jobs]
    check_layout("tasks")
    rows.last.scroll_into_view_if_needed()
    assert rows.last.evaluate("row=>row.getBoundingClientRect().bottom<=row.parentNode.getBoundingClientRect().bottom+1")
    count.click()
    assert rows.count()==1
    panel.set_viewport_size({"width":320,"height":480})
    count.click()
    check_layout("tasks-mobile")
    # Daylight, date, task and refill label must update without another state message.
    panel.clock.fast_forward(30_000)
    assert clock.text_content()=="2027/01/01 00:00" and "今天 00:01 补充" in stock.inner_text()
    check_daylight(0,"night")
    assert "今天" in rows.first.get_attribute("title")
    panel.clock.fast_forward(15_000)
    assert "待结算" in rows.first.inner_text()
    panel.clock.fast_forward(45_000)
    assert "待结算" in stock.inner_text()
    mine = visit("management:mine",0,80,[("铜矿脉","copper-vein"),("洞鼠","mouse")],
                 dict(count=2,limit=6,nextAt=now+86400),"今天 23:59 补充")
    assert rows.count()==0 and count.is_hidden() and panel.locator("#worldTasks").is_hidden()
    send(panel,dict(mine,tasks=[dict(id="copper-vein",label="开采铜矿脉",at=now+120)]))
    assert rows.count()==1 and "开采铜矿脉" in rows.first.inner_text()
    send(panel,dict(mine,resources=dict(count=2,limit=6,nextAt=now+3*86400)))
    assert "01/03 23:59 补充" in stock.inner_text()
    send(panel,dict(mine,resources=dict(count=2,limit=6,nextAt=None)))
    assert "待结算" in stock.inner_text()
    coast = [("椰子树","palm"),("贝壳","shell"),("海螺","conch"),("螃蟹","crab"),("海星","starfish"),("浮木","driftwood")]
    visit("management:beach",100,90,coast,dict(count=6,limit=6,nextAt=None),"已满")
    panel.set_viewport_size({"width":240,"height":320})
    visit("home:真央",100,50,[])
    panel.locator("#fold").click()
    panel.locator("#dockPanel").wait_for(state="hidden")
    assert last(panel,"expand")["open"] is False and not last(panel,"regions")["targets"]
    panel.clock.fast_forward(60_000)
    panel.locator("#dockButton").click()
    send(panel,inventory)
    assert panel.locator("#hudRole").is_visible()
    panel.locator("#roleBack").click()
    assert clock.is_visible() and clock.text_content()=="2027/01/01 00:02"
    for hour,phase in [(5,"dawn"),(12,"day"),(18,"dusk"),(19,"night")]:
        panel.clock.fast_forward(hour*3600000-panel.evaluate("Date.now()-new Date().setHours(0,0,0,0)"))
        check_daylight(hour*60,phase)
        if phase=="day":
            check_layout("noon")

    # Ground -> ground. Displace off the edge mid-drag to release the snap.
    moving = page.locator("[data-id=second]")
    ghost = drag_to(page,moving,(360,330))
    assert (ghost["x"],ghost["y"],ghost["width"],ghost["height"])==(331,303,48,48)
    page.mouse.move(387,343)
    assert page.locator("#ghost").bounding_box()["x"]==363
    page.mouse.move(359,331)
    page.mouse.up()
    move = last(page,"move")
    assert (move["pointerX"]*width,move["pointerY"]*height)==(359,331)
    second.update(x=move["x"],y=move["y"])
    send(page,state)
    left = page.locator("[data-id=first] img").bounding_box()
    right = moving.locator("img").bounding_box()
    assert left["x"]+left["width"]==right["x"] and left["y"]==right["y"]
    verify_drop(page,moving,(308,378),(307,375))
    verify_drop(page,moving,(615,421),(615,421))
    verify_drop(page,page.locator("[data-id=hen]"),(257,329),(259,327))
    verify_drop(page,page.locator("[data-id=table]"),(307,283),(307,286))
    verify_drop(page,page.locator("[data-id=pot]"),(307,373),(307,327+24+23))
    count = page.evaluate("sent.filter(m=>m.type==='move').length")
    drag_to(page,moving,(425,250))
    page.evaluate("document.dispatchEvent(new PointerEvent('pointercancel',{pointerId:drag.pointer}))")
    page.mouse.up()
    assert page.evaluate("sent.filter(m=>m.type==='move').length")==count

    def inspect_only(target):
        page.locator(f"[data-id={target}]").click(button="right")
        assert menu.is_visible() and menu.locator("button:not(#dismiss),select").count()==0
        page.locator("#dismiss").click()

    inspect_only("egg")
    plant = page.locator("[data-id=pot]")
    plant.hover()
    assert page.locator("#hint").is_hidden()
    plant.click(button="right")
    assert "水分 55" in page.locator("#hint").inner_text()
    page.locator("[data-command=water]").click()
    assert last(page,"player")==dict(type="player",action="water",id="pot",revision=0,scene="desktop")
    page.locator("#dismiss").click()
    page.locator("[data-id=hen]").click(button="right")
    page.locator("[data-command=comfort]").click()
    assert last(page,"player")==dict(type="player",action="comfort",id="hen",revision=0,scene="desktop")
    page.locator("#dismiss").click()
    frames = [f"../Icons/chicken-feed-{i}.png" for i in range(4)]
    send(page,dict(type="effect",effect=dict(id="hen",worldId="desktop",action="feed",frames=frames)))
    page.wait_for_function("document.querySelector('[data-id=hen] img').src.endsWith('chicken-feed-1.png')")
    page.wait_for_function("activeEffects.size===0")
    assert page.locator("[data-id=hen] img").get_attribute("src")==hen["icon"]
    send(page,dict(type="effect",effect=dict(id="pot",worldId="desktop",action="water",frames=[])))
    assert page.locator("[data-id=pot] .fx").count()==3
    send(page,dict(type="effect",effect=dict(id="hen",worldId="desktop",action="walk",frames=[])))
    hen.update(x=261/width,y=332/height)
    send(page,state)
    page.wait_for_function("regionTimer===0&&activeEffects.size===0")
    assert page.locator("[data-id=hen]").bounding_box()["x"]==237
    initial = page.evaluate("sent.length")
    page.wait_for_timeout(200)
    assert page.evaluate("sent.length")==initial

    def check_furniture_art(obj, *overlays):
        item = page.locator(f"[data-id={obj['id']}]")
        assert item.locator(".occupant,.avatar").count()==0
        assert item.locator("img").evaluate_all("images=>images.map(i=>i.getAttribute('src'))")==[obj["icon"], *overlays]

    sofa=entity("sofa","沙发","../Icons/sofa.png",315,290,"furniture",112,90,action=True)
    sofa["rest"]=dict(action="坐下",actor=None)
    state.update(objects=[sofa])
    send(page,state)
    inspect_only("sofa")
    sofa["rest"].update(actor="真央",showSprite=True)
    send(page,state)
    inspect_only("sofa")
    check_furniture_art(sofa,"../Icons/rest-sit.png")
    assert page.locator(".rest-pose").is_visible()
    sofa["rest"]["showSprite"]=False
    send(page,state)
    check_furniture_art(sofa)
    assert page.locator(".rest-pose").count()==0
    sofa["rest"]["staged"]=True
    send(page,state)
    staged=page.locator("[data-id=sofa]")
    assert staged.locator(".sprite").is_hidden() and staged.locator(".occupant").count()==0
    drag_to(page,staged,(445,300))
    assert page.locator("#ghost .sprite").is_visible()
    page.mouse.up()
    sofa["rest"].update(actor=None,staged=False)
    send(page,state)
    assert staged.locator(".sprite").is_visible()
    bed=entity("bed","床","../Icons/bed.png",400,300,"furniture",81,96,action=True)
    bed["rest"]=dict(action="睡觉",actor="真央",showSprite=True)
    send(page,dict(state,objects=[bed]))
    check_furniture_art(bed,"../Icons/rest-sleep.png",bed["icon"])
    page.locator(".rest-pose").wait_for(state="visible")
    page.locator(".quilt").wait_for(state="visible")
    tub=entity("tub","浴缸","../Icons/bathtub.png",400,300,"furniture",112,72,action=True)
    tub["rest"]=dict(action="泡澡",actor=None,showSprite=False)
    state.update(objects=[tub])
    send(page,state)
    inspect_only("tub")
    tub["rest"].update(actor="真央",showSprite=True)
    send(page,state)
    assert page.locator(".wash").is_visible()
    check_furniture_art(tub,"../Icons/rest-sleep.png")
    tub["rest"]["actor"]="其他"
    send(page,state)
    check_furniture_art(tub,"../Icons/rest-sleep.png")
    inspect_only("tub")
    tub["rest"].update(actor=None,showSprite=False)
    send(page,state)
    assert page.locator(".wash,.occupant,.rest-pose").count()==0
    oak = entity("oak","橡树","../Icons/oak.png",380,290,"tree",152,148,action=True)
    state.update(scene="management:forest",objects=[oak])
    send(page,state)
    inspect_only("oak")
    support = entity("beam","挂灯矿架","../Icons/lit-support.png",440,305,"furniture",160,146,action=True)
    state.update(scene="management:mine",objects=[support])
    send(page,state)
    beam = page.locator("[data-id=beam]")
    glow = "el=>getComputedStyle(el.querySelector('.sprite'),'::before').backgroundImage"
    assert "radial-gradient" in beam.evaluate(glow)
    lights=[dict(support,id=str(i),name=name,native=True) for i,name in enumerate(("矿灯","挂灯矿架","落地灯","壁炉"))]
    send(page,dict(state,objects=lights))
    assert all(light.evaluate(glow)=="none" for light in page.locator("#entities .native").all())
    send(page,state)
    inspect_only("beam")
    support.update(name="矿架",icon="../Icons/support.png")
    send(page,state)
    assert beam.evaluate(glow)=="none"
    inspect_only("beam")
    trap = entity("trap","陷阱","../Icons/trap.png",264,430,"furniture",68,64,action=True)
    rabbit = entity("rabbit","兔子","../Icons/rabbit.png",428,430,"animal",46,38,action=True)
    state.update(scene="management:forest",objects=[trap,rabbit])
    send(page,state)
    inspect_only("trap")
    trap.update(bait="../Icons/carrot.png")
    send(page,state)
    assert page.locator(".bait").is_visible()
    rabbit.update(x=trap["x"],y=trap["y"],icon="../Icons/rabbit-caught.png")
    trap.update(bait=None)
    state.update(objects=[rabbit])
    send(page,state)
    assert page.locator(".bait").count()==0
    inspect_only("rabbit")
    state.update(objects=[trap])
    send(page,state)
    assert page.locator("[data-id=trap]").is_visible()
    state.update(scene="management:beach",objects=[])
    send(page,state)
    assert last(page,"regions")["areas"]==[]
    assert page.locator(".entity").count()==0
    page.set_viewport_size({"width":390,"height":720})
    state.update(objects=[first,second])
    send(page,state)
    assert page.locator(".entity").count()==2

    # A player can tend without a character. Repeated state messages must preserve the button under a finger.
    wheat = dict(pot,x=.04,y=.53,profile=profile("种植 · 花盆",
        [("水分",55,100),("肥力",60,100),("品质",8,12),("光照",100,100),("湿度",90,100)],
        [("阶段","第2阶段 · 距成熟约12小时"),("照料","每日1次 · 本轮待照料 · 本轮剩余2小时"),("水分","适宜"),("环境","周围2株，舒适")],
        gardening))
    state.update(objects=[wheat])
    send(page,state)
    page.evaluate("window.delayInspect=true")
    plant.click(button="right")
    assert menu.is_hidden() and last(page,"inspect")["id"]=="pot"
    page.evaluate("window.delayInspect=false")
    send(page,state)
    assert page.locator("#entityControls,#actor,#approach,#take").count()==0
    check_menu(wheat,"plant")
    assert page.locator("#entityIcon .pot").is_visible() and page.locator("#entityIcon .sprite").is_visible()
    assert page.locator("#entityChoices button").all_text_contents()==["照料","浇水"]
    assert page.locator("[data-command=tend] img").get_attribute("src")=="../Icons/need-care.png"
    tend=page.locator("[data-command=tend]")
    tend.hover()
    page.mouse.down()
    send(page,state)
    page.mouse.up()
    assert last(page,"player")==dict(type="player",action="tend",id="pot",revision=0,scene=state["scene"])
    wheat["profile"].update(revision=1,playerActions=wheat["profile"]["playerActions"][1:])
    send(page,state)
    assert menu.is_visible() and tend.count()==0
    page.locator("[data-command=water]").click()
    assert last(page,"player")["revision"]==1
    wheat["profile"].update(revision=2)
    send(page,state)
    page.locator("[data-command=water]").click()
    assert last(page,"player")["revision"]==2
    page.locator("#dismiss").click()
    assert menu.is_hidden() and last(page,"inspect")["id"] is None
    page.evaluate("document.documentElement.dataset.theme='dark'")
    page.set_viewport_size({"width":240,"height":280})
    animal = dict(hen,native=True,x=1,y=1,profile=profile("动物 · 养殖",
        [("饱食",65,100),("心情",60,100),("健康",100,100)],
        [("成长","成年 · 今日待照料 · 距结算约12小时"),("食物","小麦或饲料"),("产物","鸡蛋、优质鸡蛋"),("栖息","草地 · 鸡舍 · 周围2只，舒适")],
        comfort))
    send(page,dict(state,objects=[animal]))
    pointer("Down","hen",221,265,button=2)
    check_menu(animal,"mobile-dark")
    assert page.locator("#entityIcon img").is_visible()
    assert menu.locator("[data-command]").all_text_contents()==["安抚"]
    scroll = page.locator("#entityBody")
    assert scroll.evaluate("el=>el.scrollHeight>el.clientHeight")
    scroll.hover()
    page.mouse.wheel(0,320)
    page.wait_for_function("document.getElementById('entityBody').scrollTop>0")
    check_menu(animal,"mobile-actions")
    page.locator("[data-command=comfort]").click()
    assert last(page,"player")["action"]=="comfort"
    page.set_viewport_size({"width":1080,"height":720})
    send(page,dict(state,objects=[animal]))
    check_menu(animal,"animal")
    send(page,dict(state,objects=[]))
    assert menu.is_hidden() and last(page,"regions")["areas"]==[]
    wood = dict(first,name="木地板",icon="../Icons/wood-floor.png",hint="木地板 × 1",profile=profile("地板"))
    send(page,dict(state,objects=[wood]))
    page.locator("[data-id=first]").click(button="right")
    assert page.locator("#hint").is_hidden()
    check_menu(wood,"floor")
    send(page,dict(state,objects=[animal]))
    pointer("Down","hen",221,265,button=2)
    page.evaluate("""() => {
        Object.defineProperty(document,'hidden',{configurable:true,value:true});
        document.dispatchEvent(new Event('visibilitychange'));
        delete document.hidden;
        document.dispatchEvent(new Event('visibilitychange'));
    }""")
    assert menu.is_visible()
    page.evaluate("""() => {
        Object.defineProperty(document,'hidden',{configurable:true,value:true});
        document.dispatchEvent(new Event('visibilitychange'));
    }""")
    menu.wait_for(state="hidden")
    assert menu.is_hidden() and last(page,"regions")["areas"]==[]
    assert not errors,errors
    browser.close()
    (output/"dom-result.json").write_text(json.dumps(dict(passed=True,bridge="mock",errors=errors)),encoding="utf8")
    print("PASS HUD clock, tasks, environment, resources, entity menus, placement, shared snap, real edges, pointer priority, free motion, cancellation, interactions, effects and scene cleanup.")
