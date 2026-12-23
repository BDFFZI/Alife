using System;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;

namespace Alife.Framework;

public sealed class ModuleReloadProgress
{
    /// <summary>进度为 null 表示当前模块初始化结束。返回本次重载触发的 OnAwake 是否全部成功。</summary>
    public static async Task<bool> TrackAsync(Func<Task> reload, Action<Character, string, (string Step, float? Fraction)?> report)
    {
        ModuleReloadProgress scope = new() { report = report };
        Current.Value = scope;
        try
        {
            await reload();
            return scope.allAwakened;
        }
        finally
        {
            // 插件启动的后台任务可能继续持有 ExecutionContext。
            scope.report = null;
        }
    }

    internal static async Task AwakeAsync(ChatBehaviour behaviour, AwakeContext context)
    {
        if (Current.Value is not { report: not null } scope)
        {
            await behaviour.AwakeAsync(context);
            return;
        }

        using ModuleStep step = new(scope, context.Character, TypeUtility.GetReadableName(behaviour.GetType()));
        await behaviour.AwakeAsync(context with { Progress = step });
        if (behaviour.IsAwaked == false)
            scope.allAwakened = false;
    }

    // 多个角色可并行唤醒，进度只发回当前重载调用链的发起方。
    static readonly AsyncLocal<ModuleReloadProgress?> Current = new();
    Action<Character, string, (string Step, float? Fraction)?>? report;
    bool allAwakened = true;

    ModuleReloadProgress() { }

    sealed class ModuleStep(ModuleReloadProgress scope, Character character, string name)
        : IProgress<(string Step, float? Fraction)>, IDisposable
    {
        ModuleReloadProgress? owner = scope;

        public void Report((string Step, float? Fraction) value) => owner?.report?.Invoke(character, name, value);

        public void Dispose()
        {
            owner?.report?.Invoke(character, name, null);
            owner = null;
        }
    }
}
