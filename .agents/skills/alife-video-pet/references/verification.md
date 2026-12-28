# 检查与实录

## 自带工具

在 Alife 项目根目录用 PowerShell 7 运行以下示例。`$pack`、`$clip` 指向待验收的包和单片。脚本默认使用本 Skill 所在的项目，检查其他可信源码副本时可用 `--repo` 指定。结果放到本次独立工作目录。

```powershell
$repo = (Get-Location).Path
$skill = Join-Path $repo '.agents/skills/alife-video-pet'
$work = Join-Path ([IO.Path]::GetTempPath()) ('AlifePet-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$env:PYTHONUTF8 = '1'
python -B "$skill/scripts/check_pet.py" "$clip"
python -B "$skill/scripts/check_pet.py" "$pack" --repo "$repo" > "$work/inspection.json"
if ($LASTEXITCODE -ne 0) { throw '角色包检查未通过' }
```

- `check_pet.py` 接受一条 WebM、一个角色包目录或一个独立的角色 ZIP。依赖 Python 3.10+、NumPy、Pillow、ffprobe 以及带 libvpx-vp9 的 FFmpeg。目录和 ZIP 还需 .NET 10 SDK。脚本把目标项目的 `VideoDeskPetPack.cs` 和本技能的 `Load.cs` 放入临时工程，调用真实 `Load`，再解码登记的视频。ZIP 有额外根目录和容量检查。若目标版本的加载器已改变，先核对源码，区分工具不兼容和素材失败。
- `--idle-only` 仍加载整包，只解码待机。`--eyes 左 上 宽 高` 作用于待机或传入的单条视频。先从实际帧量出双眼区域。例如这批 Claude 的命令可加 `--eyes 94 72 54 21`。比较多个版本时保持同一裁区和画布。
- `distinctRGBA` 是解码后逐字节不同的帧数。`bottomRange` 取透明度大于 127 的最下可见行加一，可能是尾巴或裙摆，不能直接当脚底。`edgeAlphaMax` 标记边缘触边风险。`sameEnds` 仅报告首尾字节相等。`changeOutsideEyesPct` 是剔除眼框后角色区域里灰度峰谷差超过 14 的像素百分比。看着色与动区，压缩噪声、抖动也会抬高数值，不能按一个百分比断定自然。
- 脚本会报告视频、音轨类型、绑定与哈希，检查首帧可见性、空帧、视频规格、嘴型尺寸和包内合演站位。注意 `registered` 和 `decoded` 数量。未登记文件、口型表演、音效节奏、画面内容、跨包合演与主实例效果需另核对。单视频检查不加载角色包。

## 动画成片编码

在专用目录里，先按曝光表把已审过的时间轴导出为从 0001 开始的连续透明 PNG。下面的命令适用于无声、24 fps 的序列，输出文件名仅作示例。保留 alpha，禁止覆盖已有成片。需要已有音效的片段单独核对音轨和动作时刻。

```powershell
ffmpeg -n -framerate 24 -start_number 1 -i "frames/%04d.png" -an -c:v libvpx-vp9 -lossless 1 -pix_fmt yuva420p -auto-alt-ref 0 -threads 2 "待机.webm"
```

## 录制真实播放页

`review_pet.py` 使用 Python Playwright、Chromium、Playwright 配套录屏组件和支持 libx264 的 FFmpeg。先跑包检查。`--out` 指定尚不存在的目录。启动的是无头隔离页面，不连接主客户端。默认双背景待机约 35 秒。`--action` 可选一个已登记的单人非循环键，如 `poke`、`stroke`、`开心`。只验待机时删掉该参数。

```powershell
python -B "$skill/scripts/review_pet.py" "$pack" --repo "$repo" --out "$work/stage" --action poke
if ($LASTEXITCODE -ne 0) { throw '播放页测试失败' }
```

若默认 Playwright 浏览器或录屏组件不可用，先核对 [本机资料](local.md) 的实测命令。工具录制插件的 `index.html` 和 `pet.js`，使用模拟宿主消息。`poke` 会先在测试页实际双击并确认收到事件，再发送播放指令。其他动作由消息直接驱动。配置嘴型时会模拟口型电平。检查输出的 `review.mp4`、截图与 `events.json`。录屏静音，帧率独立于 WebM 成片。它不覆盖原生窗口、物理引擎、真实语音、自动调度和真实鼠标或触屏操作。

## 审校要点

- 原速看待机循环、反应和恢复。检查眨眼、闭嘴线、明暗轮廓、发尾滞后与脚底。对照基准的第一帧、动作首尾及跨循环相邻帧。确实观看抽帧和可用的视频证据，说明实际看过的范围。需要逐帧分析时用 `ffmpeg -c:v libvpx-vp9 -i ...` 显式解码 RGBA，避免看丢透明通道。
- 新动作检查动作键可达、完整播放及中断后的恢复。系统交互、循环片、键鼠响应需从对应入口触发。合演需不同角色同台和互换站位。移动要用目标速度、桌面地线和真实脚掌接触点。吃文件先用模拟图标，避免动用用户文件。
- 完整包逐角色验收。记录素材版本、成片哈希、证据文件、发现的问题和遗漏项。测试实例按项目规范隔离配置、角色、Storage、Runtime、Temp、WebView2、端口及输出。只有在已授权的本机接入任务中才操作主实例，核对目标和原有角色状态。
