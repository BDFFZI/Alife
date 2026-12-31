using System.Collections.Immutable;
using System.Drawing;
using System.Numerics;
using Alife.Framework;
using Alife.Function.DeskPet;
using Alife.Function.FunctionCaller;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Module("家具测试桌宠", "模拟桌宠走位、画面接管和拖走通知。")]
    public sealed class PosePet : AnimationOnly, IDeskPet, IDeskPetBody
    {
        public event Action<string>? OnInput { add { } remove { } }
        public event Action<string>? OnInteracted { add { } remove { } }
        public string[] SupportedExpressions => [];
        public string[] SupportedMotions => ["sleep", "stand"];
        public Vector2 Position { get; set; } = new(600, 400);
        public RectangleF BodyBounds { get; } = new(-52, -120, 120, 320);
        public bool MovementBlocked { get; set; }
        public Task<Vector2> GetPosition() => Task.FromResult(Position);
        public bool Visible { get; private set; } = true;
        public Task SetVisibleAsync(bool visible)
        {
            Visible = visible;
            return Task.CompletedTask;
        }
        public Task ShowUsing(bool isUsing) => Task.CompletedTask;
        public Task ShowSubtitle(string? subtitle) => Task.CompletedTask;
        public Task ShowExpression(string? expression) => Task.CompletedTask;

        public Task Move(Vector2 offset, float seconds)
        {
            if (MovementBlocked == false) Position += offset;
            Calls.Add("move");
            return Task.CompletedTask;
        }

        public Task ShowMotion(string? motion)
        {
            Calls.Add(motion!);
            return Task.CompletedTask;
        }
    }

    [Module("独立动画测试模块", "仅提供定点动作和分层动画。")]
    public class AnimationOnly : ChatBehaviour, IDeskPetAnimation
    {
        public List<string> Calls { get; } = [];
        public Func<PointF, Func<PointF, bool>, Task<bool>> PlayAt { get; set; } = (_, _) => Task.FromResult(false);
        public Task Exit { get; set; } = Task.CompletedTask;
        public bool HasClip { get; set; } = true;
        public Action? Interrupt { get; set; }
        public RectangleF Bounds { get; private set; }
        public string Foreground { get; private set; } = "";

        Task<bool> IDeskPetAnimation.PlayAtAsync(string key, PointF target, Func<PointF, bool>? canStand)
        {
            Calls.Add(key);
            return PlayAt(target, canStand!);
        }

        Task<bool> IDeskPetAnimation.BeginPoseAsync(string pose, RectangleF bounds, string background, string foreground, Action interrupted)
        {
            Assert.That(background, Does.StartWith("data:image/png;base64,"));
            Assert.That(foreground, Does.StartWith("data:image/svg+xml;base64,").Or.StartWith("data:image/png;base64,"));
            Bounds = bounds;
            Foreground = foreground;
            Calls.Add(pose);
            Interrupt = interrupted;
            return Task.FromResult(HasClip);
        }

        Task IDeskPetAnimation.EndPoseAsync()
        {
            Calls.Add("end");
            return Exit;
        }
    }

    [Test]
    public async Task OnlySuccessfulAiActionsNotifyTheVideoFunctionListener()
    {
        string name = first.Name;
        world.Produce(name, "tools", [], [new("水壶", 1), new("小麦种子", 1), new("粪便", 1), new("斧头", 1),
            new("苹果", 1), new("牛奶", 1), new("肥皂", 1), new("矿镐", 1), new("饲料", 1)]);
        WorldDrop pot = world.Spawn("desktop", new("花盆", 1), .5, .5);
        WorldDrop tree = world.Spawn("desktop", new("橡树", 1), .5, .3);
        WorldDrop mine = world.Spawn("desktop", new("铁矿脉", 1), .4, .3);
        WorldDrop duck = world.Spawn("desktop", new("鸭", 1), .4, .4);
        WorldDrop manure = world.Spawn("desktop", new("粪便", 1), .6, .4);
        XmlHandlerTable table = await ActionTable();
        List<string> completed = [];
        table.FunctionCompleted += completed.Add;
        Assert.That(table.GetHandlersOfFunction("UseCultivation"), Is.Null.Or.Empty);
        Assert.That(table.GetHandlersOfFunction("ConsumeSimulationItem"), Is.Null.Or.Empty);
        await world.InteractAsync(name, pot.Id, "水壶");
        Assert.That(completed, Is.Empty);
        await InvokeAction(table, "PlantSeed", pot, "小麦种子");
        await InvokeAction(table, "WaterPlant", pot);
        await InvokeAction(table, "Fertilize", pot, "粪便");
        await InvokeAction(table, "ChopTree", tree);
        Assert.That(Current(tree).Name, Is.EqualTo("橡树"));
        await SimulationWorld.Instance.AdvanceWorkAsync(Environment.TickCount64 + 300000);
        await InvokeAction(table, "MineOre", mine);
        await SimulationWorld.Instance.AdvanceWorkAsync(Environment.TickCount64 + 180000);
        await InvokeAction(table, "CleanManure", manure);
        await InvokeAction(table, "PetAnimal", duck);
        await InvokeAction(table, "FeedAnimal", duck, "饲料");
        await InvokeAction(table, "Eat", item: "苹果");
        await InvokeAction(table, "Drink", item: "牛奶");
        await InvokeAction(table, "UseSoap");
        Assert.CatchAsync(() => InvokeAction(table, "WaterPlant", tree));
        Assert.CatchAsync(() => InvokeAction(table, "PlantSeed", pot, "水壶"));
        Assert.CatchAsync(() => InvokeAction(table, "Drink", item: "苹果"));
        Assert.CatchAsync(() => InvokeAction(table, "Eat", item: "牛奶"));
        Assert.CatchAsync(() => InvokeAction(table, "PetAnimal", duck));
        Assert.CatchAsync(() => InvokeAction(table, "Fertilize", pot, "粪便"));
        Assert.That(completed, Is.EqualTo(new[] { "PlantSeed", "WaterPlant", "Fertilize", "ChopTree", "MineOre", "CleanManure",
            "PetAnimal", "FeedAnimal", "Eat", "Drink", "UseSoap" }));
        Assert.That(world.GetCharacter(name).StackCount("粪便"), Is.EqualTo(1));
        Assert.That(Current(tree).Name, Is.EqualTo("树桩"));
        Assert.That(Current(mine).Name, Is.EqualTo("碎石"));
        Assert.That(world.Drops.Count(d => d.WorldId == "desktop" && d.Name == "铁矿石"), Is.EqualTo(1));
    }

    sealed class WorkSpeech
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string Line { get; private set; } = "";

        [XmlFunction(FunctionMode.Content, parallel: true)]
        public async Task Speak(XmlExecutorContext context, [XmlContent] string content)
        {
            if (context.CallMode != CallMode.Content) return;
            await Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Line += content;
        }
    }

    [Test]
    public async Task OneXmlReplyCanSpeakWhileChoppingWithoutAnotherTurn()
    {
        world.Produce(first.Name, "tools", [], [new("斧头", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("梨树", 1), .3, .4);
        ChatActivity activity = (await activities.Activate(first))!;
        XmlFunctionCaller caller = activity.Container.Instances.OfType<XmlFunctionCaller>().Single();
        WorkSpeech speech = new();
        caller.RegisterHandler(speech);
        SimulationWorld.Instance.EffectPlayed += effect => {
            if (effect.Action == "mine") speech.Started.TrySetResult();
        };
        TestModel model = (TestModel)activity.ChatBot.LanguageModel!;
        model.Reply = $"<Speak>小心树枝。</Speak><ChopTree entityId='{tree.Id}'/>";
        ChatResult result = await activity.ChatBot.ChatAsync("砍梨树");
        Assert.That(result.Exception, Is.Null);
        Assert.That(speech.Line, Is.EqualTo("小心树枝。"));
        Assert.That(Progress(tree), Is.Not.Null);
        await SimulationWorld.Instance.AdvanceWorkAsync(Environment.TickCount64 + 180000);
        Assert.That(Current(tree).Name, Is.EqualTo("树桩"));
    }

    [TestCase("梨树")]
    [TestCase("树桩")]
    [TestCase("铁矿脉")]
    [TestCase("黏土堆")]
    public async Task OnlyThePlayerMayCarryRootedResources(string name)
    {
        WorldDrop drop = world.Spawn("desktop", new(name, 1), .4, .5);
        XmlHandlerTable table = await ActionTable();
        Assert.CatchAsync(() => InvokeAction(table, "PackSimulationItem", drop));
        Assert.CatchAsync(() => InvokeAction(table, "GatherResource", drop));
        Assert.CatchAsync(() => table.Handle("MoveSimulationItem", new XmlContext {
            CallMode = CallMode.OneShot, CallChain = [],
            Parameters = ImmutableDictionary<string, string>.Empty.Add("entityId", drop.Id).Add("x", ".3").Add("y", ".2")
        }));
        Assert.That(Current(drop), Is.EqualTo(drop));
        world.PickUp(first.Name, drop.Id);
        Assert.That(world.GetCharacter(first.Name).Inventory[name], Is.EqualTo(1));
    }

    [Test]
    public async Task DigPlaysOnceAndOnlyChargesWhenTheToolIsStillPresent()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        world.Produce(first.Name, "tool", [], [new("铲子", 1)]);
        WorldDrop clay = world.Spawn("desktop", new("黏土堆", 1), .5, .5);
        pet.PlayAt = (_, _) => {
            world.Give(first.Name, second.Name, new("铲子", 1));
            return Task.FromResult(true);
        };
        Assert.CatchAsync(() => InvokeAction(table, "Dig", clay));
        Assert.That(Current(clay), Is.EqualTo(clay));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100));
        pet.Calls.Clear();
        world.Give(second.Name, first.Name, new("铲子", 1));
        pet.PlayAt = (_, _) => Task.FromResult(true);
        await InvokeAction(table, "Dig", clay);
        Assert.That(pet.Calls.Single(), Is.EqualTo("Dig"));
        Assert.That(Current(clay).Name, Is.EqualTo("碎石"));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(99));
        Assert.That(world.Drops.Count(d => d.WorldId == "desktop" && d.Name == "黏土"), Is.EqualTo(1));
    }

    [Test]
    public async Task CuttingResumesAtThePaidProgressAfterLosingTheToolOrMovingTheTree()
    {
        WorldDrop tree = world.Spawn("desktop", new("梨树", 1), .4, .5);
        XmlHandlerTable table = await ActionTable();
        Assert.CatchAsync(() => InvokeAction(table, "ChopTree", tree));
        world.Produce(first.Name, "tool", [], [new("斧头", 1)]);
        List<string> completed = [];
        table.FunctionCompleted += completed.Add;
        SimulationWorld simulation = SimulationWorld.Instance;
        using CancellationTokenSource stop = new();
        stop.Cancel();
        Assert.CatchAsync<OperationCanceledException>(() => table.Handle("ChopTree", new XmlContext {
            CallMode = CallMode.OneShot, CallChain = [],
            Parameters = ImmutableDictionary<string, string>.Empty.Add("entityId", tree.Id)
        }, stop.Token));
        Assert.That(completed, Is.Empty);
        await InvokeAction(table, "ChopTree", tree);
        Assert.CatchAsync(() => InvokeAction(table, "ChopTree", tree));
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(first.Name, tree.Id, "斧头"));
        await simulation.AdvanceWorkAsync(Environment.TickCount64 + 60000);
        world.Give(first.Name, second.Name, new("斧头", 1));
        await simulation.AdvanceWorkAsync(Environment.TickCount64 + 180000);
        Assert.That(Current(tree), Is.EqualTo(tree));
        Assert.That(world.Drops.Any(d => d.Name == "梨种子"), Is.False);
        world.Give(second.Name, first.Name, new("斧头", 1));
        await InvokeAction(table, "ChopTree", tree);
        Assert.That(Progress(tree)!.Remaining, Is.InRange(118, 120));
        await simulation.AdvanceWorkAsync(Environment.TickCount64 + 60000);
        world.MoveDrop(Current(tree), .42, .55);
        await simulation.AdvanceWorkAsync(Environment.TickCount64 + 180000);
        Assert.That(Current(tree).Name, Is.EqualTo("梨树"));
        await InvokeAction(table, "ChopTree", tree);
        Assert.That(Progress(tree)!.Remaining, Is.InRange(58, 60));
        await simulation.AdvanceWorkAsync(Environment.TickCount64 + 60000);
        Assert.That(Current(tree).Name, Is.EqualTo("树桩"));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(97));
        Assert.That(completed, Is.EqualTo(new[] { "ChopTree", "ChopTree", "ChopTree" }));
        WorldDrop[] loot = world.Drops.Where(d => d.WorldId == "desktop" && d.Id != tree.Id).ToArray();
        Assert.That(loot, Has.Length.EqualTo(3));
        await InvokeAction(table, "GatherResource", tree with { Id = string.Join(",", loot.Select(d => d.Id)) });
        Assert.That(world.GetCharacter(first.Name).StackCount("木材"), Is.InRange(8, 12));
        Assert.That(world.GetCharacter(first.Name).StackCount("梨种子"), Is.EqualTo(1));
        Assert.That(world.GetCharacter(first.Name).StackCount("树枝"), Is.EqualTo(1));
    }

    [TestCase("灶台", "鸡蛋", "Cook", "CollectProduct", "煎蛋", 300)]
    [TestCase("水井", "水桶", "Craft", "CollectProduct", "饮用水", 120)]
    [TestCase("鱼塘", "渔网", "StartFishing", "CollectFish", null, 3600)]
    public async Task ProductionNeverConfusesStartingAndCollecting(string device, string input, string start, string take, string? output, int seconds)
    {
        WorldDrop station = world.Spawn("desktop", new(device, 1), .5, .5);
        world.Produce(first.Name, "stock", [], [new(input, 2)]);
        XmlHandlerTable table = await ActionTable();
        List<string> completed = [];
        table.FunctionCompleted += completed.Add;
        Assert.CatchAsync(() => InvokeAction(table, start == "Cook" ? "Craft" : "Cook", station, input));
        Assert.CatchAsync(() => InvokeAction(table, take, station));
        await InvokeAction(table, start, station, input);
        Assert.CatchAsync(() => InvokeAction(table, take, station));
        Advance(Current(station), seconds);
        Assert.CatchAsync(() => InvokeAction(table, start, station, input));
        await InvokeAction(table, take, station);
        Assert.CatchAsync(() => InvokeAction(table, take, station));
        Assert.That(completed, Is.EqualTo(new[] { start, take }));
        Assert.That(Current(station).Data, Is.Empty);
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100));
        if (output != null) Assert.That(world.GetCharacter(first.Name).StackCount(output), Is.EqualTo(1));
    }

    [Test]
    public async Task InteractiveAnimationsWorkWithoutDeskPetControls()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(AnimationOnly)));
        await characters.SaveCharacter(first);
        XmlHandlerTable table = await ActionTable();
        AnimationOnly animation = activities.GetChatActivity(first)!.Container.Instances.OfType<AnimationOnly>().Single();
        animation.PlayAt = (_, _) => Task.FromResult(true);
        WorldDrop pot = world.Spawn("desktop", new("种有小麦的花盆", 1), .5, .5);
        WorldDrop sofa = world.Spawn("desktop", new("沙发", 1), .3, .3);
        world.Produce(first.Name, "can", [], [new("水壶", 1)]);
        await InvokeAction(table, "WaterPlant", pot);
        await InvokeAction(table, "SitDown", sofa);
        await InvokeAction(table, "GetUp");
        Assert.That(animation.Calls, Is.EqualTo(new[] { "WaterPlant", "SitDown", "end" }));
    }

    [Test]
    public async Task TargetedWateringUsesTheVisibleSurfaceOnceAndPreservesGrowth()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        ((TestApplication)(object)app).Dpi = 1.25f;
        SimulationWorld simulation = SimulationWorld.Instance;
        WorldDrop pot = world.Spawn("desktop", new("种有小麦的花盆", 1), .2, .5);
        WorldDrop bottle = world.Spawn("desktop", new("水培花瓶", 1), 1, 0);
        Assert.That(simulation.WateringPoint(bottle), Is.EqualTo(new PointF(931, 8)));
        world.Produce(first.Name, "can", [], [new("水壶", 1)]);
        List<string> effects = [];
        simulation.EffectPlayed += effect => effects.Add(effect.Action);
        PotState before = simulation.ReadPot(pot);
        pet.PlayAt = (target, canStand) => {
            Assert.That(canStand(new PointF(248, 320)), Is.True);
            Assert.That(target, Is.EqualTo(new PointF(192, 305)));
            pet.Position = new(310, 400);
            Advance(pot, 30);
            return Task.FromResult(true);
        };
        await InvokeAction(table, "WaterPlant", pot);
        PotState after = simulation.ReadPot(Current(pot));
        Assert.That(after.Water, Is.EqualTo(before.Water + 25));
        Assert.That(after.RemainingSeconds, Is.LessThan(before.RemainingSeconds));
        Assert.That(effects, Is.Empty);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "WaterPlant" }));

        await world.InteractAsync(first.Name, pot.Id, "水壶");
        Assert.That(pet.Calls, Has.Count.EqualTo(1));
        pet.PlayAt = (_, _) => Task.FromResult(false);
        await InvokeAction(table, "WaterPlant", bottle);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "WaterPlant", "WaterPlant", "move" }));
        Assert.That(effects, Is.EqualTo(new[] { "water", "water" }));
        Assert.That(simulation.ReadPot(Current(bottle)).Water, Is.EqualTo(90));
    }

    [Test]
    public async Task TargetedWateringFollowsTheActorsWorldInsteadOfTheViewedScene()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        WorldDrop pot = world.Spawn("desktop", new("花盆", 1), .5, .5);
        world.Produce(first.Name, "can", [], [new("水壶", 1)]);
        pet.PlayAt = (_, _) => {
            world.SwitchScene("management:forest");
            return Task.FromResult(true);
        };
        await InvokeAction(table, "WaterPlant", pot);
        Assert.That(pet.Visible, Is.False);
        Assert.That(SimulationWorld.Instance.ReadPot(Current(pot)).Water, Is.EqualTo(70));
        pet.PlayAt = async (_, _) => {
            await world.NavigateAsync(first.Name, "management:forest", .5, .5);
            return true;
        };
        Assert.CatchAsync(() => InvokeAction(table, "WaterPlant", pot));
        Assert.That(pet.Visible, Is.True);
        Assert.That(SimulationWorld.Instance.ReadPot(Current(pot)).Water, Is.EqualTo(70));
        Assert.That(pet.Calls, Is.EqualTo(new[] { "WaterPlant", "WaterPlant", "move" }));
    }

    [Test]
    public async Task LargePetOnSmallDesktopUsesOrdinaryWateringBeforePlaying()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        ((TestApplication)(object)app).Screen = new Size(752, 456);
        SimulationWorld simulation = SimulationWorld.Instance;
        WorldDrop pot = world.Spawn("desktop", new("花盆", 1), 234d / 752, 288d / 456);
        world.Produce(first.Name, "can", [], [new("水壶", 1)]);
        List<string> effects = [];
        simulation.EffectPlayed += effect => effects.Add(effect.Action);
        pet.PlayAt = (target, canStand) => {
            Assert.That(target, Is.EqualTo(new PointF(234, 273)));
            Assert.That(canStand(new PointF(275.8f, 223.3f)), Is.True);
            return Task.FromResult(canStand(new PointF(294.8f, 197.3f)) || canStand(new PointF(173.2f, 197.3f)));
        };
        await InvokeAction(table, "WaterPlant", pot);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "WaterPlant", "move" }));
        Assert.That(effects, Is.EqualTo(new[] { "water" }));
        Assert.That(simulation.ReadPot(Current(pot)).Water, Is.EqualTo(70));
    }

    [Test]
    public async Task WateringDoesNotRetryOrSettleInterruptedOrInvalidRequests()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        WorldDrop pot = world.Spawn("desktop", new("花盆", 1), .5, .5);
        List<string> completed = [];
        table.FunctionCompleted += completed.Add;
        Task Water() => InvokeAction(table, "WaterPlant", pot);
        Assert.CatchAsync(Water);
        world.Produce(first.Name, "can", [], [new("水壶", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("橡树", 1), .5, .5);
        Assert.CatchAsync(() => InvokeAction(table, "WaterPlant", tree));
        Assert.That(pet.Calls, Is.Empty);
        pet.PlayAt = (_, _) => Task.FromCanceled<bool>(new CancellationToken(true));
        Assert.CatchAsync(Water);
        pet.PlayAt = (_, _) => throw new InvalidOperationException("忙碌");
        Assert.CatchAsync(Water);
        pet.PlayAt = (_, _) => {
            pet.Position = new(0, 0);
            return Task.FromResult(true);
        };
        Assert.CatchAsync(Water);
        pet.Position = new(600, 400);
        pet.PlayAt = (_, _) => {
            world.MoveDrop(pot, .51, .5);
            return Task.FromResult(true);
        };
        Assert.CatchAsync(Water);
        pet.PlayAt = (_, _) => {
            world.Produce(first.Name, "remove", [new("水壶", 1)], []);
            return Task.FromResult(true);
        };
        Assert.CatchAsync(Water);
        Assert.That(pet.Calls, Is.EqualTo(Enumerable.Repeat("WaterPlant", 5)));
        Assert.That(completed, Is.Empty);
        Assert.That(SimulationWorld.Instance.ReadPot(Current(pot)).Water, Is.EqualTo(45));
    }

    [Test]
    public async Task DesktopClicksDoNotMoveThePetAndPackingReleasesThePose()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        TestWindow window = ((TestApplication)(object)app).Window;
        WorldDrop bed = world.Spawn("desktop", new("双人床", 1), .8, .6);
        window.Send(new { type = "ready" });
        window.Send(new { type = "inspect", id = bed.Id, scene = "desktop" });
        Assert.That((await ReadProfile(window, bed.Id)).GetProperty("playerActions").GetArrayLength(), Is.Zero);
        Assert.That(pet.Calls, Is.Empty);
        Assert.That(SimulationWorld.Instance.RestAt(bed)!.Actor, Is.Null);
        await InvokeAction(table, "Sleep", bed);
        await WaitFor(() => window.Messages.Any(message => message.Contains("\"staged\":true")));
        world.PickUp(first.Name, bed.Id);
        await WaitFor(() => world.GetCharacter(first.Name).StackCount("双人床") == 1);
        Assert.That(SimulationWorld.Instance.RestAt(bed)!.Actor, Is.Null);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", "Sleep", "end" }));
    }

    [Test]
    public async Task SleepInterruptionsReachTheModelOnDesktopMoveAndPickupWithoutUserChat()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        TestModel model = (TestModel)activities.GetChatActivity(first)!.ChatBot.LanguageModel!;
        TestApplication host = (TestApplication)(object)app;
        host.Window.Send(new { type = "ready" });
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .7, .6);
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (actor, text) => notices.Add(actor + text);
        await InterruptSleep(.5, "床已被移动");
        bed = Current(bed);
        host.Hud.Send(new { type = "expand", open = true });
        host.Hud.Send(new { type = "regions", scene = "desktop", rect = new[] { 420, 220, 140, 120 },
            targets = new[] { new { actor = first.Name, left = .36, top = .41, right = .45, bottom = .6 } } });
        await InterruptSleep(.4, "床已被收起");
        Assert.That(world.GetCharacter(first.Name).StackCount("床"), Is.EqualTo(1));

        async Task InterruptSleep(double x, string reason)
        {
            notices.Clear();
            await InvokeAction(table, "Sleep", bed);
            Assert.That(SimulationWorld.Instance.RestAt(bed)!.Actor, Is.EqualTo(first.Name));
            model.Reply = "<!---->";
            host.Window.Send(new { type = "move", scene = "desktop", id = bed.Id, x, y = .5, pointerX = x, pointerY = .5 });
            pet.Interrupt!();
            Assert.That(notices, Has.Count.EqualTo(1));
            Assert.That(notices.Single(), Does.StartWith(first.Name + reason).And.Contain("已醒来"));
            Assert.That(world.GetCharacter(first.Name).Activity, Is.Null);
            Assert.That(SimulationWorld.Instance.RestAt(bed)!.Actor, Is.Null);
            Assert.That(SimulationWorld.Instance.GetSceneTasks(world.Drops), Is.Empty);
            await WaitFor(() => model.LastInput.Contains(reason));
            Assert.That(model.LastInput.Split(reason), Has.Length.EqualTo(2));
        }
    }

    [Test]
    public async Task PosesAreAiOnlyAndReleaseOnGetUpDragRemovalOrTimeout()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, text) => notices.Add(text);
        SimulationWorld simulation = SimulationWorld.Instance;
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .5, .5);
        WorldDrop sofa = world.Spawn("desktop", new("沙发", 1), .3, .3);
        WorldDrop tub = world.Spawn("desktop", new("浴缸", 1), .75, .5);
        await world.InteractAsync(first.Name, bed.Id);
        await world.InteractAsync(first.Name, bed.Id);
        Assert.That(pet.Calls, Is.Empty);
        await InvokeAction(table, "SitDown", sofa);
        Assert.That(pet.Bounds, Is.EqualTo(new RectangleF(304, 195, 112, 90)));
        Assert.That(simulation.RestAt(sofa)!.Staged, Is.True);
        Assert.CatchAsync(() => InvokeAction(table, "SitDown", sofa));
        Assert.CatchAsync(() => InvokeAction(table, "Sleep", sofa));
        Action dragged = pet.Interrupt!;
        dragged();
        Assert.That(notices.Single(), Does.Contain("休息已中断"));
        Assert.That(simulation.RestAt(sofa)!.Actor, Is.Null);
        await InvokeAction(table, "Sleep", bed);
        dragged();
        Assert.That(simulation.RestAt(bed)!.Staged, Is.True);
        TaskCompletionSource exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        pet.Exit = exit.Task;
        Task gettingUp = InvokeAction(table, "GetUp");
        Assert.That(simulation.RestAt(bed)!.Staged, Is.True);
        exit.SetResult();
        await gettingUp;
        Assert.That(notices, Has.Count.EqualTo(1));
        Assert.That(simulation.RestAt(bed)!.Actor, Is.Null);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", "SitDown", "move", "Sleep", "end" }));
        await InvokeAction(table, "Bathe", tub);
        await simulation.AdvanceRestAsync(900);
        Assert.That(notices, Has.Count.EqualTo(2));
        Assert.That(notices.Last(), Does.Contain("泡澡已结束"));
        Assert.That(simulation.RestAt(tub)!.Actor, Is.Null);
        await InvokeAction(table, "SitDown", sofa);
        world.MoveDrop(sofa, .2, .3);
        Assert.That(pet.Calls.Count(call => call == "end"), Is.EqualTo(3));
        pet.HasClip = false;
        await InvokeAction(table, "Sleep", bed);
        Assert.That(simulation.RestAt(bed)!.Staged, Is.False);
        Assert.That(pet.Calls.Last(), Is.EqualTo("sleep"));
        await InvokeAction(table, "GetUp");
        Assert.That(pet.Calls.Last(), Is.EqualTo("stand"));
    }

    [TestCase("橡树", "ChopTree", "斧头", 441.44f)]
    [TestCase("铁矿脉", "MineOre", "矿镐", 396.4f)]
    [TestCase("洗手池", "Wash", null, 383.41f)]
    public async Task MotionsRepeatUntilAssistedCompletion(string name, string action, string? tool, float height)
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        if (tool != null) world.Produce(first.Name, "tools", [], [new(tool, 1)]);
        WorldDrop entity = world.Spawn("desktop", new(name, 1), .5, .5);
        TaskCompletionSource<bool> second = new();
        pet.PlayAt = (point, canStand) => {
            Assert.That(point.Y, Is.EqualTo(height).Within(.01));
            Assert.That(canStand(new PointF(600, 400)));
            Assert.That(canStand(PointF.Empty), Is.False);
            if (pet.Calls.Count == 1) world.SwitchScene("management:forest");
            return pet.Calls.Count == 2 ? second.Task : Task.FromResult(true);
        };
        await InvokeAction(table, action, entity);
        await WaitFor(() => pet.Calls.Count == 2);
        Assert.That(pet.Visible, Is.False);
        world.SwitchScene("desktop");
        string ticket = Progress(entity)!.Ticket;
        for (int i = 0; i < 5; i++) await SimulationWorld.Instance.AssistAsync(Current(entity), ticket);
        second.SetResult(true);
        Assert.That(pet.Calls.Count(call => call == action), Is.EqualTo(2));
        Assert.That(Progress(entity), Is.Null);
    }

    [Test]
    public async Task HiddenSwingKeepsPlayingAndRealCancellationStillStopsIt()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        world.Produce(first.Name, "tools", [], [new("斧头", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("橡树", 1), .5, .5);
        TaskCompletionSource<bool> swing = new();
        pet.PlayAt = (_, _) => pet.Calls.Count == 1 ? Task.FromResult(true) : swing.Task;
        await InvokeAction(table, "ChopTree", tree);
        string ticket = Progress(tree)!.Ticket;
        world.SwitchScene("management:forest");
        TaskCompletionSource<bool> next = new();
        pet.PlayAt = (_, _) => next.Task;
        swing.SetResult(true);
        await WaitFor(() => pet.Calls.Count == 3);
        Assert.That(pet.Visible, Is.False);
        Assert.That(Progress(tree)?.Ticket, Is.EqualTo(ticket));
        next.SetCanceled();
        await WaitFor(() => Progress(tree) == null);
        world.SwitchScene("desktop");
        Assert.That(Progress(tree), Is.Null);
        Assert.That(Current(tree), Is.EqualTo(tree));
    }

    [Test]
    public async Task DraggingDuringARepeatedSwingStopsTheCurrentJob()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        world.Produce(first.Name, "tools", [], [new("斧头", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("橡树", 1), .5, .5);
        TaskCompletionSource<bool> swing = new();
        pet.PlayAt = (_, _) => pet.Calls.Count == 1 ? Task.FromResult(true) : swing.Task;
        await InvokeAction(table, "ChopTree", tree);
        string ticket = Progress(tree)!.Ticket;
        swing.SetCanceled();
        await WaitFor(() => Progress(tree) == null);
        await SimulationWorld.Instance.AssistAsync(tree, ticket);
        Assert.That(Current(tree), Is.EqualTo(tree));
        Assert.That(pet.Calls, Is.EqualTo(new[] { "ChopTree", "ChopTree" }));
    }

    [Test]
    public async Task InterruptedSwingDoesNotStartWorkOrWalkAgain()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        world.Produce(first.Name, "tools", [], [new("斧头", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("橡树", 1), .5, .5);
        pet.PlayAt = (_, _) => Task.FromCanceled<bool>(new CancellationToken(true));
        Assert.CatchAsync<OperationCanceledException>(() => InvokeAction(table, "ChopTree", tree));
        Assert.That(Progress(tree), Is.Null);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "ChopTree" }));
    }

    [Test]
    public async Task WashingMotionCancelledAfterStartingReportsNoGainOnce()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        WorldDrop basin = world.Spawn("desktop", new("洗手池", 1), .5, .5);
        WorldNeeds before = world.ChangeNeeds(first.Name, new(0, 0, -30, 0));
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, text) => notices.Add(text);
        TaskCompletionSource<bool> cycle = new();
        pet.PlayAt = (_, _) => pet.Calls.Count == 1 ? Task.FromResult(true) : cycle.Task;
        await InvokeAction(table, "Wash", basin);
        Assert.That(Progress(basin), Is.Not.Null);
        cycle.SetCanceled();
        await WaitFor(() => notices.Count != 0);
        await SimulationWorld.Instance.AdvanceRestAsync(120);
        Assert.That(Progress(basin), Is.Null);
        Assert.That(world.GetCharacter(first.Name).Needs, Is.EqualTo(before));
        Assert.That(notices.Single(), Does.Contain("洗漱").And.Contain("未结算"));
    }

    [Test]
    public async Task EachRestingPlaceUsesItsOwnLayers()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        foreach ((string name, FurniturePose pose) in FurniturePose.Layouts)
        {
            WorldDrop furniture = world.Spawn("desktop", new(name, 1), .5, .5);
            await InvokeAction(table, pose.Action, furniture);
            Assert.That(SimulationWorld.Instance.RestAt(furniture)!.Staged, Is.True, name);
            Assert.That(pet.Calls.Last(), Is.EqualTo(pose.Action));
            await InvokeAction(table, "GetUp");
        }
    }

    [Test]
    public async Task AnglerNeedsTheRodAndTheSpotEvenWhenHelped()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, text) => notices.Add(text);
        world.Produce(first.Name, "line", [], [new("鱼竿", 1), new("鱼饵", 1)]);
        WorldDrop pond = world.Spawn("desktop", new("鱼塘", 1), .48, .52);
        SimulationWorld simulation = SimulationWorld.Instance;
        await InvokeAction(table, "StartFishing", pond);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", "SitDown" }));
        const string prefix = "data:image/png;base64,";
        Assert.That(pet.Foreground, Does.StartWith(prefix));
        using MemoryStream png = new(Convert.FromBase64String(pet.Foreground[prefix.Length..]));
        using Bitmap layer = new(png);
        Assert.That(layer.Size, Is.EqualTo(new Size(112, 90)));
        Assert.That(layer.GetPixel(0, 0).A, Is.Zero);
        Assert.That(layer.GetPixel(57, 59).A, Is.Positive);
        Assert.That(layer.GetPixel(103, 45).A, Is.Positive);
        string ticket = Progress(pond)!.Ticket;
        Assert.That(Progress(pond)!.Icon, Does.EndWith("/fishing-rod.png"));
        await simulation.AssistAsync(Current(pond), ticket);
        Assert.That(Progress(pond)!.Remaining, Is.EqualTo(1440));
        world.SwitchScene("management:mine");
        Assert.That(pet.Visible, Is.False);
        await simulation.AdvanceRestAsync(240);
        Assert.That(Progress(pond)!.Remaining, Is.EqualTo(1200));
        world.SwitchScene("desktop");
        Assert.That(pet.Visible, Is.True);
        Assert.That(simulation.RestAt(Current(pond))!.Staged, Is.True);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", "SitDown" }));
        await simulation.AdvanceRestAsync(30);
        Assert.That(notices, Is.Empty);
        pet.Position = new(10, 10);
        await simulation.AssistAsync(Current(pond), ticket);
        Assert.That(notices.Single(), Does.Contain("已离开鱼塘").And.Contain("垂钓已暂停"));
        Assert.That(Progress(pond), Is.Null);
        Advance(Current(pond), 86400);
        Assert.CatchAsync(() => InvokeAction(table, "CollectFish", pond));
        await InvokeAction(table, "StartFishing", pond);
        Assert.That(Progress(pond)!.Remaining, Is.EqualTo(1170));
        world.Give(first.Name, second.Name, new("鱼竿", 1));
        Assert.That(notices, Has.Count.EqualTo(2));
        Assert.That(notices.Last(), Does.Contain("缺少鱼竿").And.Contain("垂钓已暂停"));
        await simulation.AdvanceRestAsync(1800);
        Assert.That(SimulationWorld.IsReady(Current(pond)), Is.False);
        Assert.That(Progress(pond), Is.Null);
        world.Give(second.Name, first.Name, new("鱼竿", 1));
        await InvokeAction(table, "StartFishing", pond);
        await simulation.AssistAsync(Current(pond), ticket);
        Assert.That(Progress(pond)!.Remaining, Is.EqualTo(1170));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100));
        await simulation.AdvanceRestAsync(1170);
        Assert.That(notices, Has.Count.EqualTo(3));
        Assert.That(notices.Last(), Does.Contain("CollectFish"));
        Assert.That(SimulationWorld.IsReady(Current(pond)), Is.True);
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(99));
        await InvokeAction(table, "CollectFish", pond);
        Assert.CatchAsync(() => InvokeAction(table, "CollectFish", pond));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(99));
    }

    [TestCase("GatherResource", "木材", .5, .5, 600, 456)]
    [TestCase("CleanManure", "粪便", 1, 1, 1160, 800)]
    public async Task GroundPickupAlignsFeetWithTheVisibleBottomWithoutSavingFeetAsPosition(
        string action, string item, double x, double y, int footX, int footY)
    {
        ((TestApplication)(object)app).Dpi = 2;
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        WorldDrop drop = world.Spawn("desktop", new(item, 1), x, y);
        await InvokeAction(table, action, drop);
        Assert.That(pet.Position + ((IDeskPetBody)pet).FootOffset, Is.EqualTo(new Vector2(footX, footY)));
        WorldCharacter actor = world.GetCharacter(first.Name);
        Assert.That((actor.X, actor.Y), Is.EqualTo(((double?)pet.Position.X / 1200, (double?)pet.Position.Y / 800)));
        Assert.That(actor.StackCount(item), Is.EqualTo(1));
    }

    [Test]
    public async Task GroundPickupChecksTheActualFeetWhenMovementIsBlocked()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        WorldDrop wood = world.Spawn("desktop", new("木材", 1), .5, .5);
        pet.MovementBlocked = true;
        // 物品下沿为 428，800 像素高的屏幕允许相距 128 像素。
        pet.Position = new Vector2(600, 428 + 129) - ((IDeskPetBody)pet).FootOffset;
        Assert.CatchAsync(() => InvokeAction(table, "GatherResource", wood));
        Assert.That(world.Drops, Does.Contain(wood));
        pet.Position -= Vector2.UnitY;
        await InvokeAction(table, "GatherResource", wood);
        Assert.That(world.GetCharacter(first.Name).StackCount(wood.Name), Is.EqualTo(1));
    }

    [Test]
    public async Task NearbyPickupsAndCraftingWalkToEachShortId()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        pet.Position = new(480, 320);
        WorldDrop wood = world.Spawn("desktop", new("木材", 1), .52, .50);
        WorldDrop apple = world.Spawn("desktop", new("苹果", 1), .54, .50);
        await table.Handle("GatherResource", new XmlContext {
            CallMode = CallMode.OneShot, CallChain = [],
            Parameters = ImmutableDictionary<string, string>.Empty.Add("entityId",
                $"{WorldPlatform.ShortId(wood.Id)},{WorldPlatform.ShortId(apple.Id)}")
        });
        Assert.That(world.GetCharacter(first.Name).StackCount("木材"), Is.EqualTo(1));
        Assert.That(world.GetCharacter(first.Name).StackCount("苹果"), Is.EqualTo(1));
        WorldDrop well = world.Spawn("desktop", new("水井", 1), .56, .5);
        world.Produce(first.Name, "bucket", [], [new("水桶", 1)]);
        await InvokeAction(table, "Craft", well with { Id = WorldPlatform.ShortId(well.Id) }, "水桶");
        Assert.That(pet.Position, Is.EqualTo(new Vector2(672, 400)));
        Assert.That(Current(well).Data, Does.Contain("RemainingSeconds"));
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", "move", "move" }));
    }

    [TestCase("床", "Sleep")]
    [TestCase("沙发", "SitDown")]
    public async Task StartingAHiddenPoseSurvivesRepeatedSceneChangesUntilGettingUp(string name, string action)
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, text) => notices.Add(text);
        WorldDrop furniture = world.Spawn("desktop", new(name, 1), .4, .5);
        world.SwitchScene("management:forest");
        await InvokeAction(table, action, furniture);
        Assert.That(pet.Visible, Is.False);
        for (int i = 0; i < 2; i++)
        {
            world.SwitchScene("desktop");
            Assert.That(pet.Visible, Is.True);
            Assert.That(SimulationWorld.Instance.RestAt(furniture)!.Staged, Is.True);
            world.SwitchScene("management:mine");
            Assert.That(pet.Visible, Is.False);
        }
        await InvokeAction(table, "GetUp");
        world.SwitchScene("desktop");
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", action, "end" }));
        Assert.That(SimulationWorld.Instance.RestAt(furniture)!.Actor, Is.Null);
        Assert.That(notices, Is.Empty);
    }

    [Test]
    public async Task SwitchingSceneDuringBathKeepsProgressAndTheSamePose()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, text) => notices.Add(text);
        WorldDrop tub = world.Spawn("desktop", new("浴缸", 1), .5, .5);
        await InvokeAction(table, "Bathe", tub);
        SimulationWorld simulation = SimulationWorld.Instance;
        world.SwitchScene("management:forest");
        Assert.That(pet.Visible, Is.False);
        await simulation.AdvanceRestAsync(240);
        world.SwitchScene("desktop");
        Assert.That(pet.Visible, Is.True);
        Assert.That(simulation.RestAt(tub)!.Staged, Is.True);
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", "Bathe" }));
        Assert.That(Progress(tub)!.Remaining, Is.EqualTo(660));
        Assert.That(notices, Is.Empty);
        pet.Interrupt!();
        Assert.That(Progress(tub), Is.Null);
        Assert.That(notices.Single(), Does.Contain("泡澡").And.Contain("未结算"));
    }

    [Test]
    public async Task CarryingWalksToTheOriginalPotBeforeItsDestination()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        pet.Position = new(504, 496);
        WorldDrop pot = world.Spawn("desktop", new("种有番茄的花盆", 1), .58, .58);
        await table.Handle("MoveSimulationItem", new XmlContext {
            CallMode = CallMode.OneShot, CallChain = [],
            Parameters = ImmutableDictionary<string, string>.Empty.Add("entityId", pot.Id).Add("x", "0.5").Add("y", "0.62")
        });
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", "move" }));
        Assert.That((Current(pot).X, Current(pot).Y, Current(pot).Data), Is.EqualTo((.5, .62, pot.Data)));
    }

    [Test]
    public async Task WalkToPlacementOutsideReach()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        world.Produce(first.Name, "stock", [], [new("浴缸", 1)]);
        await table.Handle("PlaceSimulationItem", new XmlContext {
            CallMode = CallMode.OneShot, CallChain = [],
            Parameters = ImmutableDictionary<string, string>.Empty.Add("itemName", "浴缸").Add("x", "0.75").Add("y", "0.3")
        });
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move" }));
        Assert.That(world.Drops.Any(d => d.WorldId == "desktop" && d.Name == "浴缸" && d.X == .75 && d.Y == .3));
    }

    async Task<(XmlHandlerTable, PosePet)> PetActions()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(PosePet)));
        await characters.SaveCharacter(first);
        XmlHandlerTable table = await ActionTable();
        return (table, activities.GetChatActivity(first)!.Container.Instances.OfType<PosePet>().Single());
    }

    async Task<XmlHandlerTable> ActionTable()
    {
        ChatActivity activity = (await activities.Activate(first))!;
        return activity.Container.Instances.OfType<XmlFunctionCaller>().Single().HandlerTable;
    }

    static Task InvokeAction(XmlHandlerTable table, string action, WorldDrop? drop = null, string? item = null)
    {
        ImmutableDictionary<string, string> parameters = ImmutableDictionary<string, string>.Empty;
        if (drop != null) parameters = parameters.Add("entityId", drop.Id);
        if (item != null) parameters = parameters.Add("itemName", item);
        return table.Handle(action, new XmlContext {
            CallMode = CallMode.OneShot, Parameters = parameters, CallChain = ImmutableList<string>.Empty
        });
    }
}
