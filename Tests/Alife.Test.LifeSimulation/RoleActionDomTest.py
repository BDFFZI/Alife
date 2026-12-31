"""Exercise the current role's HUD commands through the desktop page and a simulated bridge."""
import base64
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright

resources = Path(__file__).resolve().parents[2] / "Sources/Alife.Function/Alife.Function.VirtualWorld/Resources"
output = Path(sys.argv[1])
output.mkdir(parents=True, exist_ok=True)


def icon(asset):
    return "data:image/png;base64," + base64.b64encode((resources / f"Icons/{asset}.png").read_bytes()).decode()


def target(name, asset, actions=(), recipes=None):
    return dict(id=asset, name=name, icon=icon(asset), revision=12, recipes=recipes,
                actions=[dict(label=label, item=item, confirm=confirm) for label, item, confirm in actions])


def exercise(browser, width):
    mobile = width < 600
    page = browser.new_page(viewport={"width": width, "height": 540}, has_touch=mobile, is_mobile=mobile, reduced_motion="reduce")
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    page.add_init_script("""window.sent=[];window.alifeWindow={
        postMessage:m=>sent.push(m),onMessage:fn=>window.receive=fn
    }""")
    page.goto((resources / "DesktopWorld/index.html").as_uri())
    click = page.tap if mobile else page.click
    send = lambda data: page.evaluate("data=>receive(data)", data)
    requests = lambda: page.evaluate("sent.filter(m=>m.type==='roleAction')")
    if mobile:
        touch = page.context.new_cdp_session(page)
        def drag(selector, x, y):
            box = page.locator(selector).bounding_box()
            touch.send("Input.dispatchTouchEvent", dict(type="touchStart",
                touchPoints=[dict(x=box["x"]+box["width"]/2, y=box["y"]+box["height"]/2)]))
            touch.send("Input.dispatchTouchEvent", dict(type="touchMove", touchPoints=[dict(x=x, y=y)]))
            touch.send("Input.dispatchTouchEvent", dict(type="touchEnd", touchPoints=[]))
        drag("#dockButton", 1, 539)
        dock = page.locator("#dock").bounding_box()
        assert dock["x"] < 6 and dock["y"]+dock["height"] > 530 and page.is_hidden("#dockPanel")
    click("#dockButton")
    state = dict(type="state", scene="desktop", worlds=dict(mine="矿洞", desktop="主人的桌面", forest="森林"), people=[dict(name="橙")],
                 actor=None, drops=[], objects=[], items=[], needs=dict(satiety=55, hydration=70, cleanliness=62, energy=80))
    send(state)
    if mobile:
        drag("#worldSelect", width-1, 1)
        assert page.locator("#dock").bounding_box()["y"] < 8 and page.is_visible("#hudOverview")
    click("#worldSelect")
    assert page.locator("#worldChoices strong").all_inner_texts() == ["主人的桌面", "矿洞", "森林"]
    click("#worldBack")
    click("#dockAvatars button")
    assert page.evaluate("sent.filter(m=>m.type==='actor').at(-1).name") == "橙"
    stock = {"胡萝卜": 2, "木材": 5, "煤炭": 1, "斧头": 1}
    items = [dict(name=name, quantity=stock[name], icon=icon(asset)) for name, asset in
             [("胡萝卜", "carrot"), ("木材", "woodpile"), ("煤炭", "coal"), ("斧头", "axe")]]
    bed = target("床", "bed", [("睡觉", None, False)])
    tree = target("橡树", "oak", [("砍伐", "斧头", True)])
    kiln = target("窑炉", "furnace", recipes=[dict(product="烘干木料", materials=["木材"], quantity=12,
                                                minutes=2160, extra="煤炭", reusable=False)])
    state.update(actor="橙", items=items, roleActions=None)
    send(state)
    assert page.is_hidden("#roleActions")
    state["roleActions"] = dict(stock=stock, supplies=["胡萝卜"], targets=[bed, tree, kiln])
    send(state)
    click("#roleActions summary")
    selector = page.locator("#roleTarget")
    selector.locator("option").nth(1).wait_for(state="attached")
    assert selector.input_value() == "" and not requests()
    action = "#roleCommands button"
    done = dict(type="roleActionDone", actor="橙", scene="desktop")
    selector.select_option("bed")
    click(action)
    assert requests()[-1] == dict(type="roleAction", actor="橙", scene="desktop", id="bed", revision=12, item=None)
    assert page.is_disabled(action)
    send(done)
    selector.select_option("oak")
    click(action)
    assert len(requests()) == 1 and "确认" in page.inner_text(action)
    send(state)
    click(action)
    assert requests()[-1]["item"] == "斧头" and requests()[-1]["id"] == "oak"
    send(done)
    selector.select_option("furnace")
    assert page.is_disabled(action) and "缺木材 ×7" in page.inner_text(action)
    stock["木材"] = items[1]["quantity"] = 12
    kiln["revision"] = 13
    send(state)
    assert page.is_enabled(action) and "36小时" in page.inner_text(action)
    assert page.evaluate("[...document.querySelectorAll('#dockPanel,#roleActions,#roleCommands')].every(e=>e.scrollWidth<=e.clientWidth)")
    page.locator("#dock").screenshot(path=output / f"role-actions-{width}.png", omit_background=True)
    click(action)
    assert requests()[-1]["item"] == "木材" and requests()[-1]["revision"] == 13
    send(done)
    selector.select_option("supplies")
    click(action)
    assert requests()[-1] == dict(type="roleAction", actor="橙", scene="desktop", id=None, revision=0, item="胡萝卜")
    send(done)
    selector.select_option("bed")
    state["roleActions"]["targets"].remove(bed)
    send(state)
    assert selector.input_value() == "" and not page.locator(action).count()
    assert not errors, errors
    page.close()


def exercise_compact(browser):
    page = browser.new_page(viewport={"width": 536, "height": 1162}, has_touch=True, is_mobile=True, reduced_motion="reduce")
    page.add_init_script("""Object.defineProperties(screen,{width:{value:536.65},height:{value:1162.73}});
        window.alifeWindow={onMessage:fn=>window.receive=fn,postMessage:m=>{if(m.type==='regions')window.region=m}}""")
    page.goto((resources / "DesktopWorld/index.html").as_uri() + "#compact")

    def fit():
        x, y, width, height = page.evaluate("region.rect")
        page.set_viewport_size({"width": width, "height": height})
        dock = page.locator("#dock").bounding_box()
        assert dock["x"] == dock["y"] == 0 and dock["width"] == width and 0 <= height - dock["height"] < 1
        return x, y

    fit()
    page.tap("#dockButton")
    page.evaluate("data=>receive(data)", dict(type="state", scene="desktop", worlds=dict(desktop="主人的桌面"),
        people=[dict(name="橙")], actor="橙", drops=[], objects=[], needs=dict(satiety=55, hydration=70, cleanliness=62, energy=80),
        items=[dict(name="胡萝卜", quantity=1, icon=icon("carrot"), size=dict(width=40, height=40), id=None)]))
    x, y = fit()
    slot = page.locator("#dockSlots [data-drag=place]").bounding_box()
    point = dict(x=slot["x"] + slot["width"]/2, y=slot["y"] + slot["height"]/2)
    target = page.evaluate("region.targets[0]")
    assert target["left"] < (x + point["x"])/536 < target["right"]
    assert target["top"] < (y + point["y"])/1162 < target["bottom"]
    touch = page.context.new_cdp_session(page)
    touch.send("Input.dispatchTouchEvent", dict(type="touchStart", touchPoints=[point]))
    page.wait_for_function("region.dragScreen")
    assert page.evaluate("region.dragScreen") == [536, 1162]
    page.set_viewport_size({"width": 536, "height": 1162})
    assert page.is_visible("#ghost")
    touch.send("Input.dispatchTouchEvent", dict(type="touchCancel", touchPoints=[]))
    page.wait_for_function("!region.dragScreen")
    assert fit() == (x, y) and page.is_hidden("#ghost")
    page.close()


with sync_playwright() as playwright:
    browser = playwright.chromium.launch(channel="msedge", headless=True)
    for width in [1080, 270, 240]:
        exercise(browser, width)
    exercise_compact(browser)
    browser.close()
