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
- 本体最简：充分发挥MVP、模块化等设计理念，本体为纯框架，功能全可插拔，轻松实现自己的定制化Agent。

---

## 🌟 功能列举 (Functions)

- 🖥️ 双端客户端：同时支持 Windows 与 Android 两个平台，插件框架也全部跨平台。
- 🎨 角色预设：内置各种热门AI娘形象和角色语音，一键创建自己想要的角色。
- 🎭 桌宠交互：通用桌宠交互框架，官方支持Live2D和视频桌宠，具备丰富交互，表情动作和多人互动。
- 👁️ 深度视觉：拍照不怕没人分享，还会没事偷偷看主人，在你游戏工作的时候，陪你一起吐槽。
- 🎙️ 语音对话：放下键盘，用唤醒词叫她一声，高质量且快速的语音识别与流式合成，让你实现通话级体验。
- 🧠 长期记忆：独特常驻记忆系统，稳定强大，超大虚拟上下文，所有记录均可溯源搜索，确保记住生活中的点滴。
- 📱 平台通讯：官方支持 QQ、TG 等通讯平台，出门了也能联系在家的她，还能没事带去见见群友。
- 🤖 自主活动：闲时会自娱自乐，有自己爱好和生活，会主动的找你玩耍分享见闻，就像真实的生命那样。
- 🌐 网上冲浪：拥有一个属于自己的真实浏览器，能够自主上网学习娱乐，让知识不再停滞，每天都有新话题。
- 💻 脚本执行：能在设备上运行命令与 Python 脚本，唱歌绘画，办公辅助，除开对话同时也是一个实用的助手。
- 🎮 游戏陪玩：通过强大且可完全自定义采集器系统，一个插件搞定市面上的所有观战类游戏陪玩。
- ♟️ 桌游大厅：和你的 AI 们一起游玩象棋、斗地主、麻将、飞行棋、扑克等十种内置传统游戏。
- ⛏️ 一起玩MC：通过 Numen MCP 连接 Minecraft，让 AI 真正进入你的游戏世界，陪伴你一起生存冒险。
- 🔗 邻里通讯：支持角色多开，角色之间可以私聊、广播、在世界群聊里碰面，让他们也有自己的社交圈子。
- 🌱 虚拟世界：和桌宠一起种菜、养殖、布置小屋，甚至偷菜经商，将桌面变成属于你的星露谷。
- 🔄 自我升级：允许ai直接编辑插件，并自行编译重载，让ai自己改造自己，不再是一种科幻场景。
- 🛠️ 扩展能力：支持自定义插件，以及接入 MCP、Skills 功能，通过标准化的AI生态，自由方便的扩展功能。
- 💬 Alife 小助手：不知道怎么玩、怎么配置角色，或者想整理角色记忆，都可以找她帮忙。
- 插件市场还有更多......

## ✨ 框架特色 (Features)

- **基于.Net/C#生态开发**：在python,nodejs横行的时代中，难得的C#项目，对大型项目开发友好，Unity开发经验可迁移。
- **极高扩展性的插件环境**：插件在设计之初就有着对整个业务流的全量控制，自定义界面的能力，实际上所有的内置功能也均为插件实现。
- **简单且强大的开发体验**：插件环境支持完全的热编译热重载，自身提供开发专用MCP服务，允许ai直接自己写插件、操作软件环境，实现真正的自我进化。
- **功能高度自包含自动化**：插件可按需自动安装依赖，语音识别、语音合成和 OCR 都有本地模型可选。接入 OpenAI 协议的语言模型时，需要配置 Endpoint、API Key 和 Model ID。
- **纯原生文本的函数调用**：有意默认采用非标准的函数调用，因此对llm没有任何特殊要求，调用过程透明可控，词元开销小，额外支持多种特殊调用方式。
- **稳定持久的自动化记忆**：不使用不可靠的AI自主记忆存储，改为基于类似多级cache思想的一套自动化记忆压缩系统，实现让对话经历伪常驻的效果。
- **节省词元降低开销交互**：对话上下文有意复用会话、分区维护、保持稳定，提示词也是完全由人工手写测试，再配合自实现的函数调用，词元开销非常小。
- **模块化白盒化软件结构**：功能高度模块化，实现简单清晰，很容易就能将单个功能拆离复用。运行信息白盒化，对话和上下文均配专用UI完整显示。

---

## 📸 软件截图 (Screenshots)

<table>
  <tr>
    <td align="center"><img src="docs/screenshots/multiple-pets.png" width="100%" alt="桌宠多开，多个角色在世界群聊中互动"/></td>
    <td align="center"><img src="docs/screenshots/market.png" width="100%" alt="插件市场"/></td>
    <td align="center"><img src="docs/screenshots/game-companion.png" width="100%" alt="游戏陪玩，真央在《卡拉彼丘》对局中实时解说"/></td>
  </tr>
  <tr>
    <td align="center"><b>桌宠多开</b></td>
    <td align="center"><b>插件市场</b></td>
    <td align="center"><b>游戏陪玩</b></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/screenshots/world.png" width="100%" alt="虚拟世界里，DeepSeek 在桌面小屋中安睡，右侧展开人物属性和背包"/></td>
    <td align="center"><img src="docs/screenshots/chat.png" width="100%" alt="开启消息美化的完整背景，真央桌宠在记忆、对话和工具调用旁比心"/></td>
    <td align="center"><img src="docs/screenshots/games.png" width="100%" alt="游戏中心"/></td>
  </tr>
  <tr>
    <td align="center"><b>虚拟世界</b></td>
    <td align="center"><b>完整背景</b></td>
    <td align="center"><b>游戏中心</b></td>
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
  - 增加全新的上限更高的视频桌宠
  - 重构整个前端界面，更新角色工作区，支持八种外观主题
  - 增加插件社区支持评论点赞
  - 增加养成系统将桌面变成星露谷
- **当前**：继续完善精品化现有功能，发展更多实用有趣的插件，完善插件社区。

### 设计理念

1. 以最高扩展性设计框架：客户端本身甚至就是一具空壳，什么都没有，但等于什么都可以有。
2. 以最白盒精简设计功能：以优秀的设计确保代码简洁可读；以完整的内容将交互信息暴露给用户。
3. 以最简单低配设计体验：用最简的操作，最少的token，最低配的硬件，去跑出付费定制般的体验。

---

## 🔌 插件开发 (Plugin Development)

很高兴宣布一件事：Alife 框架本身已经成功 MCP 化啦，这绝对是一次革命性的生产力提升！

### 无头运行与图形界面

`Alife.Application` 的 `AddAlife` 默认使用无头模式。调用 `InitAlife` 后，角色模块可以在构造函数中获取共享的 `ChatMessageStatistics`。声明 `SystemMenu`、`SideBarItem` 或 `CharacterMenu` 的插件也可以在无头环境加载，菜单由图形客户端渲染。

只有必须使用图形界面才能工作的插件才在 `manifest.json` 中声明 `"RequiresUI": true`。无头模式会跳过这些插件的环境安装、编译和加载。官方客户端通过 `AddAlifeClient` 启用图形模式。扩展聊天视图和输入工具的插件（如 `ChatWindow`）仍需引用 `Alife.Client`。

### 对于第三方 AIAgent

打开 Alife 并启用 MCP 服务后，默认地址是 <http://127.0.0.1:18765/mcp>。如果你不懂，没事，直接让你的 ai 接入这个 mcp 服务即可。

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
- Python 3.12：AI模型接入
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
│   ├── BasicAbility/                   # 基础能力
│   │   ├── Developer/                  # 开发者模式 — 让 AI 自行管理和开发 Alife 软件
│   │   ├── Memory/                     # 持久记忆 — 分层压缩对话记忆，支持长期记忆检索
│   │   ├── MessageFilter/              # 消息过滤 — 消息预处理器（注入时间戳、规定输出风格、验证输入输出内容等）
│   │   ├── SystemEvent/                # 主动事件 — 阶梯定时事件，驱动 AI 空闲时自主行为
│   │   ├── Neighbor/                   # 邻里通讯 — 角色私聊、广播与世界群聊
│   │   └── TimedTask/                  # 定时任务 — 系统定时功能独立模块，支持定时事件的持久化
│   │
│   ├── ClientEnhancement/              # 客户端增强
│   │   ├── Assistant/                  # Alife 小助手
│   │   ├── CharacterPresets/           # 角色预设
│   │   ├── ChatHistory/                # 对话上下文
│   │   ├── ChatWindow/                 # 对话看板
│   │   └── TokenStatistics/            # 词元统计 — 记录模型调用的词元开销
│   │
│   ├── FunctionalInterface/            # 功能接口
│   │   ├── FunctionCaller/             # Xml 函数执行器 — 流式 XML 调用，支持嵌套/异步/异常等丰富的函数调用需求
│   │   ├── Mcp/                        # MCP服务 — 接入标准的 MCP 协议
│   │   └── Skill/                      # Skill工具 — 接入标准的 SKILL 协议
│   │
│   ├── Instrument/                     # 供 AI 使用的实用工具
│   │   ├── Browser/                    # 网上冲浪 — 浏览网页、点击和下载（Windows / Android）
│   │   ├── ComputerUse/                # 键鼠操作
│   │   ├── Execution/                  # 执行能力 — 在设备上运行命令与 Python 脚本（Android 通过 Shizuku）
│   │   ├── FileService/                # 文件操作 — 专用文件操作工具，便于快速进行编程等复杂文件操作
│   │   ├── ProcessService/             # 进程操作 — 专用进程控制器，使 AI 可以持续仿真交互，抓取输出内容
│   │   └── Todo/                       # 待办事项 — 提供 AI 任务规划与追踪，记录、完成并回看待办清单
│   │
│   ├── Interaction/                    # 定制 AI 的交互方式
│   │   ├── Auditory/                   # 听觉能力 — 采集麦克风音频，并使用 STT 模型向 AI 发送识别结果
│   │   ├── DeskPet/                    # 桌宠控制和通用 IDeskPet 接口
│   │   ├── QChat/                      # QQ 聊天 — 接入 OneBot v11 协议，使其支持用 QQ 通讯
│   │   ├── Speech/                     # 语音说话 — 接入 TTS 模型，将 AI 的文本输出实时转换为语音
│   │   └── Vision/                      # 视觉感知 — 接入图像识别模型，窗口截图与窗口统计
│   │
│   ├── Model/                          # 接入各种 AI 模型
│   │   ├── DeskPet.Live2D/             # 可选桌宠模型：Live2D
│   │   ├── DeskPet.Video/              # 可选桌宠模型：视频桌宠
│   │   ├── Language.OpenAI/            # 语言对话模型（OpenAI 协议）
│   │   ├── Auditory.SenseVoice/        # 语音识别模型（sherpa-onnx + SenseVoice + silero-vad）
│   │   ├── AuditoryKeyword.Zipformer/ # 语音唤醒词
│   │   ├── Speech.BertVITS2/           # 语音合成模型（Bert-VITS2）
│   │   ├── Speech.EdgeTTS/             # 语音合成模型（edge-tts）
│   │   ├── Speech.VITS/                # 语音合成模型（sherpa-onnx + VITS）
│   │   └── Ocr.Rapid/                  # 本地文字识别
│   │
│   ├── Utility/                        # 插件公共库
│   │   ├── AIModelUtility/             # 提供常用模型处理工具，定义模型接口
│   │   ├── Rendering/                  # 原生渲染
│   │   └── UIUtility/                  # 共享界面组件
│   │
│   ├── _Obsolete/                      # 已弃用的插件
│   │   ├── Speech.Genie/               # 语音合成模型（Genie-TTS）
│   │   ├── Vision.MiniCPM/             # 图像识别模型（MiniCPM-V）
│   │   ├── Vision.Qwen/                # 图像识别模型（Qwen2.5-VL）
│   │   └── Vision.OpenAI/              # 图像识别模型（OpenAI 协议）
│   │
│   └── Recreation/                     # 休闲娱乐插件
│       ├── VirtualWorld/               # 虚拟世界 — 桌面场景、角色属性、背包、商店与生活模拟
│       ├── Mindustry/                  # Mindustry 陪玩
│       ├── Unturned/                   # Unturned 陪玩
│       ├── TableGame/                  # 游戏中心、桌游框架与内置游戏
│       │   └── Games/                  # 十款桌游，例如
│       │       ├── Xiangqi/            # 一起玩中国象棋
│       │       └── Doudizhu/           # 一起玩斗地主
│       ├── GameCompanion/              # 通用游戏陪玩 — 基于视觉与音频采集的通用游戏陪玩系统（Windows / Android）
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
