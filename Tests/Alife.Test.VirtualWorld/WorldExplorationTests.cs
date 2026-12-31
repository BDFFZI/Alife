using Alife.Framework;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.VirtualWorld;

public partial class WorldTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task TravelAndStatusReportActorAndViewerWorlds(bool withPet)
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        if (withPet) first.Modules.Add(ModuleSystem.GetModuleId(typeof(TestPet)));
        ChatActivity activity = (await activities.Activate(first))!;
        TestModel model = (TestModel)activity.ChatBot.LanguageModel!;
        TestPet? pet = activity.Container.Instances.OfType<TestPet>().SingleOrDefault();
        string home = "home:" + first.Name;
        WorldDrop chair = world.Spawn(home, new("竹椅", 1), .2, .3);
        world.Spawn(WorldPlatform.Desktop, new("茶杯", 1), .5, .5);

        await Check($"<WorldTravel worldId='{home}'/>", home, WorldPlatform.Desktop);
        Assert.That(model.SystemPrompt, Does.Contain("不切换用户视角").And.Contain("仅与用户同世界时可见").And.Contain("不影响聊天"));
        await Check("<WorldStatus/>", home, WorldPlatform.Desktop);
        Assert.That(model.Last, Does.Contain(WorldPlatform.ShortId(chair.Id) + " 竹椅").And.Not.Contain("茶杯"));

        world.SwitchScene(home);
        await Check("<WorldStatus/>", home, home);
        world.SwitchScene(WorldPlatform.Desktop);
        await Check("<WorldTravel worldId='desktop'/>", WorldPlatform.Desktop, WorldPlatform.Desktop);

        async Task Check(string xml, string actor, string viewer)
        {
            await Send(activity, xml);
            await Send(activity, "<!---->");
            Assert.That(world.GetCharacter(first.Name).WorldId, Is.EqualTo(actor));
            Assert.That(world.Scene, Is.EqualTo(viewer));
            Assert.That(model.Last.Split($"你在{actor}，用户看{viewer}"), Has.Length.EqualTo(2));
            if (withPet)
            {
                Assert.That(pet!.Visible, Is.EqualTo(actor == viewer));
                Assert.That(model.Last, Does.Contain(pet.Visible ? "桌宠可显示" : "桌宠不可见，仍可聊天"));
            }
            else Assert.That(model.Last, Does.Contain(actor == viewer ? "同场景，无活动桌宠" : "跨场景，无活动桌宠"));
        }
    }
}
