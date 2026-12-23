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
> 了，但跟它直接对话的时候，总感觉很空洞，聊不下去，功能也有限。可加上 Agent，特别调优的提示词，再放进群聊环境里，LLM 就像的真活了一样。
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

Alife 是一款主打桌宠陪伴方向的 AIAgent，目的是为了创造或逼近一个真实赛博生命的效果，它不是功能特化，不是角色扮演，而是一切为了
AI 的生命而搭建！

正因如此，它是款风格独特的 AIAgent。相比市面上的主流陪伴向 AI 产品，它在功能体验上有很大的不同：

- 极低词元开销：人工高度优化的提示词，专门设计过的上下文管理、注入系统、调用优化，非常省钱。
- 深度自由扩展：强大且模块化的全插件框架，功能自由搭配，配有专用插件开发工具和在线插件市场。
- 高度信息公开：明文存储数据，完全暴露上下文和AI执行过程，支持外部程序通过MCP全量控制。
- 基础功能齐全：自主玩耍陪伴、多模态能力、远程通讯、设备网页操作，MCP扩展等，一样不少。
- 永久唯一会话：无论何时，对话工作都是同一个AI，不会割裂。无需初始人设，可完全靠成长形成。

毫不夸张的说，这是目前所有陪伴Agent中：

- 开销最低：缓存命中高达95%，官方Deepseek日均不到3块钱；各种功能都配有本地精选模型，仅2G显存就能跑。
- 陪伴最真：类游戏引擎交互策略，交互极快，坚持AI亲历亲为，不偷用子代理，配合永久上下文，人设稳定成长。
- 本体最简：充分发挥MVVM、模块化等设计理念，本体为纯框架，功能全可插拔，轻松实现自己的定制化Agent。

---

## 🌟 功能列举 (Functions)

- 🖥️ 双端客户端：同时支持 Windows 与 Android 两个平台，而且数据互通，插件互通，自由切换。
- 🎭 桌宠交互：通用桌宠交互框架，可独立选择 Live2D 或视频桌宠模型，可完全自定义，具备丰富交互，告别枯燥的对话框。
- 👁️ 深度视觉：拍照不怕没人分享，还会没事偷偷看主人，在你游戏工作的时候，陪你一起吐槽。
- 🎙️ 语音对话：放下键盘，直接说话，基于神经网络的语音识别与流式合成，实现高品质通话级语音。
- 🧠 长期记忆：稳定强大的记忆系统，超大虚拟上下文，所有记录均可溯源搜索，确保记住生活中的点滴。
- 📱 平台通讯：支持 QQ（OneBot v11）等通讯平台，出门了也能联系在家的她，还能没事带去见见群友。
- 🤖 自主活动：闲时会自娱自乐，有自己爱好和生活，会主动的找你玩耍分享见闻，就像真实的生命那样。
- 🌐 网上冲浪：拥有一个属于自己的真实浏览器，能够自主上网学习娱乐，让知识不再停滞，每天都有新话题。
- 💻 脚本执行：能在设备上运行命令与 Python 脚本，唱歌绘画，办公辅助，除开对话同时也是一个实用的助手。
- 🔗 多开互联：支持角色多开并可相互交流，借此构建一个完整的赛博世界，让他们也有自己的社交圈子。
- 🔄 自我升级：允许ai直接编辑插件，并自行编译重载，让ai自己改造自己，不再是一种科幻场景。
- 🛠️ 扩展能力：支持自定义插件，以及接入 MCP、Skills 功能，通过标准化的AI生态，自由方便的扩展功能。
- 🖼️ 原生多模态：原生支持图片、视频、文件等多种内容类型，图片复制粘贴即可发送，AI 可以"看见"世界。
- 🎮 通用游戏陪玩：基于视觉与音频采集的通用游戏陪玩系统，为不同游戏配置数据采集目标（文本/颜色/语音），实时感知并汇报给 AI。
- ⛏️ 一起玩MC：通过 Numen MCP 连接 Minecraft，让 AI 真正进入你的游戏世界，陪伴你一起生存冒险。
- ♟️ 中国象棋：和你的AI们一起玩象棋。
- 🃏 斗地主：和你的AI们一起玩斗地主。
- 插件市场还有更多......

### 桌宠控制与模型

角色启用 **桌宠控制**，再选择一个桌宠模型：

| 插件 ID | 角色模块 | 说明 |
| --- | --- | --- |
| `Alife.Function.DeskPet` | 桌宠控制 | 通用 `IDeskPet`、AI 动作、字幕与交互 |
| `Alife.Function.DeskPet.Live2D` | Live2D 桌宠 | 保留原 Live2D 模型和角色设置 |
| `Alife.Function.DeskPet.Video` | 视频桌宠 | 可替换的 WebM 视频角色包，[角色包格式](Sources/Alife.Function/Alife.Function.DeskPet.Video/Resources/VideoDeskPet/角色包说明.md) |

两个模型插件都依赖桌宠控制 5.4.0 或更新版本，彼此不依赖，也不用一起安装。如果都安装了，一个角色只启用一个模型模块。

**从旧版升级：** 同时更新桌宠控制和正在使用的模型插件。手动升级时，先退出使用桌宠的角色，将旧 DeskPet 插件目录完整替换为 5.4.0 或更新版本（不要覆盖合并旧文件），然后安装独立 Live2D 插件并重新编译插件。开发版从源码加载时，构建三个插件工程生成各自的 Razor 代码，清理核心旧的 Razor 生成缓存，再通过「系统管理 → 插件环境 → 重新编译所有插件」重载。旧的角色模块 ID、配置文件、Live2D 模型与窗口位置数据都保留，不必重建角色或搬移模型。若旧角色只启用了控制模块，又同时装了两种模型，请显式启用要用的模型。


Alife 是全插件框架，并且完全支持自动开发，每个人都可以成为开发者，让你的 AI 来帮你释放想象力。

### 游戏中心

`Alife.Function.TableGame` 内置中国象棋和斗地主。每个角色仍可单独启用这两项功能，原有角色模块 ID 保持不变。

从独立插件升级时，先卸载旧的 `Alife.Function.Xiangqi` 和 `Alife.Function.Doudizhu`，再更新游戏中心并重新编译插件。新旧插件同时加载会重复注册角色模块。

### 平台差异

| 能力 | Windows | Android |
| --- | --- | --- |
| 对话、记忆、角色与插件管理 | ✅ | ✅ |
| 语音识别与合成 | ✅ | ✅ |
| 脚本与命令执行 | ✅ 直接执行 | ✅ 需授权 Shizuku |
| 桌宠、视觉感知 | ✅ | ✅ 适配程度不同 |
| 网上冲浪（浏览器）、通用游戏陪玩 | ✅ | ❌ 暂未支持 |

---

## ✨ 框架特色 (Features)

- **基于.Net/C#生态开发**：在python,nodejs横行的时代中，难得的C#项目，对大型项目开发友好，Unity开发经验可迁移。
- **极高扩展性的插件环境**：插件在设计之初就有着对整个业务流的全量控制，自定义界面的能力，实际上所有的内置功能也均为插件实现。
- **简单且强大的开发体验**：插件环境支持完全的热编译热重载，自身提供开发专用MCP服务，允许ai直接自己写插件、操作软件环境，实现真正的自我进化。
- **功能高度自包含自动化**：内置功能基本都优先采用无依赖的自实现，本地模型，以及小技巧，没有第三方依赖，不要key，可控且自动装环境，开箱即用。
- **纯原生文本的函数调用**：有意默认采用非标准的函数调用，因此对llm没有任何特殊要求，调用过程透明可控，词元开销小，额外支持多种特殊调用方式。
- **稳定持久的自动化记忆**：不使用不可靠的AI自主记忆存储，改为基于类似多级cache思想的一套自动化记忆压缩系统，实现让对话经历伪常驻的效果。
- **节省词元降低开销交互**：对话上下文有意复用会话、分区维护、保持稳定，提示词也是完全由人工手写测试，再配合自实现的函数调用，词元开销非常小。
- **模块化白盒化软件结构**：功能高度模块化，实现简单清晰，很容易就能将单个功能拆离复用。运行信息白盒化，对话和上下文均配专用UI完整显示。

---

## 📸 软件截图 (Screenshots)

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
- **v4**：插件框架内部重构，使其更加现代化。
    - 增加完全的热重载支持，使在角色运行期间也可以热重载功能。
    - 优化异常处理和多线程并行计算，大幅增强鲁棒性和运行性能。
    - 将软件 MCP 化，让外部程序可以全自动化的进行 Alife 开发。
- **v5**：实现跨平台支持，拆分平台和内核层，官方提供 Windows 和 Android客户端。
- **当前**：继续完善精品化现有功能，发展更多实用有趣的插件，增加插件社区。

### 设计理念

1. 以最高扩展性设计框架：客户端本身甚至就是一具空壳，什么都没有，但等于什么都可以有。
2. 以最白盒精简设计功能：以优秀的设计确保代码简洁可读；以完整的内容将交互信息暴露给用户。
3. 以最简单低配设计体验：用最简的操作，最少的token，最低配的硬件，去跑出付费定制般的体验。

---

## 🚀 快速开始 (Quick Start)

本框架配有官方图形客户端，准备了专门的新手引导页面，全自动检测配置环境，功能依赖自动下载安装，简单到一路点鼠标就行。

1. **下载软件**：前往仓库右侧的 [Releases](https://github.com/bdffzi/Alife/releases) 页面，下载对应平台的最新版本。
2. **配置环境**：Windows 运行安装程序（缺少 .NET SDK 10 时会自动在线安装），Android 安装 APK（需 Android 8.0 及以上的 arm64 设备）。之后直接按UI提示的流程进行配置。
3. **开启陪伴**：配置完跳到角色页后，全选功能模块，直接点击 **激活角色** 开启陪伴。

（注意！软件运行过程中会自动下载需要的各种依赖，虽然已经配了国内镜像，但依旧很久。如果功能全开，可能需要一个小时左右，注意观察任务管理器，只要有明显的磁盘或网络波动，就说明软件还在正常处理中）

### 软件细节

1. 应用内的模型均使用 `modelscope` 下载。该工具默认会将模型下载到 C 盘用户文件夹中，但实际上也可以通过环境变量调整位置（具体查看官方文档），这样
   C 盘不够的人也可以下载了。
2. 建议 Windows 端使用 NVidia 显卡，并至少有 2G 显存，注意升级驱动，确保其支持 CUDA。当然如果不支持也应该可以运行，只是无法使用完整的深度视觉识别能力，其他模型
   CPU 版应该也支持。
3. Android 端的命令执行依赖 [Shizuku](https://shizuku.rikka.app/)，授权后 AI 才能在手机上执行 shell 命令。

---

## 🔌 插件开发 (Plugin Development)

很高兴宣布一件事：Alife 框架本身已经成功 MCP 化啦，这绝对是一次革命性的生产力提升！

### 无头运行与图形界面

`Alife.Application` 的 `AddAlife` 默认使用无头模式。调用 `InitAlife` 后，角色模块可以在构造函数中获取共享的 `ChatMessageStatistics`。声明 `SystemMenu`、`SideBarItem` 或 `CharacterMenu` 的插件也可以在无头环境加载，菜单由图形客户端渲染。

只有必须使用图形界面才能工作的插件才在 `manifest.json` 中声明 `"RequiresUI": true`。无头模式会跳过这些插件的环境安装、编译和加载。官方客户端通过 `AddAlifeClient` 启用图形模式。扩展聊天视图和输入工具的插件（如 `ChatWindow`）仍需引用 `Alife.Client`。

### 对于第三方 AIAgent

打开 Alife，然后 <http://127.0.0.1:18765/mcp> 就是 alife-mcp 的服务地址。如果你不懂，没事，直接让你的 ai 接入这个 mcp 服务即可。

alife-mcp 提供了完整的对 Alife 框架的所有控制功能：

- 角色管理：创建编辑角色信息。
- 活动管理：激活关闭角色活动。
- 插件功能管理：加载、装配本地插件功能。
- 插件市场管理：浏览、安装、卸载市场中的插件。
- 交互管理：直接与 Alife 中的 AI 对话，查看他们的上下文。

不仅如此，它还提供了多个开发文档，辅助 AI 了解开发 Alife。

是的，没有错，给你的 opencode、codex 之类的 AIAgent 装上，他就真的可以完全全自动的开发 Alife！

### 对于 Alife 中的 AI

此 MCP 对 Alife 本身的 AI 同样起效！你唯一要做的就是给你的 AI 装配上 “开发者模式” 插件，然后向她许愿吧~

（大人，时代变了... AI 自己给自己写代码，还真不是科幻片了🥲）

### 对于人类遗老

我懒得再写文档了，因为维护多个副本实在太麻烦了。

所以这样吧，此 MCP 对应的就是 `Sources/Alife/Alife.Application/AlifeMcpTools.cs`，你直接将此源码当文档看吧，我相信老资历的实力💪

### 插件市场仓库

https://github.com/BDFFZI/Alife.PluginMarket

Alife 是全插件框架，并支持通过在线市场分享自己的插件。在这里，你可以看到 Alife 中目前真正支持的所有功能。

如果你也想参与贡献，同样请使用 alife-mcp，如何上传插件的文档也在其中。

---

## 🏗️ 开发信息 (Development Information)

### 📦 基本依赖

- .NET 10 SDK：编程语言生态
- Python 3.12：本地模型与脚本运行环境（Windows 客户端自动安装嵌入版）
- Semantic Kernel：OpenAI 协议的 LLM 接入
- Blazor + AntDesign：共享界面，Windows 端由 WinForms + WebView2 承载，Android 端由 .NET MAUI BlazorWebView 承载
- Android 构建额外需要 .NET MAUI 工作负载、Android SDK / NDK 与 JDK
- Inno Setup：生成 Windows 安装程序（仅发布时需要）

### 🏛️ 解决方案目录结构

Alife 采用全插件化架构，解决方案按目录分组组织：

```
Sources/
├── Alife/                              # 核心框架
│   ├── Alife.Foundation/               # 基础设施：日志、配置、上下文、镜像
│   ├── Alife.Framework/                # 核心功能：模块机制、系统服务（Models / Services / Utility）
│   ├── Alife.PluginSystem/             # 插件机制：C# 编译、依赖解析、隔离加载，插件市场
│   └── Alife.Application/              # 跨平台应用层：宿主抽象、菜单注册、对话统计、界面基类、环境安装器、MCP 服务
│
├── Alife.Client/                       # 官方客户端
│   ├── Alife.Client/                   # Blazor 共享界面（AntDesign）
│   ├── Alife.Client.Windows/           # Windows 客户端（WinForms + WebView2）
│   ├── Alife.Client.Android/           # Android 客户端（.NET MAUI BlazorWebView）
│   └── Alife.Client.Android.Shizuku/   # Shizuku 接口绑定
│
├── Alife.Function/                     # 官方功能插件，一个目录一个插件
│   ├── Environment/                    # 控制 AI 对话环境
│   │   ├── Developer/                  # 开发者模式 — 让 AI 自行管理和开发 Alife 软件
│   │   ├── Memory/                     # 持久记忆 — 多级指数压缩 + 向量化 + DuckDB 检索
│   │   ├── MessageFilter/              # 消息过滤 — 消息预处理器（注入时间戳、规定输出风格、验证输入输出内容等）
│   │   ├── SystemEvent/                # 主动事件 — 阶梯定时事件，驱动 AI 空闲时自主行为
│   │   ├── TokenStatistics/            # 词元统计 — 记录模型调用的词元开销
│   │   └── VirtualWorld/               # 虚拟世界 — 跨活动共享世界背景，跨角色通讯
│   │
│   ├── Infrastructure/                 # 功能扩展的基础设施
│   │   ├── FunctionCaller/             # Xml 函数执行器 — 流式 XML 调用，支持嵌套/异步/异常等丰富的函数调用需求
│   │   ├── Mcp/                        # MCP服务 — 接入标准的 MCP 协议
│   │   └── Skill/                      # Skill工具 — 接入标准的 SKILL 协议
│   │
│   ├── Instrument/                     # 供 AI 使用的实用工具
│   │   ├── Browser/                    # 网上冲浪 — WebView2 真实浏览器，格式化网页，模拟真实交互点击（仅 Windows）
│   │   ├── Execution/                  # 执行能力 — 在设备上运行命令与 Python 脚本（Android 通过 Shizuku）
│   │   ├── FileService/                # 文件操作 — 专用文件操作工具，便于快速进行编程等复杂文件操作
│   │   ├── ProcessService/             # 进程操作 — 专用进程控制器，使 AI 可以持续仿真交互，抓取输出内容
│   │   ├── TimedTask/                  # 定时任务 — 系统定时功能独立模块，支持定时事件的持久化
│   │   └── Todo/                       # 待办事项 — 提供 AI 任务规划与追踪，记录、完成并回看待办清单
│   │
│   ├── Interaction/                    # 定制 AI 的交互方式
│   │   ├── Auditory/                   # 听觉能力 — 采集麦克风音频，并使用 STT 模型向 AI 发送识别结果
│   │   ├── DeskPet/                    # 桌宠控制和通用 IDeskPet 接口
│   │   ├── DeskPet.Live2D/             # 可选桌宠模型：Live2D
│   │   ├── DeskPet.Video/              # 可选桌宠模型：视频桌宠
│   │   ├── QChat/                      # QQ 聊天 — 接入 OneBot v11 协议，使其支持用 QQ 通讯
│   │   ├── Speech/                     # 语音说话 — 接入 TTS 模型，将 AI 的文本输出实时转换为语音
│   │   └── Vision/                      # 视觉感知 — 接入图像识别模型，窗口截图与窗口统计
│   │
│   ├── Model/                          # 接入各种 AI 模型
│   │   ├── AIModelUtility/             # 提供常用模型处理工具，定义模型接口
│   │   ├── Language.OpenAI/            # 语言对话模型（OpenAI 协议）
│   │   ├── Auditory.SenseVoice/        # 语音识别模型（sherpa-onnx + SenseVoice + silero-vad）
│   │   ├── Speech.EdgeTTS/             # 语音合成模型（edge-tts）
│   │   ├── Speech.Genie/               # 语音合成模型（Genie-TTS）
│   │   ├── Speech.VITS/                # 语音合成模型（sherpa-onnx + VITS）
│   │   ├── Vision.MiniCPM/             # 图像识别模型（MiniCPM-V）
│   │   ├── Vision.Qwen/                # 图像识别模型（Qwen2.5-VL）
│   │   └── Vision.OpenAI/              # 图像识别模型（OpenAI 协议）
│   │
│   └── Recreation/                     # 休闲娱乐插件
│       ├── TableGame/                  # 游戏中心、桌游框架与内置游戏
│       │   └── Games/
│       │       ├── Xiangqi/            # 一起玩中国象棋
│       │       └── Doudizhu/           # 一起玩斗地主
│       ├── GameCompanion/              # 通用游戏陪玩 — 基于视觉与音频采集的通用游戏陪玩系统（仅 Windows）
│       └── McAgent/                    # 一起玩MC — 通过 Numen MCP 连接 Minecraft，让 AI 具备游戏陪玩能力

Demos/                                  # 各功能独立示例工程（多为控制台程序）
Tests/                                  # 功能测试工程
Publish/                                # 发布脚本：Windows 客户端、Android 客户端、插件
```

### 🚢 构建与发布

- `Publish/client-windows.ps1`：发布 Windows 客户端，并生成 Inno Setup 安装程序。
- `Publish/client-android.ps1`：发布 Android 客户端，输出 APK。
- `Publish/plugins.ps1`：构建官方功能插件。
- 产物默认输出到仓库同级的 `Shared\Alife\Outputs` 目录。发布新版本的完整流程见 `.agents/skills/alife-publish/SKILL.md`。

### 📚 开发文档

优先使用上文的 AlifeMcp 接入文档。或者你也可以尝试使用 Copilot、[DeepWiki](https://deepwiki.com/BDFFZI/Alife) 之类的 AI
辅助工具，不过这些生成的资料并不准确。

---

## 📄 许可证 (License)

本项目采用 [GNU Affero General Public License v3.0](LICENSE.md) 许可协议。

---

联系方式：

- 作者 B 站：https://space.bilibili.com/35949109
- QQ 交流群：427674145
