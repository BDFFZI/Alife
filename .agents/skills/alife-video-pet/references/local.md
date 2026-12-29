# 本机资料与可复用样例

以下为 2026 年 12 月 27 日核对的 Windows 制作资料。优先看用户本次提供的版本。查阅历史目录前先确认存在。旧脚本常把输出写回原工程，部分有固定目录、安装或重载逻辑。需要复用时先读代码，抽出本任务需要的部分写入独立工作目录。

## 从哪里开始

| 用途 | 位置 |
| --- | --- |
| 插件说明与加载器 | `$HOME\Desktop\Alife\Sources\Alife.Function\Alife.Function.DeskPet.Video` 下的 `Resources\VideoDeskPet\角色包说明.md` 和 `VideoDeskPet\VideoDeskPetPack.cs` |
| 成熟包规格与真实片段 | `$HOME\Desktop\Alife.OfficialPluginStorage\Alife.Function.DeskPet.Video\Packs` 中的 `README.md`、`真央.zip`、`拉菲.zip` |
| 真央 R3 原画、分格、时间轴 | `$HOME\Documents\Codex\2026-12-21\Alife-VideoPet-6d05\Live\Production` 下的 `README.md`、`Cels`、`Studio`。旧安装路径已变化 |
| 当前角色包 | 优先使用用户指定角色包的 `manifest.json`、`待机.webm` 和动作原片。默认目录为 `$repo\Storage\VideoDeskPet\Packs`，以实际启用的存储路径为准。 |

以下示例只在独立目录中录制。先按 [检查与实录](verification.md) 设置变量，核实本机已安装 Playwright 浏览器和录屏组件。

```powershell
$pack = Join-Path $repo 'Storage\VideoDeskPet\Packs\Claude'
python -B "$skill/scripts/review_pet.py" "$pack" --repo "$repo" --out "$work/claude" --action poke
```

若用户同时要求更新本地预览，注意 HTML 可能内嵌旧视频。核对包内 WebM、解包副本、获授权的安装目录和预览页内相应视频的 SHA-256，历史实录保留原日期和版本。
