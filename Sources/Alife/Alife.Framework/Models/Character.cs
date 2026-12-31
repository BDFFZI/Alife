using System;
using System.Collections.Generic;

namespace Alife.Framework;

/// <summary>
/// 存储角色配置信息，同时可充当角色唯一索引，因为每个角色在整个软件运行周期都会复用同一个Character对象
/// </summary>
public class Character
{
    public required string Name { get; init; }
    public string? Owner { get; set; }
    public DateTime Birthday { get; set; } = DateTime.Now;
    public string Description { get; set; } = "一个有用的桌宠";
    public string Prompt { get; set; } = "一个有用的桌宠";
    public HashSet<string> Modules { get; set; } = new();
    public bool AutoActivate { get; set; }
    public string StorageKey => $"Character/{Name}";
}