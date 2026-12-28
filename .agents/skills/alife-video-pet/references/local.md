# 本机资料与可复用样例

以下为 2026 年 12 月 27 日核对的 Windows 制作资料。优先看用户本次提供的版本。查阅历史目录前先确认存在。旧脚本常把输出写回原工程，部分有固定目录、安装或重载逻辑。需要复用时先读代码，抽出本任务需要的部分写入独立工作目录。

## 从哪里开始

| 用途 | 位置 |
| --- | --- |
| 插件说明与加载器 | `$HOME\Desktop\Alife\Sources\Alife.Function\Alife.Function.DeskPet.Video` 下的 `Resources\VideoDeskPet\角色包说明.md` 和 `VideoDeskPet\VideoDeskPetPack.cs` |
| 成熟包规格与真实片段 | `$HOME\Desktop\Alife.OfficialPluginStorage\Alife.Function.DeskPet.Video\Packs` 中的 `README.md`、`真央.zip`、`拉菲.zip` |
| 真央 R3 原画、分格、时间轴 | `$HOME\Documents\Codex\2026-12-21\Alife-VideoPet-6d05\Live\Production` 下的 `README.md`、`Cels`、`Studio`。旧安装路径已变化 |
| 五位 AI 娘定稿 | `D:\Alife-FiveAI-PetArt-583\Local` 下的 `原画`、`Stills`、`Packs`、`ZIP`、`五位桌宠预览.html`。基准须与本次指定的素材核对 |
| 形象和社区人设依据 | 同一工程 `PersonaReview-1227\五位人设对照.html`。含出处、原文、隔离模型对话。用户保留自己选择音色的决定 |
| 待机新旧对照 | 同一工程 `Breath-1227\五人待机对照.html`、`五人待机实录.mp4`、`核对记录.md`。`Baseline` 是更新前的备份 |

本机示例，在上一级文档定义完 `$skill`、`$repo` 和 `$work` 后可直接跑。优先使用环境本身可运行的 Playwright。若在这台机器遇到默认版本缺失，以下组合曾通过录制，环境变量只设在本次测试进程内。

```powershell
$pack = 'D:\Alife-FiveAI-PetArt-583\Local\ZIP\Claude.zip'
$chrome = Join-Path $env:LOCALAPPDATA 'ms-playwright\chromium_headless_shell-1217\chrome-headless-shell-win64\chrome-headless-shell.exe'
$env:PLAYWRIGHT_BROWSERS_PATH = 'D:\AlifeFivePresets-583-7e058af\tools'
python -B "$skill/scripts/review_pet.py" "$pack" --repo "$repo" --out "$work/claude" --action poke --chromium "$chrome"
```

## 找制作细节

以 `D:\Alife-FiveAI-PetArt-583` 为根。按问题选读，避免把任何角色的专属坐标复制给新角色。

- 原画分割、相机注册、真实解码与曝光表看 `Scripts\cels.py`、`Scripts\assemble.py`。脚步核对看 `Scripts\gaitreview.py`。
- 呼吸待机看 `Breath-1227\cels.json` 的基准、`stage.cjs` 的采样与 `breath.cjs` 的各角色分层和运动。旧稿饰件看 `Scripts\pendants.cjs`。这些工程依赖对应的定稿原画与中间层。不要直接运行 `install.py`。
- 正式页面的消息、键鼠和合演测试分别看 `Breath-1227\playback.py`、`Scripts\pointer.py`、`Scripts\replay.py`。整包对照看 `Scripts\qa.py`。部分旧视频记录早于呼吸版，查实录的输入哈希再引用。
- 改一处待机后，若用户也要求同步本地预览，注意 HTML 可能内嵌旧视频。核对包内 WebM、解包副本、获授权的安装目录和预览页内相应视频的 SHA-256，历史实录保留原日期和版本。
