using System.Text.Json;
using Alife.Function.LifeSimulation;
using Alife.Function.Rendering;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public async Task PlayerCanWaterTendAndComfortWithoutACharacterOrItems()
    {
        TestWindow window = ((TestApplication)(object)app).Window;
        string scene = "home:" + first.Name;
        world.SwitchScene(scene);
        Assert.That(world.GetCharacter(first.Name).WorldId, Is.Not.EqualTo(scene));
        Assert.That(world.GetCharacter(first.Name).StackCount("水壶"), Is.Zero);
        WorldDrop pot = world.Spawn(scene, new("种有荷花的水培花瓶", 1), .3, .4);
        WorldDrop duck = world.Spawn(scene, new("鸭", 1), .7, .4);
        window.Send(new { type = "ready" });
        await ReadProfile(window, null, scene);
        window.Send(new { type = "inspect", scene, id = pot.Id });
        JsonElement planted = await ReadProfile(window, pot.Id, scene);
        Assert.That(planted.GetProperty("category").GetString(), Does.Contain("种植"));
        Assert.That(planted.TryGetProperty("actions", out _), Is.False);
        Assert.That(Entry(planted, "stats", "品质").GetProperty("max").GetInt32(), Is.EqualTo(12));
        Assert.That(Entry(planted, "details", "照料").GetProperty("value").GetString(), Does.Contain("每日2次"));
        Assert.That(Entry(planted, "playerActions", "浇水").GetProperty("icon").GetString(), Is.EqualTo("../Icons/watering-can.png"));
        JsonElement tended = await Care(pot, planted, "照料", "comfort");
        Assert.That(Entry(tended, "details", "照料").GetProperty("value").GetString(), Does.Contain("已照料"));
        Assert.That(tended.GetProperty("playerActions").GetArrayLength(), Is.EqualTo(1));
        JsonElement watered = await Care(pot, tended, "浇水", "water");
        Assert.That(Entry(watered, "stats", "水分").GetProperty("value").GetInt32(), Is.EqualTo(90));

        window.Send(new { type = "inspect", scene, id = duck.Id });
        JsonElement animal = await ReadProfile(window, duck.Id, scene);
        Assert.That(Entry(animal, "stats", "心情").GetProperty("max").GetInt32(), Is.EqualTo(100));
        Assert.That(Entry(animal, "details", "栖息").GetProperty("value").GetString(), Does.Contain("鱼塘"));
        JsonElement cared = await Care(duck, animal, "安抚", "comfort");
        Assert.That(Entry(cared, "stats", "心情").GetProperty("value").GetInt32(), Is.EqualTo(72));
        Assert.That(cared.GetProperty("playerActions").GetArrayLength(), Is.Zero);

        async Task<JsonElement> Care(WorldDrop drop, JsonElement profile, string label, string effect)
        {
            long revision = profile.GetProperty("revision").GetInt64();
            string? action = Entry(profile, "playerActions", label).GetProperty("key").GetString();
            window.Send(new { type = "player", scene, id = drop.Id, action, revision });
            await WaitFor(() => window.Messages.Any(m => m.Contains(drop.Id) && m.Contains($"\"action\":\"{effect}\"")));
            Assert.That(Current(drop).Revision, Is.EqualTo(revision + 1));
            return await ReadProfile(window, drop.Id, scene, revision + 1);
        }

        static JsonElement Entry(JsonElement profile, string group, string label) =>
            profile.GetProperty(group).EnumerateArray().Single(item => item.GetProperty("label").GetString() == label);
    }

    [Test]
    public async Task PlayerCannotApplyStaleUnavailableOrUninspectedActions()
    {
        TestWindow window = ((TestApplication)(object)app).Window;
        WorldDrop pot = world.Spawn("desktop", new("花盆", 1), .4, .4);
        window.Send(new { type = "ready" });
        window.Send(new { type = "inspect", scene = "desktop", id = pot.Id });
        JsonElement menu = await ReadProfile(window, pot.Id);
        Assert.That(menu.GetProperty("playerActions").GetArrayLength(), Is.EqualTo(1));
        world.MoveDrop(pot, .5, .5);
        WorldDrop moved = Current(pot);
        window.Send(new { type = "player", scene = "desktop", id = pot.Id, action = "water", revision = pot.Revision });
        window.Send(new { type = "player", scene = "desktop", id = pot.Id, action = "tend", revision = moved.Revision });
        window.Send(new { type = "inspect", scene = "desktop", id = (string?)null });
        window.Send(new { type = "player", scene = "desktop", id = pot.Id, action = "water", revision = moved.Revision });
        await WaitFor(() => window.Messages.Count(m => m.Contains("\"notice\"")) == 3);
        Assert.That(Current(pot), Is.EqualTo(moved));
        Assert.That(window.Messages.Any(m => m.Contains("\"effect\"")), Is.False);
    }

    [Test]
    public async Task ToolsFeedsAndMaterialCountsBelongToTheActiveRoleOnly()
    {
        await ActionTable();
        TestWindow window = ((TestApplication)(object)app).Window;
        world.Produce(first.Name, "kit", [], [new("金币", 1), new("外部插件物品", 1), new("水壶", 1), new("铲子", 1),
            new("荷花种子", 1), new("蘑菇菌种", 1), new("堆肥", 1), new("玉米", 2), new("木材", 1), new("煤炭", 1)]);
        WorldDrop pot = world.Spawn("desktop", new("水培花瓶", 1), .3, .4);
        WorldDrop duck = world.Spawn("desktop", new("鸭", 1), .7, .4);
        WorldDrop kiln = world.Spawn("desktop", new("窑炉", 1), .6, .4);
        window.Send(new { type = "ready" });
        await ReadProfile(window, null);
        RoleActions initial = Roles();
        Assert.That(initial.Stock["木材"], Is.EqualTo(1));
        Assert.That(initial.Stock.ContainsKey("外部插件物品"), Is.False);
        Assert.That(initial.Stock.ContainsKey("金币"), Is.False);
        Assert.That(initial.Targets.Single(t => t.Id == kiln.Id).Recipes!.Any(r => r.Quantity == 12), Is.True);
        world.Produce(first.Name, "more-wood", [], [new("木材", 11)]);
        Assert.That(Roles().Stock["木材"], Is.EqualTo(12));
        EntityProfile.Action seed = initial.Targets.Single(t => t.Id == pot.Id).Actions.Single(a => a.Label == "播种");
        Assert.That(seed.Item, Is.EqualTo("荷花种子"));
        await world.InteractAsync(first.Name, pot.Id, seed.Item);
        List<EntityProfile.Action> garden = Roles().Targets.Single(t => t.Id == pot.Id).Actions;
        Assert.That(garden.Single(a => a.Label == "铲除").Confirm, Is.True);
        Assert.That(garden.Single(a => a.Label == "浇水").Item, Is.EqualTo("水壶"));
        Assert.That(initial.Targets.Single(t => t.Id == duck.Id).Actions.Single(a => a.Label == "喂食").Item, Is.EqualTo("玉米"));
        await world.InteractAsync(first.Name, duck.Id, "玉米");
        Assert.That(Roles().Targets.Single(t => t.Id == duck.Id).Actions.Single(a => a.Label == "喂食").Confirm, Is.True);

        RoleActions Roles() => world.GetRoleActions(first.Name, world.Drops.Where(d => d.WorldId == "desktop").ToList())!;
    }

    [Test]
    public async Task EntityProfileWorksWithoutActorsAndClearsOnSceneChange()
    {
        TestWindow window = ((TestApplication)(object)app).Window;
        string scene = "home:" + first.Name;
        world.SwitchScene(scene);
        WorldDrop ore = world.Spawn(scene, new("铁矿脉", 1), .4, .4);
        window.Send(new { type = "ready" });
        window.Send(new { type = "inspect", scene, id = ore.Id });
        JsonElement profile = await ReadProfile(window, ore.Id, scene);
        Assert.That(window.Priorities, Is.EqualTo(new[] { 2 }));
        JsonElement details = profile.GetProperty("details");
        Assert.That(details.EnumerateArray().Select(row => row.GetProperty("value").GetString()),
            Does.Contain("3分钟").And.Contain("精力 −3").And.Contain("矿镐"));
        Assert.That(profile.GetProperty("icons").EnumerateObject(), Is.Empty);
        SpriteLayer.NotifyWindowsAdded();
        await WaitFor(() => window.Priorities.Count == 2);
        Assert.That(window.Priorities, Is.EqualTo(new[] { 2, 2 }));
        world.SwitchScene("desktop");
        await ReadProfile(window, null);
        Assert.That(window.Priorities, Is.EqualTo(new[] { 2, 2, 0 }));
        world.SwitchScene(scene);
        await ReadProfile(window, null, scene);
    }

    [Test]
    public async Task EntityProfileReportsSignedPerItemEffectsAndRunningWork()
    {
        TestWindow window = ((TestApplication)(object)app).Window;
        SimulationWorld simulation = SimulationWorld.Instance;
        simulation.RegisterItem("样例饮料", new(simulation.GetIcon("apple"), Restores: new(-2, 7, 0, -1)), "饮品");
        WorldDrop apple = world.Spawn("desktop", new("苹果", 3), .2, .3);
        WorldDrop drink = world.Spawn("desktop", new("样例饮料", 1), .7, .4);
        WorldDrop oak = world.Spawn("desktop", new("橡树", 1), .4, .4);
        world.Produce(first.Name, "axe", [], [new("斧头", 1)]);
        await InvokeAction(await ActionTable(), "ChopTree", oak);
        window.Send(new { type = "ready" });
        window.Send(new { type = "inspect", scene = "desktop", id = apple.Id });
        JsonElement effect = (await ReadProfile(window, apple.Id)).GetProperty("details")[0];
        Assert.That(effect.GetProperty("label").GetString(), Is.EqualTo("每份"));
        Assert.That(effect.GetProperty("value").GetString(), Is.EqualTo("饱食 +12 · 水分 +8"));
        window.Send(new { type = "inspect", scene = "desktop", id = drink.Id });
        effect = (await ReadProfile(window, drink.Id)).GetProperty("details")[0];
        Assert.That(effect.GetProperty("value").GetString(), Is.EqualTo("饱食 -2 · 水分 +7 · 精力 -1"));
        window.Send(new { type = "inspect", scene = "desktop", id = oak.Id });
        JsonElement working = await ReadProfile(window, oak.Id);
        Assert.That(working.GetProperty("playerActions").GetArrayLength(), Is.Zero);
        Assert.That(working.GetProperty("details").EnumerateArray().Select(row => row.GetProperty("label").GetString()),
            Is.EqualTo(new[] { "作业", "进度" }));
        Assert.That(simulation.Status(oak, world.Drops).Hint, Does.Contain(first.Name).And.Contain("还需"));
    }

    [Test]
    public void EntityProfileSupportsEveryRegisteredItemWithoutChangingDescriptions()
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        IReadOnlyList<WorldDrop> drops = world.Drops;
        foreach (string name in world.ItemNames.Where(simulation.Owns))
        {
            WorldDrop drop = new("test", "desktop", name, 1, .5, .5, simulation.GetItem(name).InitialData);
            EntityProfile profile = simulation.CreateProfile(drop);
            EntityStatus status = simulation.Status(drop, drops, profile);
            Assert.That(status.Hint, Is.EqualTo(simulation.Status(drop, drops).Hint), name);
            Assert.That(profile.Stats.All(stat => stat.Value >= 0 && stat.Value <= stat.Max), Is.True, name);
            Assert.That(profile.Icons.Values.All(icon => icon.StartsWith("../Icons/", StringComparison.Ordinal)), Is.True, name);
        }
    }

    static async Task<JsonElement> ReadProfile(TestWindow window, string? id, string scene = "desktop", long? revision = null)
    {
        JsonElement frame = default;
        JsonElement selected = default;
        await WaitFor(() => {
            while (window.Messages.TryDequeue(out string? message))
            {
                JsonElement body = JsonSerializer.Deserialize<JsonElement>(message);
                if (body.GetProperty("type").GetString() == "state") frame = body;
            }
            if (frame.ValueKind != JsonValueKind.Object || frame.GetProperty("scene").GetString() != scene) return false;
            selected = frame.GetProperty("objects").EnumerateArray()
                .SingleOrDefault(o => o.GetProperty("profile").ValueKind == JsonValueKind.Object);
            if (selected.ValueKind == JsonValueKind.Undefined) return id == null;
            return selected.GetProperty("id").GetString() == id &&
                (revision == null || selected.GetProperty("profile").GetProperty("revision").GetInt64() == revision);
        });
        Assert.That(frame.TryGetProperty("actors", out _), Is.False);
        return id == null ? default : selected.GetProperty("profile");
    }
}
