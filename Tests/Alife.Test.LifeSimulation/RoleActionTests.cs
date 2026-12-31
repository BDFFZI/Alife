using System.Linq;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [TestCase("床", "睡觉", "Sleep", "已躺下睡觉", null)]
    [TestCase("浴缸", "泡澡", "Bathe", "开始泡澡", 900)]
    [TestCase("沙发", "坐下", "SitDown", "已坐下休息", null)]
    public async Task RoleCommandMovesPosesAndTellsTheActiveCharacter(string name, string label, string pose, string notice, int? seconds)
    {
        ((TestApplication)(object)app).Window.Send(new { type = "ready" });
        WorldDrop furniture = world.Spawn("desktop", new(name, 1), .25, .32);
        Assert.That(world.GetRoleActions(first.Name, world.Drops), Is.Null);
        (_, PosePet pet) = await PetActions();
        Assert.That(Commands().Single().Label, Is.EqualTo(label));
        await UseFurniture();
        Assert.That(pet.Calls, Is.EqualTo(new[] { "move", pose }));
        Assert.That(Progress(furniture)?.Total, Is.EqualTo(seconds));
        Assert.That(Commands().Single().Label, Is.EqualTo("起身"));
        ChatActivity chat = activities.GetChatActivity(first)!;
        TestModel model = (TestModel)chat.ChatBot.LanguageModel!;
        model.Reply = "<!---->";
        await chat.ChatBot.ChatAsync("测试当前状态");
        Assert.That(model.LastInput.Split(notice), Has.Length.EqualTo(2));
        await UseFurniture();
        Assert.That(pet.Calls.Last(), Is.EqualTo("end"));
        Assert.That(Progress(furniture), Is.Null);
        Assert.That(Commands().Single().Label, Is.EqualTo(label));

        List<EntityProfile.Action> Commands() => world.GetRoleActions(first.Name, world.Drops)!.Targets
            .Single(t => t.Id == furniture.Id).Actions;
        Task<string> UseFurniture() => world.PerformRoleActionAsync(first.Name, "desktop", furniture.Id, furniture.Revision, null);
    }

    [Test]
    public async Task StaleMissingOrUnsupportedRoleActionsCannotMoveOrSpend()
    {
        ((TestApplication)(object)app).Window.Send(new { type = "ready" });
        (_, PosePet pet) = await PetActions();
        WorldDrop kiln = world.Spawn("desktop", new("窑炉", 1), .24, .32);
        world.Produce(first.Name, "wood", [], [new("木材", 1), new("煤炭", 1)]);
        Assert.ThrowsAsync<InvalidOperationException>(() => Run("木材"));
        Assert.ThrowsAsync<InvalidOperationException>(() => Run("煤炭"));
        world.Produce(first.Name, "more", [], [new("木材", 11)]);
        world.MoveDrop(kiln, .2, .35);
        Assert.ThrowsAsync<InvalidOperationException>(() => Run("木材"));
        Assert.That(pet.Calls, Is.Empty);
        Assert.That(world.GetCharacter(first.Name).StackCount("木材"), Is.EqualTo(12));
        kiln = Current(kiln);
        await Run("木材");
        Assert.That(pet.Calls, Does.Contain("move"));
        Assert.That(world.GetCharacter(first.Name).StackCount("木材"), Is.Zero);
        Assert.That(Progress(Current(kiln)), Is.Not.Null);

        Task<string> Run(string item) => world.PerformRoleActionAsync(first.Name, "desktop", kiln.Id, kiln.Revision, item);
    }

    [Test]
    public async Task RoleToolsUseTheirOwnMotionsAndTimeTasks()
    {
        ((TestApplication)(object)app).Window.Send(new { type = "ready" });
        (_, PosePet pet) = await PetActions();
        world.Produce(first.Name, "tools", [], [new("水壶", 1), new("斧头", 1)]);
        WorldDrop plant = world.Spawn("desktop", new("种有小麦的花盆", 1), .25, .32);
        WorldDrop tree = world.Spawn("desktop", new("橡树", 1), .71, .32);
        await world.PerformRoleActionAsync(first.Name, "desktop", plant.Id, plant.Revision, "水壶");
        Assert.That(pet.Calls, Does.Contain("WaterPlant"));
        Assert.That(SimulationWorld.Instance.ReadPot(Current(plant)).Water, Is.EqualTo(70));
        world.ChangeNeeds(first.Name, new(0, 0, 0, -100));
        Assert.ThrowsAsync<InvalidOperationException>(() =>
            world.PerformRoleActionAsync(first.Name, "desktop", tree.Id, tree.Revision, "斧头"));
        Assert.That(pet.Calls, Does.Not.Contain("ChopTree"));
        Assert.That(Progress(tree), Is.Null);
        world.ChangeNeeds(first.Name, new(0, 0, 0, 5));
        await world.PerformRoleActionAsync(first.Name, "desktop", tree.Id, tree.Revision, "斧头");
        Assert.That(pet.Calls, Does.Contain("ChopTree"));
        Assert.That(Progress(tree), Is.Not.Null);
        await SimulationWorld.Instance.AdvanceWorkAsync(Environment.TickCount64 + 300000);
        Assert.That(Current(tree).Name, Is.EqualTo("树桩"));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.Zero);
    }
}
