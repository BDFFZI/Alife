using System.Text.Json;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public async Task ExpandedHudFollowsTheViewedSceneWithoutSelectingAnActor()
    {
        TestWindow hud = ((TestApplication)(object)app).Hud;
        hud.Send(new { type = "expand", open = true });
        JsonElement desktop = await ReadSceneMessage(WorldPlatform.Desktop);
        AssertEnvironment(desktop, 100, 50);
        Assert.That(desktop.GetProperty("resources").ValueKind, Is.EqualTo(JsonValueKind.Null));

        string home = "home:" + first.Name;
        hud.Send(new { type = "view", id = home });
        JsonElement house = await ReadSceneMessage(home);
        AssertEnvironment(house, 100, 50);
        Assert.That(house.GetProperty("resources").ValueKind, Is.EqualTo(JsonValueKind.Null));

        hud.Send(new { type = "view", id = "management:forest" });
        JsonElement forest = await ReadSceneMessage("management:forest");
        Assert.That(forest.GetProperty("actor").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(forest.GetProperty("people").GetArrayLength(), Is.Zero);
        AssertEnvironment(forest, 75, 65);
        AssertResources(forest, 9, 10, null);

        hud.Send(new { type = "view", id = Coast.SceneId });
        JsonElement coast = await ReadSceneMessage(Coast.SceneId);
        AssertEnvironment(coast, 100, 90);
        AssertResources(coast, 5, 6, null);

        hud.Send(new { type = "view", id = "management:mine" });
        JsonElement mine = await ReadSceneMessage("management:mine");
        AssertEnvironment(mine, 0, 80);
        AssertResources(mine, 6, 6, null);

        hud.Send(new { type = "expand", open = false });
        JsonElement badge = await ReadSceneMessage("management:mine", "badge");
        Assert.That(badge.GetProperty("count").GetInt32(), Is.EqualTo(7));
        Assert.That(badge.TryGetProperty("environment", out _), Is.False);
        Assert.That(badge.TryGetProperty("resources", out _), Is.False);

        static void AssertEnvironment(JsonElement state, int light, int humidity)
        {
            JsonElement environment = state.GetProperty("environment");
            Assert.That(environment.GetProperty("light").GetInt32(), Is.EqualTo(light));
            Assert.That(environment.GetProperty("humidity").GetInt32(), Is.EqualTo(humidity));
        }
    }

    [Test]
    public async Task HudCountsResourceEntitiesAndReceivesNewDeadlinesWithoutFurtherEdits()
    {
        const string forest = "management:forest";
        long start = storage.GetObject<long>("LifeSimulation/LastGrowth");
        TestWindow hud = ((TestApplication)(object)app).Hud;
        hud.Send(new { type = "expand", open = true });
        hud.Send(new { type = "view", id = forest });
        AssertResources(await ReadSceneMessage(forest), 9, 10, null);

        SimulationWorld.Instance.AdvanceTo(start + 30);
        AssertResources(await ReadSceneMessage(forest), 9, 10, start + 12 * 3600);
        WorldDrop stack = world.Spawn(forest, new("木材", 8), .3, .2);
        AssertResources(await ReadSceneMessage(forest), 10, 10, null);
        WorldDrop extra = world.Spawn(forest, new("树枝", 2), .2, .2);
        AssertResources(await ReadSceneMessage(forest), 11, 10, null);

        SimulationWorld.Instance.AdvanceTo(start + 60);
        Assert.That(world.TryEditWorld([new(stack, QuantityDelta: -8), new(extra, QuantityDelta: -2)]), Is.True);
        AssertResources(await ReadSceneMessage(forest), 9, 10, null);
        SimulationWorld.Instance.AdvanceTo(start + 90);
        AssertResources(await ReadSceneMessage(forest), 9, 10, start + 60 + 12 * 3600);
    }

    [Test]
    public async Task HudUsesPersistedTideAndMineRefillTimes()
    {
        const string mine = "management:mine";
        WorldDrop stone = world.Drops.Single(item => item.WorldId == mine && item.Name == "碎石");
        Assert.That(world.TryEditWorld([new(stone, QuantityDelta: -1)]), Is.True);
        const long day = 24 * 3600;
        long midnight = storage.GetObject<long>("LifeSimulation/LastGrowth") / day * day;
        long start = midnight + 7 * 3600;
        storage.SetObject("LifeSimulation/LastGrowth", start);
        SimulationWorld.Instance.AdvanceTo(start + 30);
        Dictionary<string, long> saved = storage.GetObject<Dictionary<string, long>>("LifeSimulation/Refill")!;
        Assert.That(saved[Coast.SceneId], Is.EqualTo(midnight + day));
        Assert.That(saved[mine], Is.EqualTo(start + day));

        TestWindow hud = ((TestApplication)(object)app).Hud;
        hud.Send(new { type = "expand", open = true });
        hud.Send(new { type = "view", id = Coast.SceneId });
        AssertResources(await ReadSceneMessage(Coast.SceneId), 5, 6, saved[Coast.SceneId]);
        hud.Send(new { type = "view", id = mine });
        AssertResources(await ReadSceneMessage(mine), 5, 6, saved[mine]);
    }

    async Task<JsonElement> ReadSceneMessage(string scene, string type = "state")
    {
        TestWindow hud = ((TestApplication)(object)app).Hud;
        JsonElement last = default;
        await WaitFor(() => {
            while (hud.Messages.TryDequeue(out string? message)) last = JsonSerializer.Deserialize<JsonElement>(message);
            return last.ValueKind == JsonValueKind.Object && last.GetProperty("type").GetString() == type &&
                last.GetProperty("scene").GetString() == scene;
        });
        return last;
    }

    static void AssertResources(JsonElement state, int count, int limit, long? nextAt)
    {
        JsonElement resources = state.GetProperty("resources");
        Assert.That(resources.GetProperty("count").GetInt32(), Is.EqualTo(count));
        Assert.That(resources.GetProperty("limit").GetInt32(), Is.EqualTo(limit));
        Assert.That(resources.GetProperty("nextAt").Deserialize<long?>(), Is.EqualTo(nextAt));
    }
}
