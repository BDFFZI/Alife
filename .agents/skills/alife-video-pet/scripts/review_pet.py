"""Record Alife's real pet.js on two backgrounds with synthetic host messages."""
import argparse
import json
from pathlib import Path
import subprocess as sp
import tempfile

from playwright.sync_api import sync_playwright
from check_pet import load_pack, require


def record(args, work, pw):
    pack = load_pack(args.input.absolute(), args.repo, work)
    player = (args.repo / "Sources/Alife.Function/Alife.Function.DeskPet.Video/Resources/VideoDeskPet/index.html").resolve(strict=True)
    clips = pack["clips"]
    folder = Path(pack["folder"])
    if args.action:
        require(args.action in clips and not args.action.startswith("/") and
                args.action not in ("idle", "move", "shake", "grabbed", "airborne"),
                "请选择实际注册的单人非循环动作，例如 poke 或 开心")
    w, h = pack["Size"]["Width"], pack["Size"]["Height"]
    x, y, bw, bh = pack["Hitbox"] or (0, 0, w, h)
    sw, sh = round(192*w/h), 192
    geometry = dict(canvasWidth=w, canvasHeight=h, spriteWidth=sw, spriteHeight=sh, padding=16)
    data = dict(type="pack", width=w, height=h, spriteWidth=sw, spriteHeight=sh, sidePadding=16,
                captionHeight=94, hitbox=[x/w, y/h, bw/w, bh/h], idle=(folder/clips["idle"]).as_uri(),
                volume=0, hasSpeech=True)
    if mouth := pack["Mouth"]:
        data["mouth"] = dict(url=(folder/mouth["File"]).as_uri(), x=mouth["X"], y=mouth["Y"],
                             amplitude=mouth["Amplitude"])
    stage = work/"stage.html"
    size = dict(width=(sw+32)*2, height=286)
    stage.write_text(f'''<!doctype html><meta charset="utf-8"><style>
    body{{margin:0;display:flex;background:linear-gradient(90deg,#f4f6fa 50%,#182337 50%)}}
    iframe{{width:{sw+32}px;height:286px;border:0}}span{{position:absolute;left:0;right:0;
    text-align:center;top:32px;color:#7588a4;font:600 16px "Microsoft YaHei"}}</style>
    <iframe src="{player.as_uri()}"></iframe><iframe src="{player.as_uri()}"></iframe>
    <span>待机</span>''', encoding="utf-8")
    browser = pw.chromium.launch(headless=True, executable_path=args.chromium,
                                 args=["--allow-file-access-from-files", "--disable-background-timer-throttling"])
    ctx = browser.new_context(viewport=size, record_video_dir=work, record_video_size=size)
    page = ctx.new_page()
    page.add_init_script("""window.events=[];window.alifeWindow={onMessage:f=>window.pet=f,
      postMessage:m=>{events.push({...m,ms:performance.now()});if(m.type==='ended')pet(window.rest)}}""")
    page.goto(stage.as_uri())
    frames = page.frames[1:]
    require(len(frames)==2 and all(f.url==player.as_uri() for f in frames), "播放器未加载")

    def send(message):
        for f in frames:
            f.evaluate("m=>pet(m)", message)

    def wait(condition):
        for f in frames:
            f.wait_for_function("()=>("+condition+")||events.some(e=>e.type.includes('error'))", timeout=20000)
            require(not f.evaluate("events.some(e=>e.type.includes('error'))"), str(f.evaluate("events")))

    def snap(name):
        page.screenshot(path=args.out/(name+".png"))

    for f in frames:
        f.evaluate("m=>window.rest=m", dict(type="play", key="idle", id=2, video=data["idle"], **geometry))
    send(data)
    wait("events.some(e=>e.type==='loaded') && document.querySelector('video').currentTime>0")
    start = page.evaluate("performance.now()")
    snap("idle")
    page.wait_for_timeout(9150)
    if args.action:
        if args.action == "poke":
            for f in frames:
                f.locator("#grab").dblclick()
            wait("events.some(e=>e.type==='poke')")
        page.locator("span").evaluate("(s,key)=>s.textContent=key",args.action)
        send(dict(type="play", key=args.action, id=1, video=(folder/clips[args.action]).as_uri(), **geometry))
        wait("events.some(e=>e.type==='ended' && e.id===1) && document.documentElement.dataset.state==='idle'")
        page.locator("span").evaluate("s=>s.textContent='回到待机'")
        page.wait_for_timeout(350)
        snap("return")
    if "mouth" in data:
        page.wait_for_timeout(3800)
        page.locator("span").evaluate("s=>s.textContent='模拟口型'")
        for level in [1, 2, 3, 4, 2, 1, 0, 2, 3, 1, 0]:
            send(dict(type="mouth", level=level))
            page.wait_for_timeout(155)
            if level==4:
                snap("mouth")
    page.locator("span").evaluate("s=>s.textContent='待机'")
    page.wait_for_timeout(max(4100, 35000 - (page.evaluate("performance.now()")-start)))
    wait("document.documentElement.dataset.state==='idle' && !document.querySelector('video').paused")
    snap("end")
    events = [f.evaluate("events") for f in frames]
    movie = page.video
    ctx.close()
    raw = movie.path()
    browser.close()
    sp.run(["ffmpeg", "-v", "error", "-nostdin", "-n", "-i", raw, "-ss", str(start/1000),
            "-an", "-c:v", "libx264", "-crf", "13", "-threads", "2", "-pix_fmt", "yuv420p",
            "-movflags", "+faststart", args.out/"review.mp4"], check=True)
    (args.out/"events.json").write_text(json.dumps(events, ensure_ascii=False, indent=2), encoding="utf-8")
    print(args.out/"review.mp4")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path)
    parser.add_argument("--out", type=Path, required=True, help="new output directory")
    parser.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[4])
    parser.add_argument("--action", help="one non-looping, single-character action key")
    parser.add_argument("--chromium", help="local Chromium or chrome-headless-shell executable")
    opts = parser.parse_args()
    opts.out.mkdir(parents=True)
    with tempfile.TemporaryDirectory(prefix="alife-stage-") as tmp, sync_playwright() as session:
        record(opts, Path(tmp), session)
