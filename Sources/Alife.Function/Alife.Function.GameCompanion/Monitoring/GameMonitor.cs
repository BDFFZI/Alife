using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Alife.Function.Vision;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace Alife.Function.GameCompanion;

/// <summary>陪玩监控状态。</summary>
public enum MonitorState
{
    /// <summary>未在监控。</summary>
    Stopped = 0,

    /// <summary>监控运行中。</summary>
    Running = 1
}

/// <summary>
/// 游戏陪玩监控器：由框架（ChatBehaviour.Update 循环）逐帧调用 <see cref="StepAsync"/> 驱动。
/// 每步：刷新采样器 → 并行 Update → 全部「验证采样器」(IsValidator) 有效才进入上报。
/// 防抖以采样器为单位（各采样器配置 DebounceSeconds）：采样器产出新值后，距其更新时间满足防抖
/// 且值与上次推送不同（非 null）才推送；推送成功后调用采样器 <see cref="CollectorBase.Use"/> 消费触发值。
/// 若 AI 正在对话（report 返回 false），则保留本次待推状态，等 AI 空闲后重试。
/// 框架完全不感知采样器具体类型：只把它们当作「每周期产出格式化字符串」的单元。
/// </summary>
public sealed class GameMonitor
{
    sealed class CollectorEntry
    {
        public required string Signature;
        public required CollectorState State;
    }

    static readonly TimeSpan SampleTimeout = TimeSpan.FromSeconds(15);
    readonly ILogger logger;
    readonly Func<string, bool> report;
    readonly Func<string, bool> reportForce;
    readonly Action<string> announce;
    readonly Action<MonitorSnapshot>? onData;
    readonly IOcrModel ocrModel;
    readonly Dictionary<string, CollectorEntry> cachedCollectors = new();
    readonly Lock samplingLock = new();
    CancellationTokenSource? activeStep;
    Func<GameConfig?> getGame = () => null;
    List<CollectorState>? currentStates;
    volatile bool paused;

    /// <summary>采样前隐藏遮挡窗口（如覆盖层），返回是否继续；采样后恢复。由模块注入。</summary>
    public Func<Task<bool>>? BeforeSample;
    public Func<Task>? AfterSample;

    /// <summary>当前监控状态。</summary>
    public MonitorState State { get; private set; } = MonitorState.Stopped;

    /// <summary>是否已暂停监控。</summary>
    public bool IsPaused => paused;

    /// <summary>暂停或继续监控（恢复后沿用已采集值）。</summary>
    public void SetPaused(bool value)
    {
        paused = value;
        PushData();
    }

    /// <summary>正在监控的游戏名。</summary>
    public string GameName { get; private set; } = "";

    public GameMonitor(
        ILogger logger,
        IOcrModel ocrModel,
        Func<string, bool> report,
        Action<string> announce,
        Action<MonitorSnapshot>? onData = null,
        Func<string, bool>? reportForce = null)
    {
        this.logger = logger;
        this.ocrModel = ocrModel;
        this.report = report;
        this.announce = announce;
        this.onData = onData;
        this.reportForce = reportForce ?? report;
    }

    /// <summary>开始监控一个游戏（由模块 StartCompanion 调用）。</summary>
    public void Start(Func<GameConfig?> getGame)
    {
        GameConfig? game = getGame();
        if (game == null)
            return;
        this.getGame = getGame;
        GameName = game.GameName;
        State = MonitorState.Running;
        currentStates = null;
        PushData();
    }

    /// <summary>停止监控并释放采样器（由模块 StopCompanion/OnDestroy 调用）。</summary>
    public void Stop()
    {
        lock (samplingLock)
        {
            State = MonitorState.Stopped;
            if (activeStep == null)
                ReleaseCollectors();
            else
                activeStep.Cancel();
            GameName = "";
            currentStates = null;
            PushData();
        }
    }

    /// <summary>
    /// 单步采样（由 ChatBehaviour.OnUpdate 循环驱动）：
    /// 采样 → 验证门 → 逐采样器防抖到期推送。
    /// </summary>
    public async Task StepAsync(CancellationToken ct)
    {
        using CancellationTokenSource step = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (samplingLock)
        {
            if (State == MonitorState.Stopped)
                return;
            activeStep = step;
        }
        try
        {
            await StepCoreAsync(step);
        }
        catch (OperationCanceledException) when (step.IsCancellationRequested)
        {
            if (State == MonitorState.Running && ct.IsCancellationRequested == false)
                logger.LogWarning("陪玩采样连续 {Timeout} 秒未完成单项，已取消本轮", SampleTimeout.TotalSeconds);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "陪玩采样单步异常");
        }
        finally
        {
            lock (samplingLock)
            {
                activeStep = null;
                if (State == MonitorState.Stopped)
                    ReleaseCollectors();
                else if (step.IsCancellationRequested == false)
                    PushData();
            }
        }
    }

    void ReleaseCollectors()
    {
        foreach (CollectorEntry entry in cachedCollectors.Values)
            DisposeSafe(entry.State.Collector);
        cachedCollectors.Clear();
    }

    async Task StepCoreAsync(CancellationTokenSource step)
    {
        CancellationToken ct = step.Token;
        ct.ThrowIfCancellationRequested();
        if (paused)
            return;

        step.CancelAfter(SampleTimeout);
        GameConfig? game = getGame();
        ct.ThrowIfCancellationRequested();
        if (game == null || !string.Equals(game.GameName, GameName, StringComparison.OrdinalIgnoreCase))
        {
            // 配置被删除或游戏被改名：终止本监控
            announce?.Invoke($"「{GameName}」的陪玩配置已变更，停止监测");
            Stop();
            return;
        }

        // 从最新配置刷新采样器（配置未变则复用，共享服务保持存活）
        var states = RebuildCollectors(game);
        currentStates = states;

        try
        {
            // 采样前隐藏遮挡窗口（覆盖层），避免其混入捕获画面影响取色
            if (BeforeSample != null && !await BeforeSample())
                return;
            ct.ThrowIfCancellationRequested();
            using ScreenFrame? frame = await ScreenFrame.CaptureFullscreenAsync(game.BaseScreenSize, ct);
            ct.ThrowIfCancellationRequested();
            if (frame == null)
            {
                logger.LogWarning("陪玩监控: 屏幕捕获失败");
                return;
            }
            var ctx = new GameContext { Frame = frame, Ocr = ocrModel };

            // 构建名称→状态查找表（供前置采样器判断）
            var stateByName = new Dictionary<string, CollectorState>(StringComparer.Ordinal);
            foreach (CollectorState state in states)
                stateByName[state.Collector.Config.Name] = state;

            // 按配置查找表（供前置采样器判断）
            var configByName = new Dictionary<string, CollectConfigBase>(StringComparer.Ordinal);
            foreach (CollectConfigBase c in game.Collectors)
                configByName[c.Name] = c;

            // 更新采样器：按前置依赖深度分层执行，每层"Update → Track"完成后才进入下一层，
            // 保证第 N 层看到的第 N-1 层值是本帧新产出（多级前置链同帧传导）
            {
                // 计算依赖深度：无前置=0；有前置=深度(前置)+1；前置未知按0处理
                var depth = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (CollectorState state in states)
                {
                    string name = state.Collector.Config.Name;
                    CollectConfigBase? cfg = configByName.TryGetValue(name, out CollectConfigBase? c) ? c : null;
                    if (cfg == null || string.IsNullOrEmpty(cfg.Prerequisite)
                        || !stateByName.ContainsKey(cfg.Prerequisite))
                    {
                        depth[name] = 0;
                    }
                }
                bool changed = true;
                while (changed)
                {
                    changed = false;
                    foreach (CollectorState state in states)
                    {
                        string name = state.Collector.Config.Name;
                        if (depth.ContainsKey(name))
                            continue;
                        CollectConfigBase? cfg = configByName.TryGetValue(name, out CollectConfigBase? c) ? c : null;
                        if (cfg != null && !string.IsNullOrEmpty(cfg.Prerequisite)
                            && depth.TryGetValue(cfg.Prerequisite, out int pd))
                        {
                            depth[name] = pd + 1;
                            changed = true;
                        }
                    }
                }

                // 按深度逐层：先 Update 本层，再统一 Track 本层
                int maxDepth = 0;
                foreach (int dv in depth.Values)
                {
                    if (dv > maxDepth)
                        maxDepth = dv;
                }
                for (int d = 0; d <= maxDepth; d++)
                {
                    foreach (CollectorState state in states)
                    {
                        if (depth.TryGetValue(state.Collector.Config.Name, out int dd) == false || dd != d)
                            continue;
                        ct.ThrowIfCancellationRequested();
                        // 逐项计时，避免在慢设备上把仍在推进的整轮识别判为超时。
                        step.CancelAfter(SampleTimeout);
                        await state.Collector.Update(ctx, ct);
                    }
                    foreach (CollectorState state in states)
                    {
                        if (depth.TryGetValue(state.Collector.Config.Name, out int dd) && dd == d)
                            state.TrackCurrentValue();
                    }
                }
                // 兜底：不在 depth 中的（异常配置）统一 Track，避免漏记
                foreach (CollectorState state in states)
                {
                    if (!depth.ContainsKey(state.Collector.Config.Name))
                        state.TrackCurrentValue();
                }
            }

            ct.ThrowIfCancellationRequested();
            DateTime now = DateTime.UtcNow;

            // 统一兜底追踪（正常已被分层 Track 覆盖，此处为空操作）
            foreach (CollectorState state in states)
                state.TrackCurrentValue();

        // 仅当全部「验证采样器」(IsValidator) 有效才进入上报流程
        var due = new List<CollectorState>();
        if (AllValidatorsValid(states, game))
        {
            foreach (CollectorState state in states)
            {
                if (state.CurrentValue is null)
                    continue;
                // 前置采样器无效时，不推送
                if (configByName.TryGetValue(state.Collector.Config.Name, out CollectConfigBase? pcfg)
                    && !string.IsNullOrEmpty(pcfg.Prerequisite)
                    && stateByName.TryGetValue(pcfg.Prerequisite, out CollectorState? prereqState)
                    && prereqState.CurrentValue is null)
                {
                    continue;
                }
                if (state.IsDue(now))
                    due.Add(state);
            }
        }

        var dropExpired = new List<CollectorState>();   // 过期且非强制 → 静默更新 PushedValue，不推送
        var forceNow = new List<CollectorState>();      // 过期且强制 → 过期时才 Chat 打断推送
        var normalNow = new List<CollectorState>();     // 未过期（防抖已过）→ 普通 Poke 推送，过期时间内等待
        foreach (CollectorState state in due)
        {
            string? cur = state.CurrentValue;
            if (cur is null || cur == state.PushedValue)
                continue;
            bool force = configByName.TryGetValue(state.Collector.Config.Name, out CollectConfigBase? cc) && cc.ForcePush;
            double expire = configByName.TryGetValue(state.Collector.Config.Name, out cc) ? cc.ExpireSeconds : 0;
            double elapsed = (now - new DateTime(state.LastUpdateTimeTicks)).TotalSeconds;
            bool expired = elapsed >= Math.Max(0, state.Collector.Config.DebounceSeconds) + Math.Max(0, expire);

            // 过期时刻才区分：强制→打断推送；非强制→静默丢弃。过期时间内都走普通等待推送
            if (expired)
            {
                if (force) forceNow.Add(state);
                else dropExpired.Add(state);
            }
            else
            {
                normalNow.Add(state);
            }
        }

        // 1) 过期且非强制：静默更新 PushedValue，不打扰 AI
        foreach (CollectorState state in dropExpired)
            state.OnPushed(state.CurrentValue, now);

        // 2) 有强制推送项：连同普通项一起用 Chat 打断推送
        if (forceNow.Count > 0 || normalNow.Count > 0)
        {
            var all = new List<CollectorState>(forceNow);
            all.AddRange(normalNow);
            var pushedNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (CollectorState state in all)
                pushedNames.Add(state.Collector.Config.Name);

            // 通用打包：只收触发项的直接前置（一层），用其当前值，不递归多级
            var seedNames = new HashSet<string>(pushedNames);
            foreach (CollectorState state in states)
            {
                if (all.Contains(state) || state.CurrentValue is null)
                    continue;
                CollectConfigBase? cfg = configByName.TryGetValue(state.Collector.Config.Name, out CollectConfigBase? c) ? c : null;
                if (cfg == null || string.IsNullOrEmpty(cfg.Prerequisite) || !seedNames.Contains(cfg.Prerequisite))
                    continue;
                all.Add(state);
                pushedNames.Add(state.Collector.Config.Name);
            }
            var parts = new List<string>(all.Count);
            foreach (CollectorState state in all)
                parts.Add(FormatForPush(state));
            string message = string.Join("；", parts);
            ct.ThrowIfCancellationRequested();
            bool sent = forceNow.Count > 0 ? reportForce(message) : report(message);
            if (sent)
            {
                foreach (CollectorState state in all)
                    state.OnPushed(state.CurrentValue, now);
            }
        }

        }
        finally
        {
            if (AfterSample != null)
                await AfterSample();
        }
    }

    /// <summary>推送消息片段：{Name}: {CurrentValue}。</summary>
    static string FormatForPush(CollectorState state)
    {
        string? cur = state.CurrentValue;
        return cur is null ? "" : $"{state.Collector.Config.Name}: {cur}";
    }

    /// <summary>验证门：作为「数据验证器」的采样器全部有当前值（CurrentValue != null）才允许上报。</summary>
    static bool AllValidatorsValid(List<CollectorState> states, GameConfig game)
    {
        // 名字 → 是否数据验证器
        var validatorNames = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (CollectConfigBase config in game.Collectors)
            validatorNames[config.Name] = config.IsValidator;

        foreach (CollectorState state in states)
        {
            if (validatorNames.TryGetValue(state.Collector.Config.Name, out bool isValidator) && isValidator && state.CurrentValue is null)
                return false;
        }
        return true;
    }

    /// <summary>
    /// 根据最新配置刷新采样器：配置签名未变则复用旧实例，否则释放重建；
    /// 移除的配置一并释放（采样器内部共享服务随之回收）。
    /// </summary>
    List<CollectorState> RebuildCollectors(GameConfig game)
    {
        var builders = new List<CollectorState>();
        var next = new Dictionary<string, CollectorEntry>(StringComparer.Ordinal);

        foreach (CollectConfigBase config in game.Collectors)
        {
            string signature = SignatureOf(config);
            if (cachedCollectors.TryGetValue(config.Name, out CollectorEntry? old) && old.Signature == signature)
            {
                // 配置未变：复用旧实例（含其状态）
                next[config.Name] = old;
                builders.Add(old.State);
                continue;
            }

            CollectorBase? collector = CollectorRegistry.Create(config);
            if (collector == null)
                continue;

            if (old != null)
                DisposeSafe(old.State.Collector);
            var state = new CollectorState { Collector = collector };
            next[config.Name] = new CollectorEntry { Signature = signature, State = state };
            builders.Add(state);
        }

        // 释放已移除配置对应实例
        foreach (CollectorEntry entry in cachedCollectors.Values)
        {
            if (!next.ContainsKey(entry.State.Collector.Config.Name))
                DisposeSafe(entry.State.Collector);
        }

        cachedCollectors.Clear();
        foreach (KeyValuePair<string, CollectorEntry> pair in next)
            cachedCollectors[pair.Key] = pair.Value;

        return builders;
    }

    static string SignatureOf(CollectConfigBase config)
    {
        string sampler = CollectorRegistry.TypeName(config);
        string data = JsonConvert.SerializeObject(config, Formatting.None);
        return $"{sampler}|{data}";
    }

    static void DisposeSafe(CollectorBase collector)
    {
        try { if (collector is IDisposable d) d.Dispose(); } catch (Exception ex) { _ = ex; }
    }

    void PushData()
    {
        if (onData == null)
            return;
        try
        {
            var values = new Dictionary<string, string?>();
            var raws = new Dictionary<string, string?>();
            var currents = new Dictionary<string, string?>();
            var pusheds = new Dictionary<string, string?>();
            var progress = new Dictionary<string, double>();
            var debounceSecs = new Dictionary<string, double>();
            var updateTicks = new Dictionary<string, long>();
            var expireSecs = new Dictionary<string, double>();
            var enabled = new Dictionary<string, bool>();

            // 列出配置中全部采样项（含禁用项，供浮窗开关）；值仅取当前运行中的有效采样器
            GameConfig? game = getGame();
            var cfgByName = new Dictionary<string, CollectConfigBase>(StringComparer.Ordinal);
            if (game != null)
            {
                foreach (CollectConfigBase config in game.Collectors)
                {
                    enabled[config.Name] = config.IsEnable;
                    cfgByName[config.Name] = config;
                }
            }
            if (currentStates != null)
            {
                DateTime now = DateTime.UtcNow;
                foreach (CollectorState state in currentStates)
                {
                    values[state.Collector.Config.Name] = state.Collector.Value;
                    raws[state.Collector.Config.Name] = state.Collector.DebugValue;
                    currents[state.Collector.Config.Name] = state.CurrentValue;
                    pusheds[state.Collector.Config.Name] = state.PushedValue;
                    // 仅当有待推内容（CurrentValue 与已推送不同）才显示进度；推后归零消失
                    bool pending = state.CurrentValue is not null && state.CurrentValue != state.PushedValue;
                    progress[state.Collector.Config.Name] = pending ? state.DebounceProgress(now) : 0;
                    debounceSecs[state.Collector.Config.Name] = state.Collector.Config.DebounceSeconds;
                    updateTicks[state.Collector.Config.Name] = state.LastUpdateTimeTicks;
                    // 过期时长（前端据此做防抖之后的平滑过期动画）
                    double expire = cfgByName.TryGetValue(state.Collector.Config.Name, out CollectConfigBase? cc) ? cc.ExpireSeconds : 0;
                    expireSecs[state.Collector.Config.Name] = Math.Max(0, expire);
                }
            }

            onData(new MonitorSnapshot {
                GameName = GameName,
                State = State,
                Enabled = enabled,
                Values = values,
                DebugValues = raws,
                CurrentValues = currents,
                PushedValues = pusheds,
                DebounceProgress = progress,
                DebounceSeconds = debounceSecs,
                LastUpdateTimeTicks = updateTicks,
                ExpireSeconds = expireSecs,
                IsPaused = paused
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "推送陪玩数据到浮窗失败");
        }
    }
}
