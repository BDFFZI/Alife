using Alife.Foundation;
using Alife.Framework;
using Microsoft.Extensions.DependencyInjection;

namespace Alife.Client;

public static class AlifeClient
{
    public static void AddAlifeClient<TAlifeFoundation, TCSharpCompiler,
        TNuGetEnvironmentInstaller, TPipEnvironmentInstaller,
        TAlifeApplication, TAlifeClient>(
        this IServiceCollection services)
        where TAlifeFoundation : class, IAlifeFoundation
        where TCSharpCompiler : CSharpCompiler
        where TNuGetEnvironmentInstaller : NuGetEnvironmentInstaller
        where TPipEnvironmentInstaller : PipEnvironmentInstaller
        where TAlifeApplication : class, IAlifeApplication
        where TAlifeClient : class, IAlifeClient
    {
        services.AddAlife<TAlifeFoundation, TCSharpCompiler, TNuGetEnvironmentInstaller, TPipEnvironmentInstaller, TAlifeApplication>(headless: false);

        //客户端功能
        services.AddSingletonChain<IAlifeClient, TAlifeClient>();
        services.AddSingleton<ClientInitialization>();
        services.AddSingleton<AlifeClientConfig>();
        services.AddSingleton<ClientDataStore>();
        services.AddSingleton<UIThemeSystem>();
        services.AddSingleton<PluginCommunityService>();
    }
    public static async Task InitAlifeClient(this IServiceProvider provider, IProgress<string>? progress = null)
    {
        //初始化前回调
        {
            IAlifeClientInitialize? initialize = provider.GetService<IAlifeClientInitialize>();
            if (initialize != null) await initialize.OnInitializeAsync(progress);
        }

        AlifeClientConfig config = provider.GetRequiredService<AlifeClientConfig>();
        string lastClientVersion = AlifeConfig.GetString("LastClientVersion");
        await provider.InitAlife(config, progress);

        //客户端版本变化后重新走新手引导
        if (lastClientVersion != AlifeContext.AppVersion)
            AlifeConfig.SetBool("WelcomeCompleted", false);

        if (config.FetchOnlineInfo)
        {
            progress?.Report("正在检测客户端更新...");
            try
            {
                await ClientUpgrade.FetchNewVersion();
            }
            catch (Exception e)
            {
                AlifeLog.LogWarning("客户端更新检测失败：" + e);
            }
        }

        //额外的客户端功能
        {
            progress?.Report("初始化客户端功能...");

            ChatActivitySystem chatActivitySystem = provider.GetRequiredService<ChatActivitySystem>();
            //增加额外的基于客户端的功能
            chatActivitySystem.InjectedObjects.Add(provider.GetRequiredService<IAlifeClient>());
            chatActivitySystem.InjectedObjects.Add(provider.GetRequiredService<ClientDataStore>());
        }

        //初始化后回调
        {
            IAlifeClientInitialized? initialized = provider.GetService<IAlifeClientInitialized>();
            if (initialized != null) await initialized.OnInitializedAsync(progress);
        }
    }
}

sealed class ClientInitialization(IServiceProvider provider) : IProgress<string>
{
    public event Action? ProgressChanged;
    public string? Progress { get; private set; }

    public Task StartAsync()
    {
        lock (gate)
            return initialization ??= Task.Run(() => provider.InitAlifeClient(this));
    }

    void IProgress<string>.Report(string value)
    {
        Progress = value;
        ProgressChanged?.Invoke();
    }

    readonly Lock gate = new();
    Task? initialization;
}
