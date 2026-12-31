using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [TestCase("橡树", "ChopTree", "斧头", 300)]
    [TestCase("铁矿脉", "MineOre", "矿镐", 180)]
    public async Task ActivityRecoveryRepositionsAndLoopsWorkWithoutANewCall(string name, string action, string tool, int total)
    {
        (XmlHandlerTable table, _) = await PetActions();
        world.Produce(first.Name, "tool", [], [new(tool, 1)]);
        WorldDrop target = world.Spawn("desktop", new(name, 1), .22, .72);
        await InvokeAction(table, action, target);
        string ticket = Progress(target)!.Ticket;
        await SimulationWorld.Instance.AssistAsync(target, ticket);
        await SimulationWorld.Instance.AssistAsync(target, ticket);
        int elapsed = total * 2 / 5;
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100 - elapsed / 60));
        await RestartFromLiveSnapshot();
        Assert.That(activities.IsActivated(first), Is.False);
        Assert.That(Progress(target), Is.Null);
        Assert.That(world.GetCharacter(first.Name).Activity!.Elapsed, Is.InRange(elapsed, elapsed + 2));
        activities.ActivatingCreated += EnableLoop;
        ChatActivity chat = (await activities.Activate(first))!;
        activities.ActivatingCreated -= EnableLoop;
        PosePet pet = chat.Container.Instances.OfType<PosePet>().Single();
        await WaitFor(() => pet.Calls.Count(key => key == action) >= 2);
        Assert.That(pet.Calls[0], Is.EqualTo("move"));
        Assert.That(Progress(target)!.Ticket, Is.Not.EqualTo(ticket));
        await SimulationWorld.Instance.AssistAsync(Current(target), ticket);
        Assert.That(Progress(target)!.Remaining, Is.InRange(total - elapsed - 5, total - elapsed));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100 - elapsed / 60));
        await SimulationWorld.Instance.AdvanceWorkAsync(Environment.TickCount64 + total * 1000L);
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100 - total / 60));
        Assert.That(world.GetCharacter(first.Name).Activity, Is.Null);
        Assert.That(Progress(target), Is.Null);

        static void EnableLoop(ChatActivity chat) =>
            chat.Container.Instances.OfType<PosePet>().Single().PlayAt = (_, _) => Task.FromResult(true);
    }

    [TestCase("浴缸", "Bathe", 900, 45, "泡澡")]
    [TestCase("洗手池", "Wash", 120, 8, "洗漱")]
    public async Task ActivityRecoverySettlesOfflineWashJustOnce(string name, string action, int seconds, int gain, string label)
    {
        world.ChangeNeeds(first.Name, new(0, 0, -80, 0));
        WorldDrop item = world.Spawn("desktop", new(name, 1), .5, .5);
        await InvokeAction(await ActionTable(), action, item);
        await SimulationWorld.Instance.AssistAsync(item, Progress(item)!.Ticket);
        await RestartFromLiveSnapshot(seconds * 4 / 5);
        Assert.That(activities.IsActivated(first), Is.False);
        Assert.That(world.GetCharacter(first.Name).Needs.Cleanliness, Is.EqualTo(20 + gain));
        Assert.That(world.GetCharacter(first.Name).Activity, Is.Null);
        await RestartFromLiveSnapshot();
        string result = $"离线时{label}已完成。";
        Assert.That(world.GetCharacter(first.Name).ActivityResult, Is.EqualTo(result));
        ChatActivity chat = (await activities.Activate(first))!;
        Assert.That(world.GetCharacter(first.Name).ActivityResult, Is.Null);
        Assert.That(await SimulationWorld.Instance.RestoreActivityAsync(chat), Is.Null);
        TestModel model = (TestModel)chat.ChatBot.LanguageModel!;
        model.Reply = "<!---->";
        await chat.ChatBot.ChatAsync("核对离线结果");
        Assert.That(model.LastInput.Split(result), Has.Length.EqualTo(2));
        Assert.That(Progress(item), Is.Null);
        Assert.That(world.GetCharacter(first.Name).Needs.Cleanliness, Is.EqualTo(20 + gain));
    }

    [Test]
    public async Task ActivityRecoveryKeepsSleepingWhenActivationRestoresFullEnergy()
    {
        ChatActivity chat = (await activities.Activate(first))!;
        SimulationWorld simulation = SimulationWorld.Instance;
        Assert.That(await simulation.RestoreActivityAsync(chat), Is.Null);
        world.ChangeNeeds(first.Name, new(0, 0, 0, -4));
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .25, .75);
        world.SaveActivity(first.Name, new(bed, 0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 900));
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, message) => notices.Add(message);
        Assert.That(await simulation.RestoreActivityAsync(chat), Does.Contain("已恢复"));
        Assert.That(await simulation.RestoreActivityAsync(chat), Is.Null);
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100));
        Assert.That(world.GetCharacter(first.Name).ActivityResult, Is.Null);
        Assert.That(simulation.RestAt(bed)!.Actor, Is.EqualTo(first.Name));
        Assert.That(notices, Is.Empty);
    }

    [Test]
    public async Task ActivityRecoveryKeepsThreeDaysOfSleepInChronologicalOrder()
    {
        long start = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 3 * 86400 - 300;
        world.AdvanceNeeds(first.Name, start, null);
        world.AdvanceNeeds(first.Name, start, new());
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .25, .75);
        world.SaveActivity(first.Name, new(bed, 0, start));
        await RestartFromLiveSnapshot();
        WorldCharacter rested = world.GetCharacter(first.Name);
        // 后期每小时先扣 4，整点只回 1，后面三刻钟才会再次回满。
        Assert.That(rested.Needs, Is.EqualTo(new WorldNeeds(0, 0, 0, 97)));
        Assert.That(rested.NeedsCheckedAt, Is.EqualTo(start + 3 * 86400));
        Assert.That(rested.Activity!.Elapsed, Is.InRange(300, 310));
        await activities.Activate(first);
        Assert.That(world.GetCharacter(first.Name).Needs, Is.EqualTo(rested.Needs));
        Assert.That(SimulationWorld.Instance.RestAt(bed)!.Actor, Is.EqualTo(first.Name));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task BathRestoresOnlyAtCompletionBeforeLaterNeedsLosses(bool offline)
    {
        SurvivalPressureConfig config = new() {
            IntervalSeconds = 600, SatietyLoss = 0, HydrationLoss = 0, CleanlinessLoss = 10, EnergyLoss = 5
        };
        new ConfigurationSystem(storage).SetConfiguration(typeof(LifeSimulationService), config, first.StorageKey);
        WorldDrop tub = world.Spawn("desktop", new("浴缸", 1), .25, .75);
        long start;
        if (offline)
        {
            start = world.GetCharacter(first.Name).NeedsCheckedAt!.Value;
            world.SaveActivity(first.Name, new(tub, 0, start));
            SimulationWorld.Instance.AdvanceTo(start + 1900);
        }
        else
        {
            XmlHandlerTable table = await ActionTable();
            start = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1900;
            world.AdvanceNeeds(first.Name, start, null);
            world.AdvanceNeeds(first.Name, start, config);
            await InvokeAction(table, "Bathe", tub);
            await SimulationWorld.Instance.AdvanceRestAsync(1900);
        }
        WorldCharacter person = world.GetCharacter(first.Name);
        Assert.That(person.Needs, Is.EqualTo(new WorldNeeds(100, 100, 80, 87)));
        Assert.That(person.NeedsCheckedAt, Is.EqualTo(start + 1800));
        Assert.That(person.Activity, Is.Null);
        Assert.That(person.ActivityResult, Is.EqualTo(offline ? "离线时泡澡已完成。" : null));
    }

    [Test]
    public async Task ActivityRecoveryDistinguishesTheViewedSceneFromTheActorsWorld()
    {
        (_, PosePet pet) = await PetActions();
        ChatActivity chat = activities.GetChatActivity(first)!;
        SimulationWorld simulation = SimulationWorld.Instance;
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .25, .75);
        world.SwitchScene("management:forest");
        world.SaveActivity(first.Name, new(bed, 30, DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        Assert.That(await simulation.RestoreActivityAsync(chat), Does.Contain("已恢复"));
        Assert.That(world.Scene, Is.EqualTo("management:forest"));
        Assert.That(world.GetCharacter(first.Name).WorldId, Is.EqualTo("desktop"));
        Assert.That(simulation.RestAt(bed)!.Actor, Is.EqualTo(first.Name));
        Assert.That(Progress(bed), Is.Null);
        Assert.That(pet.Visible, Is.False);
        Assert.That(simulation.RestAt(bed)!.Staged, Is.True);
        world.SwitchScene("desktop");
        Assert.That(pet.Visible, Is.True);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", "Sleep" }));
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, text) => notices.Add(text);
        world.SwitchScene("management:forest");
        WorldDrop moved = world.MoveDrop(bed, .45, .5);
        world.SwitchScene("desktop");
        Assert.That(simulation.RestAt(moved)!.Actor, Is.Null);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", "Sleep", "end" }));
        Assert.That(notices.Single(), Does.Contain("床已被移动"));
    }

    [TestCase(true, "所在世界已变化")]
    [TestCase(false, "目标已变化")]
    public async Task ActivityRecoveryReportsWhyAnInvalidTaskWasCleared(bool travel, string reason)
    {
        ChatActivity chat = (await activities.Activate(first))!;
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .25, .75);
        world.SaveActivity(first.Name, new(bed, 30, DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        if (travel) await world.NavigateAsync(first.Name, "management:forest", .5, .5);
        else world.MoveDrop(bed, .3, .4);
        SimulationWorld simulation = SimulationWorld.Instance;
        Assert.That(await simulation.RestoreActivityAsync(chat), Is.EqualTo($"睡觉已中断，{reason}。"));
        Assert.That(await simulation.RestoreActivityAsync(chat), Is.Null);
        Assert.That(world.GetCharacter(first.Name).Activity, Is.Null);
        Assert.That(Progress(bed), Is.Null);
    }

    [TestCase("床", "Sleep", 4)]
    [TestCase("沙发", "SitDown", 1)]
    public async Task ActivityRecoveryKeepsRestingAcrossEnergyTicksUntilGetUp(string name, string action, int gain)
    {
        (XmlHandlerTable table, _) = await PetActions();
        world.ChangeNeeds(first.Name, new(0, 0, 0, -3 * gain));
        WorldDrop target = world.Spawn("desktop", new(name, 1), .25, .75);
        await InvokeAction(table, action, target);
        Assert.That(Progress(target), Is.Null);
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, message) => notices.Add(message);
        await RestartFromLiveSnapshot(2 * 900 + 300);
        Assert.That(notices, Is.Empty);
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100 - gain));
        Assert.That(world.GetCharacter(first.Name).Activity!.Elapsed, Is.InRange(300, 310));
        ChatActivity chat = (await activities.Activate(first))!;
        SimulationWorld.ActivityCompleted += (_, message) => notices.Add(message);
        PosePet pet = chat.Container.Instances.OfType<PosePet>().Single();
        SimulationWorld simulation = SimulationWorld.Instance;
        await simulation.AdvanceRestAsync(600);
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100));
        await simulation.AdvanceRestAsync(1800);
        Assert.That(notices, Is.Empty);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", action }));
        Assert.That(simulation.RestAt(target)!.Staged, Is.True);
        Assert.That(world.GetCharacter(first.Name).Activity!.Target, Is.EqualTo(target));
        Assert.That(Progress(target), Is.Null);
        ExpandWithEntities();
        Assert.That(await ReadTasks(), Is.Empty);
        await InvokeAction(chat.Container.Instances.OfType<XmlFunctionCaller>().Single().HandlerTable, "GetUp");
        Assert.That(pet.Calls.Last(), Is.EqualTo("end"));
        Assert.That(simulation.RestAt(target)!.Actor, Is.Null);
        Assert.That(world.GetCharacter(first.Name).Activity, Is.Null);
    }

    [Test]
    public async Task ActivityRecoveryResumesTheCastLineWithoutSpendingAnotherBait()
    {
        (XmlHandlerTable table, _) = await PetActions();
        world.Produce(first.Name, "line", [], [new("鱼竿", 1), new("鱼饵", 1)]);
        WorldDrop pond = world.Spawn("desktop", new("鱼塘", 1), .5, .5);
        await InvokeAction(table, "StartFishing", pond);
        await SimulationWorld.Instance.AssistAsync(Current(pond), Progress(pond)!.Ticket);
        await RestartFromLiveSnapshot();
        Assert.That(Progress(pond), Is.Null);
        ChatActivity chat = (await activities.Activate(first))!;
        Assert.That(chat.Container.Instances.OfType<PosePet>().Single().Calls, Does.Contain("SitDown"));
        Assert.That(Progress(pond)!.Remaining, Is.EqualTo(1440));
        Assert.That(world.GetCharacter(first.Name).StackCount("鱼饵"), Is.Zero);
        await SimulationWorld.Instance.GetUpAsync(first.Name);
        await RestartFromLiveSnapshot();
        await activities.Activate(first);
        Assert.That(Progress(pond), Is.Null);
    }

    [TestCase("tool")]
    [TestCase("move")]
    [TestCase("stop")]
    public async Task ActivityRecoveryDoesNotReviveInvalidOrStoppedWork(string reason)
    {
        world.Produce(first.Name, "tool", [], [new("斧头", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("橡树", 1), .5, .5);
        await InvokeAction(await ActionTable(), "ChopTree", tree);
        if (reason == "tool") world.Give(first.Name, second.Name, new("斧头", 1));
        if (reason == "move") world.MoveDrop(tree, .3, .4);
        if (reason == "stop") SimulationWorld.Instance.StopWork(first.Name);
        await RestartFromLiveSnapshot();
        await activities.Activate(first);
        Assert.That(Progress(tree), Is.Null);
        Assert.That(world.GetCharacter(first.Name).Activity, Is.Null);
    }

    [Test]
    public async Task ActivityRecoveryWaitsForPetCoordinatesAndClearsDisabledRoles()
    {
        (XmlHandlerTable table, _) = await PetActions();
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .2, .3);
        await InvokeAction(table, "Sleep", bed);
        await activities.Deactivate(first);
        activities.ActivatingCreated += Unposition;
        ChatActivity chat = (await activities.Activate(first))!;
        activities.ActivatingCreated -= Unposition;
        PosePet pet = chat.Container.Instances.OfType<PosePet>().Single();
        Assert.That(pet.Calls, Is.Empty);
        Assert.That(world.GetCharacter(first.Name).Activity, Is.Not.Null);
        pet.Position = new(650, 450);
        await WaitFor(() => SimulationWorld.Instance.RestAt(bed)!.Staged);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", "Sleep" }));
        first.Modules.Remove(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        await characters.SaveCharacter(first);
        Assert.That(world.GetCharacter(first.Name).Activity, Is.Null);
        Assert.That(Progress(bed), Is.Null);

        static void Unposition(ChatActivity chat) => chat.Container.Instances.OfType<PosePet>().Single().Position = default;
    }

    [Test]
    public async Task ActivityRecoveryLeavesLegacyPausesForManualResume()
    {
        world.Produce(first.Name, "tool", [], [new("斧头", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("橡树", 1), .5, .5);
        storage.SetObject("LifeSimulation/PausedActivities", new Dictionary<string, object> {
            [first.Name] = new { tree.Id, tree.Name, Elapsed = 90 }
        });
        await RestartFromLiveSnapshot();
        XmlHandlerTable table = await ActionTable();
        Assert.That(Progress(tree), Is.Null);
        await InvokeAction(table, "ChopTree", tree);
        Assert.That(Progress(tree)!.Remaining, Is.InRange(208, 210));
    }

    // 截取插件仍在运行时的原子存档，丢弃其后正常卸载可能补写的进度。
    async Task RestartFromLiveSnapshot(int offline = 0)
    {
        if (offline > 0)
        {
            SavedActivity saved = world.GetCharacter(first.Name).Activity!;
            world.SaveActivity(first.Name, saved with { CheckedAt = saved.CheckedAt - offline });
        }
        string path = storage.GetObjectAbsolutePath("VirtualWorld/World");
        byte[] image = await File.ReadAllBytesAsync(path);
        await activities.Deactivate(first);
        await WorldPlugin.Uninitialize();
        await File.WriteAllBytesAsync(path, image);
        await WorldPlugin.Initialize(storage, characters, activities, app, plugins, new(storage, characters),
            NullLogger<WorldPlatform>.Instance, NullLogger<LifeSimulationWindow>.Instance, new(storage));
        world = WorldPlatform.Current;
    }
}
