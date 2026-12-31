using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    public SurvivalPressureConfig Configuration
    {
        get => configuration;
        set
        {
            value.Validate();
            configuration = value;
            nextCheck = 0;
        }
    }

    SurvivalPressureConfig configuration = new();
    WorldPlatform? platform;
    SimulationWorld? simulation;
    long nextCheck;

    protected override Task OnStart() => OnUpdate();

    protected override Task OnUpdate()
    {
        if (platform != WorldPlatform.Current)
        {
            // 热重载时，已激活角色的模块可以先于插件初始化。
            if (platform != null) platform.NeedsChanged -= OnNeedsChanged;
            platform = WorldPlatform.Current;
            platform.NeedsChanged += OnNeedsChanged;
            nextCheck = 0;
        }
        if (platform == null) return Task.CompletedTask;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (now >= nextCheck)
        {
            platform.AdvanceNeeds(Character.Name, now, configuration);
            nextCheck = now + Math.Min(30, configuration.IntervalSeconds);
        }
        if (SimulationWorld.Instance is { Ready: true } current && simulation != current)
            return AttachActivityAsync(current);
        return Task.CompletedTask;
    }

    protected override Task OnEnd() => DetachAsync();

    Task DetachAsync()
    {
        if (platform != null) platform.NeedsChanged -= OnNeedsChanged;
        platform = null;
        nextCheck = 0;
        SimulationWorld? current = simulation;
        simulation = null;
        return current?.SuspendAsync(Character.Name) ?? Task.CompletedTask;
    }

    void OnNeedsChanged(string name, WorldNeeds before, WorldNeeds after)
    {
        if (name != Character.Name)
            return;

        List<string> changes = [];
        Add("饱食度", before.Satiety, after.Satiety);
        Add("水分", before.Hydration, after.Hydration);
        Add("清洁度", before.Cleanliness, after.Cleanliness);
        Add("精力", before.Energy, after.Energy);
        if (changes.Count > 0)
            interactor.Poke($"你的生活状态发生变化：{string.Join("、", changes)}。请适时照顾自己。");
        return;

        void Add(string label, int previous, int current)
        {
            int stage = Stage(current);
            if (stage <= Stage(previous)) return;
            string description = stage switch { 1 => "开始不足", 2 => "明显偏低", _ => "十分紧急" };
            changes.Add($"{label} {current}/100（{description}）");
        }

        static int Stage(int value) => value <= 10 ? 3 : value <= 30 ? 2 : value <= 60 ? 1 : 0;
    }
}
