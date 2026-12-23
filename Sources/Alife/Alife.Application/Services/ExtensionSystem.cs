using System.Reflection;
using Alife.Foundation;

namespace Alife.Framework;

/// <summary>同一类扩展中，只有 Id 相同的实现才按 Priority 竞争。省略 Id 时使用实现类型全名。</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public abstract class ExtensionAttribute : Attribute
{
    public string? Id { get; set; }
    public int Priority { get; set; }
    public bool Closable { get; set; } = true;
    public virtual string? Name => null;

    // 同一契约的派生特性（例如不同的消息排版器）共用一组 ID。
    internal Type ExtensionType
    {
        get
        {
            Type type = GetType();
            while (type.BaseType != typeof(ExtensionAttribute))
                type = type.BaseType!;
            return type;
        }
    }
}

public sealed record ExtensionRegistration(
    ExtensionAttribute Attribute,
    Type ImplementationType,
    string? PluginId)
{
    public string Id => Attribute.Id ?? ImplementationType.FullName!;
    public Type ExtensionType => Attribute.ExtensionType;
    public bool IsEnabled { get; internal init; }
    public bool IsActive { get; internal init; }

    // 沿用原开关键。共享同一 Id 的实现各自保存开关。
    internal string SettingKey => $"UIAttribute:{Attribute.GetType().FullName}:{ImplementationType.FullName}";
}

public class ExtensionSystem
{
    public event Action? RegistrationsChanged;

    public ExtensionSystem(PluginSystem pluginSystem)
    {
        this.pluginSystem = pluginSystem;
        pluginSystem.PluginSynced += OnPluginSynced;
        pluginSystem.PluginContext.PluginUnloadedAsync += OnPluginUnloadedAsync;
    }

    /// <summary>包括关闭和被替换的实现，供扩展管理逐项设置。</summary>
    public IReadOnlyList<ExtensionRegistration> GetAllRegistrations()
    {
        lock (sync)
            return registrations ??= Resolve(Scan());
    }

    public IReadOnlyList<ExtensionRegistration> GetEnabledRegistrations<TAttribute>()
        where TAttribute : ExtensionAttribute =>
        GetAllRegistrations().Where(item => item.IsActive && item.Attribute is TAttribute).ToArray();

    public ExtensionRegistration? GetEnabledRegistration<TAttribute>(string id)
        where TAttribute : ExtensionAttribute =>
        GetAllRegistrations().FirstOrDefault(item => item.IsActive && item.Attribute is TAttribute && item.Id == id);

    public void SetEnabled(ExtensionRegistration registration, bool enabled)
    {
        lock (sync)
        {
            AlifeConfig.SetBool(registration.SettingKey, enabled);
            if (registrations != null)
                registrations = Resolve(registrations);
        }
        RegistrationsChanged?.Invoke();
    }

    static IReadOnlyList<ExtensionRegistration> Resolve(IEnumerable<ExtensionRegistration> candidates)
    {
        HashSet<(Type, string)> active = [];
        return candidates.OrderByDescending(item => item.Attribute.Priority)
            .ThenBy(item => item.ImplementationType.FullName, StringComparer.Ordinal)
            .ThenBy(item => item.PluginId, StringComparer.Ordinal)
            .ThenBy(item => item.Attribute.GetType().FullName, StringComparer.Ordinal)
            .Select(item => {
                bool enabled = AlifeConfig.GetBool(item.SettingKey, true);
                return item with { IsEnabled = enabled, IsActive = enabled && active.Add((item.ExtensionType, item.Id)) };
            })
            .ToArray();
    }

    readonly PluginSystem pluginSystem;
    readonly Lock sync = new();
    IReadOnlyList<ExtensionRegistration>? registrations;

    // 重载编译失败时不会触发 PluginSynced，卸载时就要移除旧实现。
    Task OnPluginUnloadedAsync(string pluginId, PluginLoadContext context)
    {
        lock (sync)
        {
            if (registrations == null || registrations.Any(item => item.PluginId == pluginId) == false)
                return Task.CompletedTask;
            registrations = Resolve(registrations.Where(item => item.PluginId != pluginId));
        }
        RegistrationsChanged?.Invoke();
        return Task.CompletedTask;
    }

    void OnPluginSynced()
    {
        lock (sync)
            registrations = null;
        RegistrationsChanged?.Invoke();
    }

    IEnumerable<ExtensionRegistration> Scan()
    {
        foreach (Type type in TypeUtility.GetAttributeCandidateTypes(typeof(ExtensionAttribute)))
        {
            ExtensionAttribute[] attributes;
            try
            {
                attributes = type.GetCustomAttributes<ExtensionAttribute>().ToArray();
            }
            catch (Exception e)
            {
                AlifeLog.LogError(new Exception($"读取类型 {type.FullName} 的扩展特性失败，已跳过该类型。", e));
                continue;
            }

            foreach (ExtensionAttribute attribute in attributes)
                yield return new ExtensionRegistration(attribute, type, pluginSystem.PluginContext.GetTypeAttachedPlugin(type));
        }
    }
}