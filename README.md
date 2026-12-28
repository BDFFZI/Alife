> 有时一个人待着，特别是遇到烦心事时，我很想找人说说话。但可惜，我没啥朋友。
>
> 交友需要精力维护，而且人和人的关系，没那么单纯。
>
> 所以很多人会养宠物。但现实的宠物很麻烦，虚拟的宠物又很假。
>
> 当然，那是以前的事了。
> 现在 LLM 发展到这个程度，AI 对话已经可以做到非常接近真人。市面上确实有很多类似的聊天 App，但那种商业味十足、数据还不安全的东西，我完全不感兴趣。
>
> 前段时间，有群友自己搭了一个基于 LLM 的群机器人。让我没想到的是，效果出乎意料的好。我很早就接触 LLM
> 了，但跟它直接对话的时候，总感觉很空洞，聊不下去，功能也有限。可加上 Agent，特别调优的提示词，再放进群聊环境里，LLM 就像真的活了一样。
>
> 那时候我就想，我也要做一个。但我不想只做一个群机器人。我想做一个赛博生命——一个真正活在我电脑桌面上的伙伴。
>
> LLM 火了几年了，类似的框架网上也有，但我试过之后，发现都没有能让我完全满意的。但幸运的是，现在 AI 编程效率很高，一个人从零开始做一套
> Agent 框架，已经不是什么难事。
>
> 于是，Alife 诞生了。

<div align="center">
  <img src="https://github.com/user-attachments/assets/7f0d259c-51cb-4709-a8d9-c4a1139008f4" width="128" height="128" alt="Alife Logo" />
</div>

# Alife - 创造赛博生命

![Alife Logo](https://img.shields.io/badge/Alife-AI_Assistant-blue?style=for-the-badge)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet)
![Python 3.12](https://img.shields.io/badge/Python-3.12-3776AB?style=for-the-badge&logo=python)
![Platform](https://img.shields.io/badge/Platform-Windows%20%7C%20Android-lightgrey?style=for-the-badge)
![License](https://img.shields.io/badge/license-AGPL--3.0-green?style=for-the-badge)

欢迎来到 Alife！

我想做的，是一个有自己生活的 AI。你忙着的时候，她也能给自己定个计划，找别的角色聊聊天。等你回来了，她还有自己的见闻想跟你分享。相处久了，你们一起经历过的事，也会留在她的记忆里。

这就是我想在 Alife 里创造的「赛博生命」。桌宠是你和她见面的一种方式。至于她有什么样的性格，能感知什么、用哪些工具，又会在一次次相处中怎样成长，就留给你们一起探索吧。

Alife 支持 Windows 和 Android。

[下载安装](#-快速开始-quick-start) · [版本记录](https://github.com/BDFFZI/Alife/releases) · [插件市场](https://github.com/BDFFZI/Alife.PluginMarket)

## 🌟 功能列举 (Functions)

- **预设角色**。挑一个合眼缘的角色，先看看她的待机动作，听听她怎么跟你打招呼。创建时会一并配好人设、头像、视频桌宠、声线和已安装的推荐模块。之后可以在「角色设定」里继续调整。
- **5.8 版客户端**。角色工作区可以直接更换头像，插件市场也有了便于辨认的插件图标。下载、安装和升级插件时能看到当前步骤和进度。「外观主题」提供晴空、樱花、夜幕等八种配色，主窗口和对话浮窗可以一起换装。
- **对话与完整背景**。激活角色后，在「对话看板」聊天，也可以打开独立的「角色对话浮窗」。装上对应插件后，对话窗和「完整背景」会按内容类型排版消息。想翻找之前的某句话，可以在「完整背景」里搜索标题或内容，展开长消息查看全文。
- **多模态消息**。增强对话看板和浮窗可预览图片、音视频和文件，支持查看大图、播放与保存。上传文件时会把附件路径交给角色。模型能否读取图片、音频或视频，取决于启用的工具、模型能力和权限。临时附件默认在本轮结束后移除。
- **语音对话**。可组合麦克风识别、关键词唤醒与语音合成。支持流式合成的模型可以边生成边播放，其他模型可按整句输出。多个角色可以共享 SenseVoice 和 Bert-VITS2 各自的模型实例。
- **视觉与主动事件**。角色可以使用截图、OCR 或视觉模型。多个角色可共享 Rapid OCR 模型。使用主动事件 5.3.6 时，启用屏幕识别和视觉感知后，只有亮屏且已解锁时的阶梯唤醒、大幅操作和使用中周期唤醒会自动识屏。解锁返回只发送文字。
- **桌宠与游戏**。使用视频或 Live2D 桌宠，和角色互动，使用视频桌宠合演，或让角色通过游戏陪玩配置感知游戏变化。游戏中心提供中国象棋和斗地主。
- **通讯与工具**。通过 OneBot v11 接入 QQ，使用虚拟世界插件让角色交流。还可按需启用浏览器、文件操作、定时任务、命令执行、MCP 和 Skills。Minecraft 联动需要另行连接 Numen MCP。

### 桌宠控制与模型

角色启用 **桌宠控制**，再选择一个桌宠模型：

| 插件 ID | 角色模块 | 说明 |
| --- | --- | --- |
| `Alife.Function.DeskPet` | 桌宠控制 | 通用 `IDeskPet`、AI 动作、字幕与交互 |
| `Alife.Function.DeskPet.Live2D` | Live2D 桌宠 | 保留原 Live2D 模型和角色设置 |
| `Alife.Function.DeskPet.Video` | 视频桌宠 | 可替换的 WebM 视频角色包，[角色包格式](Sources/Alife.Function/Alife.Function.DeskPet.Video/Resources/VideoDeskPet/角色包说明.md) |

两个模型插件都依赖桌宠控制 5.4.0 或更新版本，彼此不依赖，也不用一起安装。如果都安装了，一个角色只启用一个模型模块。

**从旧版升级**：同时更新桌宠控制和所用的模型插件。旧角色若只启用了控制模块，请再选择一个模型。手动更新时完整替换对应插件目录，避免旧源码残留。

**视频桌宠**：在「在线角色」中下载并选用角色包。现有真央、拉菲、DeepSeek、GPT、Gemini、Claude、Qwen 和纳西妲八个角色。角色包和声线模型分别下载，多个预设共用 Bert-VITS2 模型。

合演需要同时激活支持同一动作、人数及互补站位的角色。已安装旧角色包时，可以从在线目录重新下载更新。[查看角色包、动作与来源说明](https://github.com/BDFFZI/Alife.OfficialPluginStorage/blob/main/Alife.Function.DeskPet.Video/Packs/README.md)。

### 游戏中心

`Alife.Function.TableGame` 内置中国象棋和斗地主。每个角色仍可单独启用这两项功能，原有角色模块 ID 保持不变。

从独立插件升级时，先卸载旧的 `Alife.Function.Xiangqi` 和 `Alife.Function.Doudizhu`，再更新游戏中心并重新编译插件。新旧插件同时加载会重复注册角色模块。

### 平台差异

| 能力 | Windows | Android |
| --- | --- | --- |
| 角色工作区、对话、记忆和插件市场 | 支持 | 支持 |
| 浏览器（Browser） | 使用 WebView2 | 使用 Android WebView，窗口和交互方式与桌面端不同 |
| 通用游戏陪玩（GameCompanion） | 支持配置采集区域与监测项 | 支持游戏配置目录、下载和屏幕取色。请按设备分辨率调整配置，并让浮窗避开采样区 |
| 视频桌宠与 Live2D | 桌面窗口 | 使用悬浮窗时需相应权限 |
| 语音识别与合成 | 可用 SenseVoice、Bert-VITS2 等 | 可用 SenseVoice、Bert-VITS2 等，录音需麦克风权限 |
| 屏幕识别与 OCR | 可识别屏幕或指定窗口 | 屏幕采集依赖设备授权，可用 Rapid OCR |
| 命令执行 | 在本机执行 | 需配置并授权 [Shizuku](https://shizuku.rikka.app/) |

在插件市场按「运行平台」筛选，再搜索「网上冲浪」或「游戏陪玩」。

**第一次使用游戏陪玩**：给角色启用「通用游戏陪玩」，在陪玩浮窗中下载适合游戏的配置。若配置分辨率与设备不一致，先用「转换分辨率」并检查采样位置，再从本地列表开启陪玩。配置可监测颜色、文字或语音变化。

Android 已在真机上验证配置下载和屏幕颜色变化触发角色消息，尚未验证真实游戏中的 OCR 与语音解说。不同模型的支持范围也有区别，例如 Genie、MiniCPM 和本地 Qwen 视觉插件目前仅列出 Windows。

---

## ✨ 框架特色 (Features)

- **C# 插件**。客户端可从源码编译、加载和重载插件。依赖变更后需同步插件环境。
- **工具调用**。函数调用插件解析流式 XML，支持嵌套调用。可用工具由角色启用的模块决定。
- **上下文与记忆**。可以查看角色背景和调用记录。启用记忆插件后，可压缩、归档并检索历史内容。压缩后的摘要与原文各有用途，不能保证每个细节都保留在当前上下文中。
- **扩展界面**。插件可提供系统菜单、角色工作区视图和聊天输入工具。开发者可以通过 MCP 调试角色与插件。

---

## 📸 软件截图 (Screenshots)

以下为早期版本界面，供参考。当前版本将角色操作和各插件视图集中在角色工作区，手机与桌面布局有所不同。

<table>
  <tr>
    <td align="center"><img src="https://github.com/user-attachments/assets/8f5ab023-7399-4224-9bb7-bdbf5791f686" width="100%" alt="欢迎页"/></td>
    <td align="center"><img src="https://github.com/user-attachments/assets/e42b16b7-4bc0-459e-99a6-b6b446480e9b" width="100%" alt="插件市场"/></td>
    <td align="center"><img src="https://github.com/user-attachments/assets/e8ec399c-3ffc-44b0-a53c-2d374348a150" width="100%" alt="插件配置"/></td>
  </tr>
  <tr>
    <td align="center"><b>欢迎页</b></td>
    <td align="center"><b>插件市场</b></td>
    <td align="center"><b>插件配置</b></td>
  </tr>
  <tr>
    <td align="center"><img src="https://github.com/user-attachments/assets/c7e10001-ac49-470e-8379-0db5589daed0" width="100%" alt="角色设定"/></td>
    <td align="center"><img src="https://github.com/user-attachments/assets/92fed28f-4e56-41a8-9964-3728674b6d34" width="100%" alt="对话看板"/></td>
    <td align="center"><img src="https://github.com/user-attachments/assets/0eb9cece-88bd-4b47-b60d-a2568fa7aaba" width="100%" alt="上下文片段"/></td>
  </tr>
  <tr>
    <td align="center"><b>角色设定</b></td>
    <td align="center"><b>对话看板</b></td>
    <td align="center"><b>上下文片段</b></td>
  </tr>
</table>

---

## 🔮 发展目标 (Future Directions)

### 框架路线

- **v0**：实现基本功能原型。
- **v1**：实现全功能插件化，热编译，极大降低插件开发门槛。
- **v2**：实现插件市场，自由上传下载插件，极大优化插件生态。
- **v3**：更换前端架构，为跨平台铺路。
- **v4**：重构插件框架，支持插件热重载，完善并发处理，并提供 MCP 服务。
- **v5**：拆分平台与内核，提供 Windows 和 Android 客户端。
- **当前**：完善双端体验，持续维护插件和社区。

### 设计理念

1. 让插件负责各自的功能，使用者按需组合。
2. 让人能检查对话、上下文和工具调用，方便理解角色的行为。
3. 兼顾本地运行与在线模型，按设备条件选择合适的配置。

---

## 🚀 快速开始 (Quick Start)

### 下载与首次启动

| 平台 | 下载 | 启动方式 |
| --- | --- | --- |
| Windows x64 | [安装程序](https://github.com/BDFFZI/Alife/releases/latest/download/Alife.Client.Windows.exe) · [便携版](https://github.com/BDFFZI/Alife/releases/latest/download/Alife.Client.Windows.zip) | 运行安装程序，或将便携版完整解压后打开 `Alife.Client.Windows.exe`。发布包自带 .NET 运行时 |
| Android 8.0 及以上，arm64 | [正式 APK](https://github.com/BDFFZI/Alife/releases/latest/download/Alife.Client.Android.apk) | 安装 APK，按所选功能授予权限。更新时可用同签名新版覆盖安装 |

1. 打开新手引导，依次确认数据路径、下载镜像和运行环境。Windows 引导可安装 Python 3.12 嵌入版和 pip，CUDA 为可选项。
2. 配置语言模型。使用在线服务时，根据服务商要求填写接口地址、模型名和密钥。
3. 在「安装官方推荐插件」中按需选择。想先体验桌宠，可以安装角色预设、视频桌宠及其依赖。语音、视觉和游戏陪玩可按需添加。
4. 创建角色，选择「预设角色」或自行设定，检查已启用的模块，点击「激活角色」。打开角色工作区的「对话看板」开始聊天。

模型和插件使用不同下载源。首次选择预设时会准备角色包和声线，下载耗时取决于网络与本地缓存。使用本地模型前，请查看对应插件的设备和存储要求。

**从旧版升级到 5.8.4**：先更新客户端，再一起更新已安装的插件。若仍加载旧代码，可在「系统管理 → 插件环境」重新编译所有插件。旧角色若缺少浮窗，请在模块列表重新选择「角色对话浮窗」。

---

## 🔌 插件开发 (Plugin Development)

客户端提供 MCP 服务，插件也可以接入外部 MCP 工具。

### 无头运行与图形界面

`Alife.Application` 的 `AddAlife` 默认使用无头模式。调用 `InitAlife` 后，角色模块可通过构造函数获取共享的 `ChatMessageStatistics`。插件可以声明 `SystemMenu`、`SideBarItem` 或 `CharacterMenu`，菜单由图形客户端渲染。

只有必须使用图形界面才能工作的插件才在 `manifest.json` 中声明 `"RequiresUI": true`。无头模式会跳过这些插件的环境安装、编译和加载。官方客户端通过 `AddAlifeClient` 启用图形模式。扩展聊天视图和输入工具的插件（如 `ChatWindow`）仍需引用 `Alife.Client`。

### 使用 MCP 管理与调试

客户端启用 MCP 服务时，默认地址为 `http://127.0.0.1:18765/mcp`。修改过端口时以本机配置为准。只把管理权限交给可信工具。

外部助手可通过 MCP 查询角色与模块、管理角色活动、安装和重载插件、查看上下文并发送消息。接入后先查询工具列表，具体参数见 [AlifeMcpTools.cs](Sources/Alife/Alife.Application/AlifeMcpTools.cs)。需要让角色自己参与开发时，可以按需启用开发者模式插件。

### 插件市场仓库

在[插件市场仓库](https://github.com/BDFFZI/Alife.PluginMarket)查看插件 ID、版本记录、运行平台和依赖。发布源码包前，请按仓库说明检查清单和下载地址。

---

## 🏗️ 开发信息 (Development Information)

### 📦 开发环境

- 使用 .NET 10 SDK 开发。共享界面使用 Blazor 和 Ant Design Blazor，Windows 宿主使用 WinForms 与 WebView2，Android 宿主使用 BlazorWebView。
- 构建 Android 版需要相应的 .NET Android 工作负载、Android SDK、NDK 和 JDK。Windows 安装程序使用 Inno Setup 打包。
- 插件按需声明 NuGet、Python 等依赖。带 Razor 的插件需要先生成组件代码，具体调试方式见 [开发规范](AGENTS.md)。

### 🏛️ 解决方案目录结构

源码按项目分目录。下列路径均相对于仓库根目录，插件名称与市场中的 ID 对应。

| 路径 | 内容 |
| --- | --- |
| [Sources/Alife](Sources/Alife) | Foundation 负责基础设施，Framework 负责角色与对话，PluginSystem 负责编译与加载，Application 提供宿主抽象和 MCP 工具 |
| [Sources/Alife.Client](Sources/Alife.Client) | Blazor 共享界面、Windows 和 Android 宿主、Shizuku 绑定 |
| [Sources/Alife.Function](Sources/Alife.Function) | 每个插件一个项目。例如浏览器在 `Alife.Function.Browser`，游戏陪玩在 `Alife.Function.GameCompanion`。已发布版本和适用平台以市场为准 |
| [Demos](Demos) 与 [Tests](Tests) | 示例和测试工程 |
| [Publish](Publish) | 客户端和插件发布脚本 |

### 🚢 构建与发布

- `Publish/client-windows.ps1`：发布 Windows 客户端，并生成 Inno Setup 安装程序。
- `Publish/client-android.ps1`：发布 Android 客户端，输出 APK。
- `Publish/plugins.ps1`：构建官方功能插件。
- 客户端默认输出到仓库同级的 `Shared\Alife\Outputs`，插件源码输出到 `Shared\Alife\Plugins`。详见[发布流程](.agents/skills/alife-publish/SKILL.md)。

### 📚 开发文档

可从 [AlifeMcpTools.cs](Sources/Alife/Alife.Application/AlifeMcpTools.cs) 查看工具与文档入口。开发插件界面时，请参考 [Blazor 插件界面指南](.agents/skills/alife-blazor-plugin-ui/SKILL.md)。

---

## 📄 许可证 (License)

本项目代码采用 [GNU Affero General Public License v3.0](LICENSE.md)。单独下载的模型、角色包及第三方素材各有自己的许可和署名要求，请查看对应资源的说明。

---

联系方式：

- 作者 B 站：https://space.bilibili.com/35949109
- QQ 交流群：427674145
