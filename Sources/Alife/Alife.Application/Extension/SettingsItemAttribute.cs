namespace Alife.Framework;

/// <summary>在系统配置的常规区显示一个设置组件。组件自行渲染整行并保存偏好。</summary>
[System.ComponentModel.DisplayName("常规设置")]
public sealed class SettingsItemAttribute(string name) : ExtensionAttribute
{
    public override string Name { get; } = name;
    public int Order { get; set; }
}
