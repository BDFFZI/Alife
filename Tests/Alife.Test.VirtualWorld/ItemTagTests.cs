using Alife.Framework;
using Alife.Function.VirtualWorld;
using Alife.Function.LifeSimulation;
using NUnit.Framework;

namespace Alife.Test.VirtualWorld;

public partial class WorldTests
{
    [Test]
    public async Task RegisteredTagsExpireWithoutRemovingInventory()
    {
        using IDisposable registration = world.RegisterItem("竹椅", "图标", " 家具 ", "座椅", "家具");
        Assert.That(world.GetItemInfo("竹椅").Tags, Is.EqualTo(new[] { "家具", "座椅" }));
        Assert.That(world.FindItems(" 座椅 "), Is.EqualTo(new[] { "竹椅" }));
        Assert.That(world.FindItems("椅"), Is.Empty);
        world.Produce(first.Name, "tag", [], [new("竹椅", 2), new("未分类", 1)]);
        world.Give(first.Name, second.Name, new("竹椅", 1));
        Assert.That(world.MatchesTag("未分类", "家具"), Is.False);
        Assert.That(world.MatchesTag("未分类", ""), Is.True);
        registration.Dispose();
        Assert.That(world.GetItemInfo("竹椅").Tags, Is.Empty);
        await WorldPlatform.Uninitialize();
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
        Assert.That(world.GetCharacter(second.Name).StackCount("竹椅"), Is.EqualTo(1));
        Assert.That(world.GetItemInfo("竹椅").Tags, Is.Empty);
    }

    [Test]
    public async Task TagQueriesUseTheCorrectCatalogInventoryAndScene()
    {
        using IDisposable chair = world.RegisterItem("竹椅", "chair", "家具", "座椅");
        using IDisposable bed = world.RegisterItem("小床", "bed", "家具", "寝具");
        using IDisposable seeds = world.RegisterItem("麦种", "seed", "种子");
        world.Produce(first.Name, "tag", [], [new("竹椅", 2), new("麦种", 1)]);
        world.Spawn("desktop", new("小床", 1), .5, .5);
        world.Spawn("desktop", new("麦种", 1), .2, .1);
        world.Spawn("home:" + first.Name, new("竹椅", 1), .5, .5);
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        ChatActivity activity = (await activities.Activate(first))!;
        TestModel model = (TestModel)activity.ChatBot.LanguageModel!;
        Assert.That(await Query("<CharacterStatus tag='家具'/>"),
            Does.Contain("背包").And.Contain("竹椅 × 2").And.Not.Contain("小床").And.Not.Contain("麦种"));
        Assert.That(await Query("<WorldStatus tag='家具'/>"),
            Does.Contain("场景（共2个实体）").And.Contain("小床").And.Not.Contain("竹椅").And.Not.Contain("麦种"));
        Assert.That(await Query("<FindItems tag='家具'/>"),
            Does.Contain("物品图鉴").And.Contain("小床").And.Contain("竹椅").And.Not.Contain("麦种"));

        foreach (string function in new[] { "WorldStatus", "CharacterStatus", "FindItems" })
            Assert.That(await Query($"<{function} tag='资源'/>"),
                Does.Contain("标签“资源”不存在").And.Contain("可用标签").And.Contain("家具").And.Not.Contain("麦种"), function);
        Assert.That(await Query("<WorldStatus tag='座椅'/>"), Does.Contain("没有匹配物品").And.Not.Contain("竹椅"));
        Assert.That(await Query("<CharacterStatus tag='寝具'/>"), Does.Contain("没有匹配物品").And.Not.Contain("小床"));

        Assert.That(await Query("<CharacterStatus/>"), Does.Contain("竹椅").And.Contain("麦种").And.Not.Contain("小床"));
        Assert.That(await Query("<WorldStatus/>"), Does.Contain("小床").And.Contain("麦种").And.Not.Contain("竹椅"));
        Assert.That(await Query("<FindItems/>"), Does.Contain("座椅").And.Contain("种子"));
        Assert.That(activities.GetChatActivity(world.Shop), Is.Null);

        async Task<string> Query(string xml)
        {
            await Send(activity, xml);
            await Send(activity, "<!---->");
            return model.Last;
        }
    }

    [Test]
    public async Task MotionOnlyPlaysMatchingPetActions()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(TestPet)));
        ChatActivity activity = (await activities.Activate(first))!;
        TestPet pet = activity.Container.Instances.OfType<TestPet>().Single();
        await world.PlayMotionAsync(first.Name, "坐下", "sit");
        Assert.That(pet.Motion, Is.EqualTo("Sit"));
        await world.PlayMotionAsync(first.Name, "起身");
        Assert.That(pet.Motion, Is.EqualTo("Sit"));
        await world.PlayMotionAsync(first.Name, "睡觉");
        Assert.That(pet.Motion, Is.EqualTo("睡觉"));
    }
}
