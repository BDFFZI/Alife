# AGENTS.md —— Alife 开发规范

适用范围：`Sources/`、`Demos/`、`Tests/` 下的全部代码。本文件是所有开发会话的通用起点，规范内容以本文为准。

## 0. 最高优先：只写必要的代码

这是本项目最重要的规则，其余规则都是它的推论。

- 奥卡姆剃刀：如无必要，勿增实体。没有新增信息、没有真实调用方、或只是重复说明现状的标签、提示、状态、字段、类型、抽象，一律不加；已经加的应当删除。
- 只解决当下明确的需求，不要揣测尚未被提出的需求。抽象、接口、扩展点、配置项只为“现在”写：要么已有真实调用方，要么分支数量已不可控（见 §2 开闭原则）。只有“以后可能会用到”这一条理由的，一律不写。
- 不写可能生效、不确定是否需要的“兜底代码”。如果某个分支、判空、重试、降级在正常情况下永远不成立，那它就不是健壮性，而是掩盖问题的噪音。
- 删掉比留下更好。一个没有被任何调用方使用的参数、方法、类、配置字段，就是负债。
- **插件接口直接修改原定义。** 同步更新受影响的调用方并重新编译插件。不要只为让旧插件 DLL 免重编而保留旧签名、转发重载或兼容层。
- **不保留历史依赖。** 模块、配置或数据格式变更时，直接使用新定义。除非用户明确要求，不写自动迁移、旧标识映射或旧格式兼容代码，不自动改写用户已有配置或数据。
- 代码量不是成果。不要用“考虑得很周全”的写法（大量判空、try-catch、日志、注释）来刷量。
- 不确定就用最直接的实现。经验不足时的“小巧思”通常会变成拖慢项目的枷锁。
- **确定性优先**：不要写“可能会生效”的代码。新增或修改的路径必须能说明触发条件、真实调用方和验证方式；编译通过不等于功能生效。无法确认会被执行的兜底、绑定、入口一律不写，已经写的删除。
- **功能冲突先沟通**。新需求与现有功能冲突，或需要绕过现有机制才能实现时，先向用户说明冲突原因、可选方案和各自影响，取得明确确认后再实施。即使改动在本会话职责范围内，也不得擅自绕过、停用、删除或改变原有行为。
- **功能归属边界（硬约束）**：每个功能只放在真正拥有它的项目里。不是该项目的功能，就不要修改该项目的代码，也不得以“通用”“方便复用”为理由把具体功能塞进公共层或无关项目。完成需求时只允许改动功能归属项目及真实必要的接口调用方；删除该功能时，应当只需改动它的归属项目。
- **按会话职责限定修改范围**：动手前先查看当前会话名称，结合用户明确指定的插件或职责确定范围。无法读取标题或标题含义不清时，以用户明确说明的范围为准，仍不明确再询问。可以查阅依赖和调用方，但要修改范围外的其他插件、公共库或其他模块，须先说明原因、范围和影响，取得用户明确确认。即使是直接依赖或必要的接口调用方，也不能自行扩大范围。
- **修改客户端前须经用户确认**：插件功能应在插件内实现。任何客户端改动（包括共享界面、各平台宿主和客户端公共接口）都须事先说明原因、范围和影响，并取得用户明确确认。用户对插件需求的授权不包含修改客户端。
- **通用层只放通用能力**：客户端通用脚本、公共基类和跨平台层不得承载某个插件或某个具体界面的行为。具体交互留在插件自己的 Razor 组件或插件 `Resources` 中；能由 Razor 事件完成的行为，不引入通用 JS。

## 1. 项目结构

```
Sources/
  Alife/                       核心库，无可执行入口
    Alife.Foundation           基础设施：日志、配置、上下文、镜像
    Alife.Framework            核心功能（M）：Models（ModuleAttribute、IConfigurable、Interactor）、Services（`*System`，DI 单例注册）、Utility
    Alife.PluginSystem         插件机制：PluginContext（C# 编译、依赖解析、AssemblyLoadContext 隔离加载）、PluginMarket（安装与提供）
    Alife.Application          跨平台应用层：Abstract（IAlifeApplication / IAlifeWindow / IAlifeProcess）、ModuleUIBase、PluginEnvironment（NuGet / pip 安装器）
  Alife.Client/                宿主（P + V）
    Alife.Client               Blazor 共享 UI 库（AntDesign；Components/Pages 下 `*Page`，界面组件 `*UI`；UI 扩展契约 UIAttribute / UIAttributeSystem / SideBarItem / SystemMenu / ChatInputTool，对话状态 ChatMessageStatistics / ChatWindowSettings，角色工作区 CharacterMenu）
    Alife.Client.Windows       Windows 宿主：WinForms + WebView2 + Blazor Hybrid
    Alife.Client.Android       Android 宿主（含 .Shizuku）
  Alife.Function/              功能插件，一个目录一个插件：`[Module]` 模块类 + 可选 `*UI.razor`；纯共享库插件可以没有 `[Module]`（如 `AIModelUtility`），manifest.json 声明版本与环境依赖
Demos/                         各功能独立示例工程（不依赖完整客户端即可运行）
Tests/                         单元测试
Publish/                       发布脚本（client-windows / client-android / plugins + Inno 模板），产物默认输出 Desktop\Shared\Alife\Outputs
Directory.Build.props          全局设置：net10.0、Nullable enable
```

分层依赖（箭头指向被依赖方，由项目引用强制执行）：

```
Alife.Client.Windows / Alife.Client.Android
  → Alife.Client → Alife.Application → { Alife.Framework, Alife.PluginSystem } → Alife.Foundation
Alife.Function.*（插件）
  → Alife.Framework / Alife.PluginSystem（需要共享界面基类的插件可引用 Alife.Application，需要 UI 扩展特性的插件可引用 Alife.Client）
```

- 插件之间允许直接项目引用，现有公共底座插件：`FunctionCaller`、`MessageFilter`、`Speech`、`Vision`、`AIModelUtility` 等；插件不得引用宿主（`Alife.Client.Windows` / `Alife.Client.Android`），需要 Blazor UI 扩展特性的插件可引用 `Alife.Client`。
- 运行链路：宿主 `Program` 组装 DI 容器 → `ModuleSystem` 发现并注册 `[Module]` 类 → 模块界面依据 `ModuleAttribute`（`editorUI` / `globalUI`）渲染；宿主界面自身的菜单是插拔式的，`UIAttributeSystem` 统计所有 `UIAttribute`（`SideBarItemAttribute` 侧栏按钮 / `SystemMenuAttribute` 系统管理菜单）并按开关交给宿主页面用 `DynamicComponent` 渲染。菜单的身份一律是组件类型本身（`UIAttribute.IdentityOf`），特性只带显示与排序字段：`SystemMenu` 是「声明 + 内容组件」一对（宿主画菜单、组件是内容），`SideBarItem` 只有排序，按钮长相与点击行为全写在组件里（不继承任何基类）。它们的 `Order` 语义一致：越大越靠上，默认 0 落在最下面，所以客户端自带界面一律 ≥ 10、插件插队用中间值，插件不写 `Order` 就自动排在末尾。`CharacterMenu` / `CharacterMenuAttribute` 属于 `Alife.Client` 的角色工作区页面，不作为插件扩展点。
- 插件可用的扩展点只有三类：`[Module]`（功能注入点，由 `ModuleSystem` 按加载上下文注册/卸载）、`[InitializeOnLoad]` / `[UninitializeOnUnload]`（成对的公开静态生命周期函数，进程级挂接与摘除，见 §9）、`UIAttribute` 派生特性（声明一个可插拔界面）。除此之外不要为插件开新的入口。
- `Resources/` 只放随插件分发、运行必需的文件；缓存、`bin` / `obj`、临时产物和备份不进源码或资源目录，需要留档交给 git。
- 资源文件和类型目录用英文、名称能自解释，类型目录用复数，同一目录保持同一种语言；资源变多时先按模块、再按类型分目录，多个模块共用的资源放共同父级，不要复制多份。
- 第三方依赖优先用 NuGet / `manifest.json` 声明，不把 DLL 随手丢进源码目录。
- 插件清单里的 NuGet 版本写下界（`>=x.y.z`），不写 `==`：精确锁定会与其他插件对同一包的更高要求合并成矛盾，导致环境安装失败。只有任意版本都可用的引用（如 `Microsoft.Windows.SDK.NET.Ref`）才留空；留空等价于 `>=0.0.0`，会解析到最低可用版本。
- 核心逻辑尽量能单独验证：优先放进 `Demos/` 或 `Tests/`，不要只能靠手工点整个应用确认。
- **开发插件前必读**：先通过 AlifeMCP 阅读 `ReadAlifeFrameworkGuide`、`ReadFunctionDevelopmentGuide`、`ReadPluginManifestDemo`、`ReadPluginModuleDemo`（也可直接阅读 `Sources/Alife/Alife.Application/AlifeMcpTools.cs` 中对应文档），了解现有框架、接口、依赖注入及插件机制，优先复用现有能力。
- 开发插件前端（Blazor UI）前先完整阅读 `.agents/skills/alife-blazor-plugin-ui/SKILL.md`。
- 发布新版本前先完整阅读 `.agents/skills/alife-publish/SKILL.md`。

## 2. 设计原则

### 开闭原则（关键）

当代码里出现 `if` / `switch` 分支，且分支数量不确定、可预见还会继续增加时，禁止用条件分支实现。应改为委托、抽象类、接口等，由外部实现原本的分支代码。

```csharp
// 错误：分支数量不确定，每加一种就要改这里
if (mode == GuideMode.Route) { ... }
else if (mode == GuideMode.Area) { ... }
else if (mode == GuideMode.Free) { ... }
```

判断依据很简单：**你能不能说出这个分支最多有几个**。说不出，就是违反开闭原则，必须重新设计。

### 单一职责与接口隔离

- 一段代码被分支，但某些场景下又完全不执行，说明它在那些场景中是多余实现，存在功能耦合。应进一步拆分，保证每个功能路径上执行的都是必要代码。
- 一个类只承担一件事。类名里出现“And”“Manager”“Helper”“Utility”通常是职责不清的信号。

### 高内聚低耦合 = 模块化

“模块化”不是逻辑上的功能独立，而是**随拆随删**：任何单一功能都能被单独拎出来，或删掉而不影响其他功能。

- 依赖必须是单向的、有明显层次隔离的。一个分支不允许影响另一个分支。
- 最小知识原则：只依赖你直接需要的东西，不要顺着调用链去拿别人的内部状态。
- 模块按函数设计：输入依赖、对外服务、内部实现三段分开；调用方只通过输入和输出接线，不读模块内部状态。
- 判断标准：如果一个功能无法在十分钟内单独迁移或删除，它的依赖关系就是错的。

### 分层（MVP / DDD 的 .NET 落地）

| 角色 | 本项目中的体现 |
| --- | --- |
| M（模型，核心功能） | `*System` / `*Service`：`Alife.Framework` 的 Services、各 `Alife.Function.*` 的功能服务 |
| V（视图，用户界面） | `*UI`：Razor 组件，只负责呈现与输入，不含业务逻辑 |
| P（主持人，驱动流程） | `*Page`：Razor 页面与宿主入口类，桥接并激活各模块，推动流程 |

规则：

- M 与 P 必须分离，V 不得直接依赖具体实现。
- 依赖只允许上层调用下层，不允许跨层调用，更不允许反向依赖。
- 分层由项目与程序集边界强制执行：跨层依赖通过项目引用暴露，未公开的成员留在 `internal`，用编译器约束代替自觉。
- 不要为了“分层”而分层。没到几十上百个模块的规模，就不要提前引入完整 DDD 的目录结构与分层仪式。

### 设计自检四问

每次交付前，逐条检查自己写的代码：

1. 是否存在数量不定的条件判断？→ 需要抽象（开闭原则）。
2. 是否存在结果恒定的条件判断？→ 存在多余实现，需要拆分。
3. 是否存在成段的复制粘贴？→ 需要封装复用，否则“一次调整、到处要改”。
4. 是否无法轻易迁移单个功能？→ 依赖关系有问题，需要解耦。

### 少用懒加载

懒加载把初始化推迟到首次使用，调用方容易误以为对象已经就绪；它还会引入额外的状态、判空和并发处理，违背奥卡姆剃刀。能在明确入口一次性初始化的，就不要懒加载。

## 3. 明确禁止的写法

以下写法是在给项目挖坑，不是健壮性：

- **无意义的判空**：内部函数的参数由调用链保证非空时，不要写 `if (x == null) return;`。项目已全局启用 `Nullable`，可空性直接写在类型里（`T` 非空、`T?` 可空），装配契约用 `required` / `notnull`；`[NotNull]` 只用于类型表达不了的场景，而不是运行时兜底。参数不对劲就应该报错，而不是静默返回。
- **掩盖错误的兜底**：不要用自动创建、默认值、重试或 `try-catch` 把本应暴露的编程错误（空依赖、重复实例、非法状态、缺失配置）压下去。只有真实场景会发生时才写分支，否则让异常直接抛出来。
- **吞异常的 try-catch**：不要捕获异常后什么都不做，也不要只 `ex.Message` 丢失堆栈。要么不捕获，让异常自然上抛；要么在真正需要恢复的地方处理，并完整保留异常对象。
- **无意义的日志**：`Log("准备开始游戏")` 这类流水日志只消耗性能、淹没真正的错误。日志只在确有诊断需求时写，且要能被定位。
- **无意义的注释**：不要用注释把成员名翻译一遍，不要给每个属性写 `<summary>`。注释只解释用法、约束和特殊情况。
- **复制粘贴式编码**：出现整段复制粘贴时先封装。
- **流式输出的逐块渲染**：模型回调是 per-chunk 的（每秒上百次），在回调里直接 `StateHasChanged` 会让整个消息列表、AntDesign 子组件和整段流式文本每秒重排上百次（实测峰值 234 次/秒 DOM 更新、单帧 237ms）。渲染要合并到固定节拍（如 60ms，只在内容还在变时持续刷新），或者只重渲染真正变化的那一条消息。
- **流式文本的字符串拼接**：`text += chunk` 每来一块都要复制整串（O(n²)，长思考会直接把临时串推进 LOH）。累积用 `StringBuilder`，对外仍暴露 `string` 属性，交给 Blazor 按值比对跳过未变化的节点。
- **在回调里做重活**：采集、网络、模型回调只做拷贝和入队，解析、渲染、写盘交给独立任务；不要在回调里同步等待或调用会阻塞的 `Stop` / `Dispose`。
- **顺手多写**：不要顺手加未要求的参数、未使用的配置项、未接入的分支、未使用的 using 与字段；IDE 标灰的成员就是负债。
- **花里胡哨的“高级”写法**：不为展示技巧而写复杂代码，不引入项目未采用的框架、模式或第三方库；非核心功能优先用成熟依赖，不重复造轮子，但只为当前需求引入。

## 4. 结构规范

让最常用的成员排在前面，让相关的成员排在一起。排序优先级从高到低：

1. 访问修饰符：公开 → 保护 → 私有。
2. 是否静态：静态 → 非静态。
3. 成员类型：数据定义（enum 等）→ 事件 → 字段 → 属性 → 函数。
4. 逻辑关系：生命周期回调、成对函数（`Open` / `Close`）相邻。

覆写的生命周期/事件回调只由框架调用，按私有成员排序：放在该类私有字段之后、其他函数之前。

```csharp
public class Door
{
    public enum State { Closing, Opening, Opened }

    public event Action? Opened;
    public event Action? Closed;

    public State CurrentState => currentState;
    public Func<bool> OpenCondition => openCondition;

    public Task OpenAsync() { ... }
    public Task CloseAsync() { ... }

    State currentState;
    Func<bool> openCondition;
}
```

模块内分区：对外服务（属性、公开方法）放顶部，实现细节放尾部。

## 5. 命名规范

- 统一英文命名，不用汉语拼音；把驼峰拆开后必须能在翻译软件中得到正确的中文意思。
- 普通实例字段用驼峰命名法；非私有成员用帕斯卡命名法。
- 常量与 `static readonly` 成员属于类型级共享状态，一律用帕斯卡命名法（`MaxRetryCount`、`SilkMagic`），不因访问级别而改用驼峰。
- 名字怕短不怕长，不要缩写；事实标准缩写（`Db`、`Id`、`Html`）除外，缩写时首字母大写、其余小写。禁止 `A`、`B`、`Ab` 这类无法解读的名字。
- 不用下划线，不用匈牙利命名法（不需要在名字里写类型）。
- 无意义名称禁止出现；名称必须能自注释。循环下标 `i` / `j`、坐标 `x` / `y` 这类约定俗成的短名除外。
- 静态类表示一项功能，名称使用功能名词（动名词），不要用执行者或工具名词。例如 `AudioRecording`、`AudioDecoding`，不要写 `AudioRecorder`、`AudioDecoder`。
- UpperCamelCase 标识符（类型、方法、属性等）中的数字单位也按单词拆分，参考 Rider 的 `Methods` 规则：写 `DecodeFileTo16KMonoFloat`，不要写 `DecodeFileTo16kMonoFloat`；注释和界面文案仍按标准单位写 `16kHz`。

| 类型 | 规则 | 示例 |
| --- | --- | --- |
| 接口 | 类名加 `I` 前缀 | `IConfigurable` |
| 泛型 | 类型名加 `T` 前缀 | `TConfig` |
| 函数 | 动作，主动语态 | `OpenDoor` |
| 事件 | 动作，被动语态；函数开头或中途触发用进行时，结束时用过去时 | `DoorOpening`、`DoorOpened` |
| 事件处理函数 | 对应事件名加 `On` 前缀 | `OnDoorOpened` |
| 字段 | 名词（可加形容词），被动语态，小驼峰 | `isDoorOpening` |
| 属性 | 与对应字段同名，公开时大写开头 | `IsDoorOpening` |

功能命名的后缀约定：

| 功能 | 约定 |
| --- | --- |
| 提供核心功能服务的类（M） | `+System` / `+Service` |
| 界面相关的类（V） | `+UI` |
| 驱动并链接模块的类（P） | `+Page` |
| 配置类 | `+Config` |
| 静态单例（仅容器注册不可行时） | `Instance` |

## 6. 实现规范

- 非常量字段不允许公开，用属性代替（属性可以验证操作、控制写入时机）。
- 依赖通过构造函数显式声明（本项目使用 `Microsoft.Extensions.DependencyInjection` 与主构造函数），由容器注入；不要在方法内部临时 `GetService` / `new` 一个已注册的服务兜底。
- 初始化集中在构造函数或明确的初始化入口，不要散落在各处：构造函数只做依赖装配和轻量初始化，后台任务、I/O 和可能失败的外部调用放到显式启动入口。存在顺序依赖时，用容器注册顺序或显式的初始化调用把顺序写清楚。
- 需要长期运行的任务（采集、监听、轮询）成对提供启动与停止入口，由调用方决定何时开始；不要构造即永久运行。
- 自己创建的可释放资源用 `using` / `await using` 确定性回收；需要跨方法持有时实现 `IDisposable` / `IAsyncDisposable`，不靠终结器，`Dispose` 可重复调用。
- 能用 `await` / `async` 就不要用回调、事件、`ContinueWith` 拼异步；统一实现方式。
- 不要用 `.Result` / `.Wait()` / `.GetAwaiter().GetResult()` 把异步压成同步；调用链一路 `async`，只有进程入口等确实无法异步的地方才允许阻塞。
- 不要新增无用的抽象（多余的接口、基类、包装类）与控制反转仪式。

## 7. 可读性规范

- 省略默认修饰符（`private` 等），减少阅读量：写 `int value;` 而不是 `private int value;`。
- 所有 partial 方法都必须显式写出访问修饰符（包括 `void` partial），不要依赖默认 `private`；共享声明与各平台实现保持一致。
- 区分“取反”和“判否”：判否写显式的比较 `if (isDoorOpened == false)`，取反逻辑才用 `!`（`bool isDoorClosing = !isDoorOpened;`）。不要用 `!` 表达判否。
- 不用 `var`；显式写出类型信息。目标类型明确的场合用 `List<int> b = new();` 这类语法糖。
- `if` 多层嵌套改为级联布局，提前 return，让各分支相互独立。
- 任何变量、函数都保持最小作用域，只放在真正使用它的环境中；局部函数优于私有方法。
- 优先使用新式 C# 语法（模式匹配、`?.`、`??`、元组、目标类型 `new`、集合表达式等）减少代码量，但要考虑代价：LINQ 可能带来 GC；本项目为性能敏感场景，热点路径（循环、每帧、序列化）以手写实现为准。

```csharp
// 错误：嵌套布局，代码块重合
if (a)
{
    if (b)
    {
        if (c) { ... }
    }
}

// 正确：级联布局，各代码块相互独立
if (a == false) return;
if (b == false) return;
if (c == false) return;
...
```

## 8. 其他原则

- 标准的目的是提高可读性与可维护性，不是面子工程。规则不适用时说明理由，不要为了“符合规范”增加无意义的形式。
- 先读懂再改：动手前先看现有实现和调用链，不整段重写；不要用兜底把报错压下去，找到根因再改。
- 及时修改代码。需求会变、结构会变，发现违反原则就立刻调整，不要偷懒；做好隔离后，再大的改动也只会烧在一个模块内。
- 没有框架是最好的框架。不要提前设计全局框架，先接到需求、实现功能、按需复用与调整。
- 不写 Demo 版代码，不做“以后要重构”的临时实现。
- 改动范围最小，不顺手修改无关代码。

## 9. 运行与验证

### 9.0 标准工作流：回归测试、隔离实测、通过 MCP 重载插件

所有开发会话完成代码或资源改动后，按以下顺序验证。以不打断用户正在使用的客户端为默认目标。只改文档时，核对涉及的命令、路径和说明即可。

1. **相关单元测试。** 确认改动的真实入口和预期结果，运行 `Tests/` 下对应的测试项目或用例，如 `dotnet test Tests/Alife.Test.DeskPet/Alife.Test.DeskPet.csproj -c Debug`。修复缺陷时尽量先复现，再用相同输入回归。缺少现成用例时，用可重复的最小测试覆盖本次行为，适合长期保留的回归用例放入职责范围内的测试项目。
2. **隔离运行验证。** 按 §9.2 选择独立测试程序或完整客户端副本，加载本次改动，实际触发功能。按 §9.6 检查正常路径、相关异常或中断、结束后的恢复。涉及插件发现和界面时，验证扫描、注册和渲染。构建成功、服务返回成功都不能单独证明用户看到了预期效果。
3. **每次改完插件都通过 MCP 重载。** 插件代码或资源改动通过前两步验证后，交付前按 §9.3 核对工作树、客户端进程、MCP 端口和角色状态，主动在用户当前客户端调用 `reload_plugin` 定向重载本次修改的插件，方便用户直接测试，无需另等用户要求。重载后核对插件、模块、日志、实际效果和原有角色状态。若客户端未运行、无法确认目标实例或重载失败，明确告知用户哪些改动尚未生效及原因。

热重载可能短暂影响正在使用的功能。测试不占用用户的真实对话，不擅自启停角色、重启客户端、清空共享缓存或改写真实数据。需要超出既有授权时，先说明影响并取得确认。

交付时简述测试范围、关键结果和未验证项。区分模拟输入、真实模型、隔离窗口和用户主实例。遇到设备、依赖等限制，继续完成可独立验证的部分，明确说明剩余限制。

### 9.1 启动前先把插件编出来

- Windows Release 版可用目录结构隔离测试：在临时目录下并列放置 `Alife.Client/` 和 `Storage/Plugins/`，从前者启动 `Alife.Client.Windows.exe`。宿主从程序目录逐级向上查找最近的 `Storage`（单数），并在同一级默认使用 `Runtime` 和 `Temp`。使用干净的客户端配置，避免 `storage_path`、`runtime_path` 或 `temp_path` 覆盖这些路径。
- 将待测源码插件按发布包结构放入 `Storage/Plugins/<插件 ID>/`，包括根目录的 `manifest.json`、源码、生成的 Razor C# 和所需资源。新手引导会跳过已识别为已安装的插件，便于验证当前源码，无需从市场重新下载这些插件。Debug 版的插件路径仍以源码目录规则为准。

- `PluginContext.GetPluginFiles` 在 Debug 下只保留 `obj\Debug\**\generated`（Razor 源生成器产出的 `.g.cs`），其余 `bin`、`obj` 一律跳过。所以含 `.razor` 的插件**必须先 `dotnet build`（Debug）生成 g.cs**，运行时才编得过；否则日志全是「模块编译失败」，插件界面集体缺席，真问题被噪音盖住。
- 插件包含 `.razor` 时，工程必须使用 `Microsoft.NET.Sdk.Razor`，否则 `dotnet build` 不会生成可被插件加载器收集的 `obj\Debug\<TFM>\generated\...\*_razor.g.cs`。`Resources` 是唯一随插件包分发的运行资源目录，不要把源码、JAR 或其他运行文件依赖放到它之外。

```powershell
Get-ChildItem Sources\Alife.Function -Recurse -Filter *.csproj |
    ForEach-Object { dotnet build $_.FullName -v q --nologo }
```

- 上面的全量构建适用于首次准备完整隔离环境。日常改动优先构建目标项目及所需依赖。需要验证完整重编译流程时，在隔离实例的「系统管理 → 插件环境」中点「重新编译所有插件」。
- 插件由插件系统按目标平台编译，平台实现直接用 `#if WINDOWS` / `#if ANDROID` 区分，不要写 `#if !ANDROID` 之类的反向兜底。
- 合格线：`alife.log` 里「模块编译失败」「加载 xxx 插件失败」计数为 0。环境正常之后再去看功能，否则任何界面缺失都说明不了问题。
- Release 不做上面的目录过滤，插件目录里留构建产物会被重复加载：别把 `bin`、`obj` 留在插件目录。
- **确认运行时加载了本次代码。** `dotnet build` 不更新 `Runtime\CompiledPlugins\<插件>.dll`。现有实例中，MCP 的 `reload_plugin` 通过 `PluginSystem.ReloadPlugin` 调用 `ReloadPluginDll(pluginId, true)`，会删除目标插件的旧 DLL 并重新编译。重载后检查实际行为。仍像旧版时，先核对实例、源码目录、Razor 生成文件、运行时 DLL 和编译日志。
- 插件清单新增 NuGet 依赖后，若启动配置里的「确保环境」是关闭的，运行时编译会因缺少新引用报 `CS0246`。到「插件环境 → 同步环境」（MCP 的 `reload_plugin_environment`）重新解算一次即可；通过插件市场安装/更新时该步骤会自动执行。

### 9.2 启动与驱动界面

#### 选择隔离方式

先用 `Get-Process Alife.Client.Windows -ErrorAction SilentlyContinue | Select-Object Id, Path` 记录已有实例。保留用户正在使用的进程。单独复制 EXE 或更换调试端口仍会共用配置和 WebView2 数据，可能导致白屏、配置互相覆盖，甚至清空对方的临时目录。

**独立测试程序。** 单个模块、服务、组件或窗口能独立驱动时，优先复用已有测试或在仓库外创建临时测试工程。

1. 引用当前待测项目，使用真实模块、资源和需要验证的宿主实现。用测试角色、素材副本、样例消息和可控的模型答复驱动它。鼠标与键盘事件定向发送给测试窗口，避免移动用户的真实鼠标或抢焦点。
2. 使用 Alife 基础设施时，可在测试工程实现 `IAlifeFoundation`，通过 `AddAlifeFoundation<T>()` 注册。将 `StorageFolderPath`、`RuntimeFolderPath`、`TempFolderPath` 指向本次独立目录，初始化前核实路径。WebView2 使用独立用户数据目录。需要替换系统临时目录或调试端口时，只对测试进程设置。
3. 通过真实入口触发并断言可观察结果。界面检查 DOM 和截图，原生窗口问题检查桌面合成结果。例如排查透明窗口黑边时，固定 DPI 和操作顺序，对比交互前后窗口尺寸和黑色像素列数。直接实例化模块只能验证已驱动的路径，涉及运行时扫描、注册或热重载时还要用插件加载器验证。
4. 结束时释放模块、窗口和测试进程，检查主实例仍在。临时工程、测试数据和截图留在仓库外，不随插件分发。

**完整客户端副本。** 需要验证宿主启动、插件发现、跨模块装配或完整导航时，使用以下方式。

1. 在仓库外新建本次专用目录，复制当前待测源码（含未提交改动）、构建配置和所需插件。按 §9.1 在副本里独立构建，使用测试角色与样例消息，避免带入真实凭据和自动激活设置。
2. Windows 默认从 `%USERPROFILE%\.config\alife\config.json` 读配置。已验证的做法是仅在副本的 `Alife.Foundation/AlifeConfig.cs` 中把 `ConfigFilePath` 指向副本内的独立配置文件，重新编译后再启动。涉及范围外代码或客户端改动时仍按 §0 事先确认，隔离补丁和测试数据不写回正式项目。
3. 在独立配置中将 `storage_path`、`runtime_path`、`temp_path` 分别设为副本下 `Storage`、`Runtime`、`Temp` 的绝对路径。启动前核对三者均未指回主实例。`MainForm` 使用 `Runtime\AlifeMainWindow` 作为 WebView2 用户目录，插件缓存也依赖独立的 Runtime。应用启动会清空 Temp。
4. 纯界面验证时可将配置项 `AlifeClientConfig` 设为 JSON **字符串** `"{\"McpServer\":false}"`。若要验证 MCP，则在该字符串内开启 `McpServer` 并指定空闲的 `McpServerPort`。另选空闲的 CDP 端口，只给测试进程设置 `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`，后续脚本使用实际端口。
5. 从副本输出目录启动测试 EXE，记录 PID 和完整路径。用测试端口的 `/json` 找到页面，核对测试角色或其他独有标记后再操作。只检查副本日志、配置与缓存，只按已核实的 PID 和路径关闭测试实例。结束后确认用户原进程仍在。

#### 在已隔离的工作目录中启动测试实例

在隔离副本根目录使用 PowerShell 7.4 或更高版本。`$testCdpPort` 取本次选定的空闲端口，`$testExe` 按副本实际输出路径填写。

```powershell
$testExe = (Resolve-Path 'Outputs/Alife.Client.Windows/Debug/net10.0-windows10.0.19041.0/win-x64/Alife.Client.Windows.exe' -ErrorAction Stop).Path
$testProcess = Start-Process -FilePath $testExe -WorkingDirectory (Split-Path $testExe) -WindowStyle Hidden -PassThru -Environment @{
    WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = "--remote-debugging-port=$testCdpPort"
}
```

- 限时轮询 `http://127.0.0.1:$testCdpPort/json/list`，用 CDP `Runtime.evaluate` 核对目标页面的独有标记。主界面还要等 `.alife-rail` 出现再操作。超时检查测试日志，避免默认使用第一个页面。
- 若本机已有 `C:\AlifeTest` 下的 CDP、MCP 或性能测量脚本，先核对脚本实际连接的端口和目标实例，再按需复用。发消息的测试只在测试角色上进行。
- 截图优先 CDP `Page.captureScreenshot`：它取的是 WebView2 自己的合成结果，锁屏（`LogonUI` 在跑、GDI 只能截到全黑）时照样能拿到页面图，验证明暗主题这类纯界面问题基本不依赖桌面状态。
- 检查原生窗口边缘等桌面合成效果时，在测试窗口可见且无遮挡时使用 `Graphics.CopyFromScreen`。先设置 `SetProcessDpiAwarenessContext(PER_MONITOR_AWARE_V2)`，再用 `GetWindowRect` 取实际像素范围。只操作已核实归属的测试窗口，不移动、最大化或置顶用户窗口。
- 截图产物别放在应用的 Temp 目录下，应用启动会把它整个清空（`InitAlifeFoundation` 递归删除 `TempFolderPath`）。
- 截图只读 DOM，不要为了取干净的图去改运行中页面的样式（例如 `style.display='none'` 藏掉装饰元素）：改动会留在用户正看着的那个窗口里，看起来就像功能坏了。
- 日志在当前实例的 `TempFolderPath\alife.log`，读取时使用 `FileShare.ReadWrite`。配置文件位置见本节开头，`UIAttribute:` 前缀的键是界面开关状态，验证完复原。

### 9.3 MCP：程序化控制客户端

客户端启动时自带 MCP 服务（`AlifeMcpTools`，默认 `http://127.0.0.1:18765/mcp`，Streamable HTTP），验证时可以用它代替手工点界面读写系统状态。

- 三步连接：POST `initialize`（从响应头取 `Mcp-Session-Id`）→ POST `notifications/initialized` → 之后每个请求都带上 `Mcp-Session-Id`。`Accept` 写 `application/json, text/event-stream`，响应可能是 SSE，取 `data:` 那行再解析。
- 通过 `tools/list` 查询当前实例提供的工具。常用的有 `list_characters_in_system`、`list_modules_in_system`、`get_module_config` / `set_module_config`、`activate_character` / `deactivate_character`、`list_plugins_in_system`、`reload_plugin`、`reload_plugin_environment`、`chat_with_character`。
- 它能做的止于**业务**：没有截图、没有点击、读不到 DOM。看界面效果仍然只能靠 §9.2 的 CDP，两者配合用：MCP 改数据，CDP 看渲染。
- 连接前核对目标实例的 MCP 开关和实际端口。用 `Get-NetTCPConnection -LocalPort 18765 -State Listen` 的 `OwningProcess` 对照进程路径，示例端口按实际配置替换。刚启动时限时轮询，连不上时排查目标实例配置和日志，不要改连其他会话的实例。

### 9.4 静态资源放哪

- 随插件打包的运行资源统一放在插件的 `Resources/` 下，例如启动脚本、桥接 JAR 和安装说明。打包后检查实际 ZIP 是否包含这些文件。
- 插件通过构造函数注入 `PluginSystem`，用 `pluginSystem.PluginContext.GetPluginDirectoryPath(pluginId)` 获取实际安装目录，再拼接 `Resources` 和文件名。

- 宿主自身的浏览器脚本放在 `Alife.Client\wwwroot`（`alife-theme.css` / `alife-theme.js` / `alife-chat.js`）。`alife-theme.js` 由宿主 `index.html` 直接引用，`alife-chat.js` 由使用它的组件通过 `import` 加载，不要给 `index.html` 增加聊天脚本引用。这类脚本只放跨插件通用能力，不得加入某个插件或某个按钮的专属逻辑；插件专属脚本必须放在插件自己的 `Resources` 下。
- 能用 Razor 事件（如 `@onclick` / `@onpointerdown`）完成的行为，不要改用 JS 绑定；只有 Razor 确实无法提供的浏览器能力才写 JS，并放在所属插件中。
- **不要给 `Alife.Application` 加 `wwwroot`**：把它改成 Razor SDK 之后，凡是引用它的 `Microsoft.NET.Sdk.Razor` 插件工程都会在 `DiscoverPrecompressedAssets` 上抛「An item with the same key has already been added」，构建直接失败（同一份资源被聚合了两遍，清 obj、关压缩都躲不开）。

### 9.5 前端主题

- 颜色只有 `alife-theme.css` 里的 `--alife-*` 令牌一个来源，宿主与插件界面都只写令牌；出现 `#1890ff`、`rgba(0,0,0,.45)` 这类字面色，黑夜模式就必然有一块不跟随（SVG `stroke`、图表系列色、终端 ANSI 色这类运行时不吃 CSS 变量的除外）。
- 明暗切换：`UIThemeSystem` 是唯一状态源（存 `config.json`），`alife-theme.js` 负责换 AntDesign 的整张样式表并把 `data-theme` 打到 `<html>` 上，顺带写 `localStorage` 让首帧不闪。组件里不要再自己判断明暗。
- 宿主给插件的 DOM 契约：`.alife-rail-item`（侧栏入口样式）、`--alife-*`（配色）。契约之外的选择器不要依赖。

### 9.6 必须覆盖的验证路径

- 开关类功能要看“效果”而不是“值”：关掉某个界面后，声明它的宿主页面上那个 tab 必须真的消失，开回来必须真的回来。
- 侧栏按钮（`SideBarItemAttribute`）同样是插件可声明项：关掉后侧栏上那个按钮必须真的消失，卸载插件后必须真的消失，`Closable = false` 的按钮不出现开关。
- 验证插件生命周期时，启动隔离副本后，把探针插件放进副本的 `Sources\Alife.Function`，点「同步环境」检查登记和 `[InitializeOnLoad]`。再点「重载此插件」，应看到成对的 `[UninitializeOnUnload]` → `[InitializeOnLoad]`。移除探针后再同步，应只有 `[UninitializeOnUnload]`。
- 交互类改动（点击、按住、拖拽、输入）必须实际触发一次并观察结果；构建通过只证明编译，不证明事件绑定和界面反馈生效。
- 删除不再有调用方的 JS 入口、导出和事件绑定，避免留下看似可用的死代码。
- 交付前清理本次放入插件扫描目录的临时探针，核对路径及归属，保留用户和其他会话的文件。
