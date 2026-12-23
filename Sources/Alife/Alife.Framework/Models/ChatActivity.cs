using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Microsoft.Extensions.Logging;

namespace Alife.Framework;

public class ChatActivity(
    Character character,
    ConfigurationSystem configurationSystem,
    ModuleSystem moduleSystem,
    CharacterSystem characterSystem,
    object[]? appendServices = null)
{
    public Character Character => character;
    public ChatBot ChatBot { get; private set; } = null!;

    /// <summary>
    /// 为了支持插件热重载，请不要缓存其中的对象类型，因为重载后便会失效
    /// </summary>
    public ConstructContainer Container => container;
    public SemaphoreSlim ContainerLock => containerLock;

    public async Task Awake(IProgress<(string, float)>? progress = null,
        IProgress<(string Step, float? Fraction)>? moduleProgress = null)
    {
        //创建服务容器
        container = new();

        //添加现有系统
        if (appendServices != null)
        {
            foreach (var appendService in appendServices)
                await container.AddInstance(appendService);
        }

        //添加模块构建器
        ResetModuleBuilder(out Type[] enabledModuleTypes);

        //创建基础环境
        {
            //创建chatbot
            // 准备、初始化、启动各占一段，下载百分比只描述当前模块内的任务。
            progress?.Report(($"正在准备{TypeUtility.GetReadableName(typeof(ChatBot))}", 0));
            container.RegisterBuilder(typeof(ChatBot));
            ChatBot = (ChatBot)await container.RequireInstance(typeof(ChatBot));
            await ResetLanguageModel();

            //填充人设
            ResetCharacterPrompt();

            //创建用户显式启用的模块
            for (int index = 0; index < enabledModuleTypes.Length; index++)
            {
                Type moduleType = enabledModuleTypes[index];
                progress?.Report(($"正在准备 · {TypeUtility.GetReadableName(moduleType)}", (index + 1f) / (enabledModuleTypes.Length + 1) / 3));
                await container.RequireInstance(moduleType);
            }
        }

        //激活模块
        {
            AwakeContext awakeContext = new() {
                Character = character,
                ChatBot = ChatBot,
                ChatActivity = this
            };
            AwakeContext activationContext = awakeContext with { Progress = moduleProgress };

            int count = container.Instances.Count(instance => instance is ChatBehaviour);
            int current = 0;
            for (int index = 0; index < container.Instances.Count; index++)
            {
                object instance = container.Instances[index];
                ConfigureInstance(instance);
                if (instance is not ChatBehaviour behaviour) continue;

                progress?.Report(($"正在初始化 · {TypeUtility.GetReadableName(behaviour.GetType())}", (1f + (float)current / count) / 3));
                current++;
                await behaviour.AwakeAsync(activationContext);
            }

            container.InstanceCreated += instance => {
                ConfigureInstance(instance);
                return instance is ChatBehaviour behaviour
                    ? ModuleReloadProgress.AwakeAsync(behaviour, awakeContext)
                    : Task.CompletedTask;
            };

            void ConfigureInstance(object instance)
            {
                if (instance is IConfigurable configurable)
                {
                    object configData = configurationSystem.GetConfiguration(instance.GetType(), character.StorageKey);
                    configurable.Configuration = configData;
                }
            }
        }

        moduleSystem.ModulesLoadedAsync += OnModulesLoadedAsync;
        moduleSystem.ModulesUnloadedAsync += OnModulesUnloadedAsync;
        characterSystem.CharacterChangedAsync += OnCharacterChangedAsync;
    }
    public async Task Start(IProgress<(string, float)>? progress = null)
    {
        //启动模块
        {
            ChatBehaviour[] behaviours = container.Instances.OfType<ChatBehaviour>().ToArray();
            for (int index = 0; index < behaviours.Length; index++)
            {
                ChatBehaviour chatBehaviour = behaviours[index];
                progress?.Report(($"正在启动 · {TypeUtility.GetReadableName(chatBehaviour.GetType())}", (2f + (float)index / behaviours.Length) / 3));
                await chatBehaviour.StartOrUpdateAsync(new UpdateContext());
            }
        }
        //开始update
        cancelTimerSource = new CancellationTokenSource();
        StartTimer(0.3f, cancelTimerSource.Token);
        progress?.Report(("准备就绪", 1));
    }
    public async Task Destroy(IProgress<(string, float)>? progress = null)
    {
        //结束update
        if (cancelTimerSource != null)
            await cancelTimerSource.CancelAsync();

        //关闭模块
        {
            ChatBehaviour[] behaviours = container.Instances.OfType<ChatBehaviour>().ToArray();
            for (int index = behaviours.Length - 1; index >= 0; index--)
            {
                ChatBehaviour chatBehaviour = behaviours[index];
                progress?.Report(($"关闭 {TypeUtility.GetReadableName(chatBehaviour.GetType())} 模块", 1 - (float)index / behaviours.Length));
                await chatBehaviour.EndAsync();
            }
        }

        //销毁模块
        moduleSystem.ModulesLoadedAsync -= OnModulesLoadedAsync;
        moduleSystem.ModulesUnloadedAsync -= OnModulesUnloadedAsync;
        characterSystem.CharacterChangedAsync -= OnCharacterChangedAsync;
        await container.DisposeAsync(progress);
    }

    ConstructContainer container = null!;
    CancellationTokenSource? cancelTimerSource;
    readonly SemaphoreSlim containerLock = new(1, 1);

    async void StartTimer(float expectedDeltaTime, CancellationToken cancellationToken = default)
    {
        try
        {
            DateTime startTime = DateTime.Now;
            DateTime lastTime = DateTime.Now;
            int frameIndex = 0;
            float time = 0;

            while (cancellationToken.IsCancellationRequested == false)
            {
                //避免真的每帧更新
                await Task.Delay(TimeSpan.FromSeconds(expectedDeltaTime), cancellationToken);

                DateTime currentTime = DateTime.Now;
                float deltaTime = (float)(currentTime - lastTime).TotalSeconds;
                lastTime = currentTime;
                UpdateContext context = new() {
                    FrameCount = ++frameIndex,
                    RealTime = (float)(startTime - currentTime).TotalSeconds,
                    ExpectedDeltaTime = expectedDeltaTime,
                    DeltaTime = deltaTime,
                    Time = time += deltaTime,
                };

                await containerLock.WaitAsync(cancellationToken);
                try
                {
                    foreach (ChatBehaviour behaviour in container.Instances.OfType<ChatBehaviour>().ToArray())
                        await behaviour.StartOrUpdateAsync(context);
                }
                finally
                {
                    containerLock.Release();
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            AlifeLog.LogError(e);
        }
    }

    async Task OnModulesLoadedAsync(List<Type> moduleTypes)
    {
        await containerLock.WaitAsync();
        try
        {
            ResetModuleBuilder(out Type[] enabledModuleTypes);

            foreach (Type moduleType in enabledModuleTypes)
                await container.RequireInstance(moduleType);
            await ResetLanguageModel();
        }
        catch (Exception e)
        {
            AlifeLog.LogWarning(e);
        }
        finally
        {
            containerLock.Release();
        }
    }
    async Task OnModulesUnloadedAsync(List<Type> moduleTypes)
    {
        await containerLock.WaitAsync();
        try
        {
            foreach (Type moduleType in moduleTypes)
                container.UnRegisterBuilder(moduleType);
            object[] invalidModules = container.Instances
                .Where(o => moduleTypes.Contains(o.GetType()))
                .Reverse()
                .ToArray();

            foreach (object instance in invalidModules)
                await container.RemoveInstance(instance);
            await ResetLanguageModel();
        }
        catch (Exception e)
        {
            AlifeLog.LogWarning(e);
        }
        finally
        {
            containerLock.Release();
        }
    }
    async Task OnCharacterChangedAsync(Character reloadedCharacter)
    {
        await containerLock.WaitAsync();
        try
        {
            if (reloadedCharacter != character)
                return;

            ResetModuleBuilder(out Type[] enabledModuleTypes);
            ResetCharacterPrompt();

            foreach (Type moduleType in enabledModuleTypes)
                await container.RequireInstance(moduleType);

            //统计保留实例：启用模块实例 + ChatBot，以及它们（递归）依赖的所有实例
            object[] enabledInstances = enabledModuleTypes
                .Select(type => container.Instances.FirstOrDefault(type.IsInstanceOfType))
                .Where(instance => instance != null)
                .Cast<object>()
                .ToArray();
            List<object> kept = container.CollectDependents([.. enabledInstances, ChatBot]);

            //卸载冗余模块：非启用、且不在任何启用模块依赖链中的 ChatBehaviour
            List<object> redundantModules = container.Instances
                .Where(instance => instance is ChatBehaviour && kept.Contains(instance) == false)
                .ToList();

            foreach (object redundantModule in redundantModules)
                await container.RemoveInstance(redundantModule);
        }
        catch (Exception e)
        {
            AlifeLog.LogWarning(e);
        }
        finally
        {
            containerLock.Release();
        }
    }

    void ResetModuleBuilder(out Type[] enabledModuleTypes)
    {
        container.ClearBuilders();

        //添加可选工具
        {
            //logger功能
            container.RegisterBuilder(typeof(LoggerFactory), _ =>
                Task.FromResult<object>(LoggerFactory.Create(builder => {
                    builder.SetMinimumLevel(LogLevel.Information);
                    builder.AddProvider(new AlifeLogProvider());
                }))
            );
            container.RegisterBuilder(typeof(Logger<>));
            //interactor功能
            container.RegisterBuilder(typeof(Interactor<>));
        }

        //解析用户启用的模块
        enabledModuleTypes = character.Modules
            .Select(moduleSystem.GetModule)
            .Where(t => t != null).Cast<Type>()
            .OrderBy(t => ModuleSystem.GetModuleAttribute(t)!.LaunchOrder)
            .ToArray();

        //添加用户模块（先插入优先级高）
        foreach (Type moduleType in enabledModuleTypes)
            container.RegisterBuilder(moduleType);

        //添加全部模块（后备模块）
        foreach (Type moduleType in moduleSystem.GetAllModules())
        {
            if (enabledModuleTypes.Contains(moduleType) == false)
                container.RegisterBuilder(moduleType, spare: true);
        }
    }
    void ResetCharacterPrompt()
    {
        string prompt = $"""
                         这是你的人物信息：
                         - 名称：{character.Name}
                         - 生日：{character.Birthday}
                         - 简介：{character.Description}
                         - 设定：
                         {character.Prompt}

                         这是你的私人文件夹：
                         {Path.Combine(AlifePath.StorageFolderPath, Character.StorageKey, "Storage")}
                         """;

        ChatBot.EditChatHistory(thread => {
            if (thread.ChatHistory.Count == 0)
                thread.ChatHistory.AddSystemMessage(prompt);
            else
                thread.ChatHistory[0].Content = prompt;
        }, "注入初始人设");
    }
    async Task ResetLanguageModel()
    {
        try
        {
            ChatBot.LanguageModel = (ILanguageModel)await container.RequireInstance(typeof(ILanguageModel));
        }
        catch
        {
            ChatBot.LanguageModel = null;
        }
    }
}
