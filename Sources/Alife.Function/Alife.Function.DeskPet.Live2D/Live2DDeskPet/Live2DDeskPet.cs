using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.Speech;
using Alife.Function.SystemEvent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Alife.Function.DeskPet;

/// <summary>聊天输入上行事件回调（由桌宠实现方注册，转发给 AI）。</summary>
public delegate void InputEventCallback(string text);

/// <summary>交互上行事件回调（由桌宠实现方注册，转发给 AI）。</summary>
public delegate void InteractedEventCallback(string text);

public partial class Live2DDeskPet
{
    public static string ModelRoot { get; } = Path.Combine(AlifePath.StorageFolderPath, "Live2DDeskPet", "Models");
    public static async Task EnsureDefaultModelsAsync()
    {
        if (Directory.Exists(ModelRoot) && Directory.GetDirectories(ModelRoot).Length > 0)
            return;

        const string ModelsZipUrl =
            "https://github.com/BDFFZI/Alife.OfficialPluginStorage/raw/refs/heads/main/Alife.Function.DeskPet/Live2DModel/1.0.0.zip";
        Directory.CreateDirectory(ModelRoot);
        try
        {
            await AlifeUtility.DownloadZipFileAsync(ModelsZipUrl, ModelRoot);
        }
        catch (Exception ex)
        {
            AlifeLog.LogWarning("下载默认 Live2D 桌宠模型失败\n" + ex);
        }
    }
}

/// <summary>
/// Live2D 桌宠显示模块：作为 <see cref="IDeskPet"/> 的一种实现，
/// 自我管理生命周期（在 Electron 进程内创建透明窗口渲染 Live2D 模型）。
/// 模型为其内部数据，通过 <see cref="Live2DDeskPetConfig"/> 配置。
/// </summary>
[Module("Live2D 桌宠",
    """
    提供一个简易 Live2D 桌宠身体（仅支持 Cubism 3 及以上版本）。
    可选模型下载地址：
    https://github.com/imuncle/live2d
    """,
    defaultCategory: "Alife 官方/模型接入/桌宠模型",
    EditorUI = typeof(Live2DDeskPetUI))]
public partial class Live2DDeskPet(
    IAlifeApplication alifeApplication,
    PluginSystem pluginSystem,
    StorageSystem storageSystem,
    ILogger<Live2DDeskPet> logger,
    ISpeechService? speechService = null) :
    ChatBehaviour,
    IConfigurable<Live2DDeskPetConfig>,
    IDeskPet
{
    public Live2DDeskPetConfig Configuration
    {
        get => configuration;
        set
        {
            configuration = value;
            if (window != null)
                ApplyRenderConfig();
        }
    }

    public event Action<string>? OnInput;
    public event Action<string>? OnInteracted;
    public string[] SupportedExpressions => metadata.Expressions.ToArray();
    public string[] SupportedMotions => metadata.Motions.Keys.ToArray();
    public Task SetVisibleAsync(bool visible)
    {
        if (isVisible == visible) return Task.CompletedTask;
        isVisible = visible;
        return visible ? window.Window.ShowAsync() : window.Window.HideAsync();
    }
    public Task ShowUsing(bool isUsing)
    {
        usingModule.Send(isUsing);
        return Task.CompletedTask;
    }
    public Task ShowSubtitle(string? subtitle)
    {
        if (string.IsNullOrEmpty(subtitle)) subtitleModule.Hide();
        else subtitleModule.Show(subtitle);
        return Task.CompletedTask;
    }
    public Task ShowExpression(string? expression)
    {
        expressionModule.PlayExpression(expression);
        return Task.CompletedTask;
    }
    public Task ShowMotion(string? motion)
    {
        if (string.IsNullOrWhiteSpace(motion)) return Task.CompletedTask;
        if (metadata.Motions.TryGetValue(motion, out (string Group, int Index) target) == false) return Task.CompletedTask;
        expressionModule.PlayMotion(target.Group, target.Index);
        return Task.CompletedTask;
    }
    public Task<Vector2> GetPosition()
    {
        float dpi = window.Dpi;
        Rectangle bounds = window.Bounds;
        Vector2 position = new(
            (bounds.X + bounds.Width / 2.0f) * dpi,
            (bounds.Y + bounds.Height / 2.0f) * dpi
        );

        return Task.FromResult(position);
    }
    public async Task Move(Vector2 offset, float seconds)
    {
        float dpi = window.Dpi;
        Rectangle bounds = window.Bounds;

        double startX = bounds.X;
        double startY = bounds.Y;
        double endX = startX + offset.X / dpi;
        double endY = startY + offset.Y / dpi;
        long startTick = Environment.TickCount64;
        int durationMs = (int)(seconds * 1000);
        if (durationMs <= 0)
            durationMs = 1;

        while (true)
        {
            long elapsed = Environment.TickCount64 - startTick;
            double t = Math.Min(1.0, (double)elapsed / durationMs);
            double ease = t * (2 - t);
            bounds.X = (int)Math.Round(startX + (endX - startX) * ease);
            bounds.Y = (int)Math.Round(startY + (endY - startY) * ease);

            await window.SetBoundsAsync(bounds);
            if (t >= 1.0) break;
            await Task.Delay(16);
        }
    }

    /// <summary>将桌宠窗口恢复到默认位置与大小，并重置模型缩放与偏移（用于桌宠意外跑出屏幕后重置）。</summary>
    public async Task ResetWindow()
    {
        await window.ResetBoundsAsync();
        moveScaleModule?.Reset();
    }

    PetModelMetadata metadata = null!;
    Live2DDeskPetConfig configuration = null!;
    ServiceProvider provider = null!;
    PetWindow window = null!;
    bool isVisible = true;
    SubtitleModule subtitleModule = null!;
    ExpressionModule expressionModule = null!;
    UsingModule usingModule = null!;
    MoveScaleModule? moveScaleModule;

    protected override async Task OnAwake()
    {
        // 解析模型元数据（无模型时自动下载默认模型）
        await EnsureDefaultModelsAsync();
        string modelName = Configuration.ModelName;
        if (string.IsNullOrWhiteSpace(modelName))
            modelName = "Mao";
        metadata = PetModelMetadata.Load(Path.Combine(ModelRoot, modelName));

        // 构建依赖注入容器
        provider = BuildProvider(out Type[] moduleTypes);
        try
        {
            //创建窗口
            window = provider.GetRequiredService<PetWindow>();
            string wwwRoot = Path.Combine(pluginSystem.PluginContext.GetPluginDirectoryPath("Alife.Function.DeskPet.Live2D"), "Resources", "Live2DDeskPet");
            await window.CreateAsync(wwwRoot);
            if (Configuration.MuteWhenScreenOff)
            {
                ScreenState.ScreenStateChanged += OnScreenStateChanged;
                OnScreenStateChanged(ScreenState.IsScreenOn);
            }
            ApplyRenderConfig();

            //加载模型
            await LoadModelAsync();

            //加载模块
            await LoadModuleAsync(moduleTypes);

            subtitleModule = provider.GetRequiredService<SubtitleModule>();
            expressionModule = provider.GetRequiredService<ExpressionModule>();
            usingModule = provider.GetRequiredService<UsingModule>();
            moveScaleModule = provider.GetRequiredService<MoveScaleModule>();
        }
        catch
        {
            ScreenState.ScreenStateChanged -= OnScreenStateChanged;
            await provider.DisposeAsync();
            throw;
        }
    }
    protected override async Task OnDestroy()
    {
        ScreenState.ScreenStateChanged -= OnScreenStateChanged;
        await provider.DisposeAsync();
    }

    void OnScreenStateChanged(bool isOn) => window.SendMessage("muteEffects", new { muted = !isOn });

    /// <summary>
    /// 构建桌宠组件依赖注入容器：注册窗口、桥、事件回调与全部 IPetModule。
    /// 模块通过反射从程序集自动发现，新增模块类即自动注册，无需手工维护。
    /// </summary>
    ServiceProvider BuildProvider(out Type[] moduleTypes)
    {
        ServiceCollection services = new();
        services.AddSingleton(logger);
        services.AddSingleton(metadata);
        services.AddSingleton(Configuration);
        services.AddSingleton(storageSystem);
        services.AddSingleton(alifeApplication);
        // 语音模块未启用时由 ConstructContainer 传入 null，MouthModule 回落到字幕噪声口型
        services.AddSingleton<ISpeechService>(_ => speechService!);
        services.AddSingleton(new PetStorageKey(Character.StorageKey));
        services.AddSingleton<PetWindow>();
        services.AddSingleton<InputEventCallback>(text => OnInput?.Invoke(text));
        services.AddSingleton<InteractedEventCallback>(text => OnInteracted?.Invoke(text));

        moduleTypes = typeof(IPetModule).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IPetModule).IsAssignableFrom(type))
            .ToArray();
        foreach (Type moduleType in moduleTypes)
            services.AddSingleton(moduleType);

        return services.BuildServiceProvider();
    }
    async Task LoadModelAsync()
    {
        PetWindow bridge = provider.GetRequiredService<PetWindow>();

        TaskCompletionSource loadedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(string type, JsonElement _)
        {
            if (type == "loaded")
            {
                bridge.OnMessage -= Handler;
                loadedTcs.TrySetResult();
            }
        }
        bridge.OnMessage += Handler;
        bridge.SendMessage("load", new { url = new Uri(metadata.ModelPath).AbsoluteUri });
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(DestroyCancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await loadedTcs.Task.WaitAsync(timeout.Token);
    }
    void ApplyRenderConfig()
    {
        window.SendMessage("render_config", new {
            renderResolution = Configuration.RenderScale,
            maxFrameRate = Configuration.MaxFrameRate,
        });
    }
    async Task LoadModuleAsync(Type[] moduleTypes)
    {
        IPetModule[] modules = moduleTypes.Select(provider.GetRequiredService).Cast<IPetModule>().ToArray();
        PetWindow bridge = provider.GetRequiredService<PetWindow>();

        List<IPetModule> cssModules = modules.Where(m => m.CssCode != null).ToList();
        if (cssModules.Count > 0)
        {
            string css = string.Join("\n", cssModules.Select(m => m.CssCode));
            string script = $"injectCSS({JsonSerializer.Serialize(css)})";
            await bridge.ExecuteJavaScriptAsync(script);
        }
        foreach (IPetModule module in modules.Where(m => m.HtmlCode != null))
        {
            string script = $"injectHTML({JsonSerializer.Serialize(module.HtmlCode)})";
            await bridge.ExecuteJavaScriptAsync(script);
        }
        foreach (IPetModule module in modules.Where(m => m.JsCode != null))
        {
            await bridge.ExecuteJavaScriptAsync(module.JsCode!);
        }

        foreach (IPetModule petModule in modules)
            petModule.OnStart();
    }
}
