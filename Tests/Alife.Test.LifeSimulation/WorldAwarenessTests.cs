using System.Collections.Concurrent;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public async Task SilentReplyPreservesTheStartupNoticeAndOrdinaryUserMessages()
    {
        ChatActivity chat = (await activities.Activate(first))!;
        TestModel model = (TestModel)chat.ChatBot.LanguageModel!;
        model.Reply = "<!---->";
        await chat.ChatBot.ChatAsync("先不用回复");
        string initial = model.LastInput;
        Assert.That(initial, Does.Contain("虚拟世界已就绪").And.Contain("先不用回复"));
        model.Reply = "<!-- 暂时不说话 -->";
        await chat.ChatBot.ChatAsync("我在看桌面");
        string[] history = chat.ChatBot.ChatHistory.Select(m => m.Content ?? "").ToArray();
        Assert.That(history.TakeLast(4), Is.EqualTo(new[] { initial, "<!---->", model.LastInput, "<!-- 暂时不说话 -->" }));
    }

    [Test]
    public async Task SceneSwitchAppendsOnlyTheLatestPresenceToTheNextUserTurn()
    {
        string home = "home:" + first.Name;
        await world.NavigateAsync(first.Name, home, .4, .6);
        world.ChangeNeeds(first.Name, new(-32, -23, -34, -45));
        ConcurrentQueue<string> inputs = [];
        activities.ActivatingCreated += Record;
        await PetActions();
        activities.ActivatingCreated -= Record;
        ChatActivity chat = activities.GetChatActivity(first)!;
        TestModel model = (TestModel)chat.ChatBot.LanguageModel!;
        await WaitFor(() => model.LastInput.Contains("虚拟世界已就绪"));
        Assert.That(model.LastInput, Does.Contain("空闲").And.Contain("饱食 68").And.Contain("水分 77")
            .And.Contain("清洁 66").And.Contain("精力 55").And.Not.Contain("背包"));
        Assert.That(model.LastInput, Does.Contain($"你在{home}，用户看desktop").And.Contain("桌宠不可见"));
        string?[] prefix = chat.ChatBot.ChatHistory.Select(m => m.Content).ToArray();
        world.SwitchScene("management:forest");
        world.SwitchScene(home);
        await Task.Delay(780);
        Assert.That(inputs, Has.Count.EqualTo(1));
        model.Reply = "<!---->";
        chat.ChatBot.Poke("后台进度");
        await WaitFor(() => model.LastInput.Contains("后台进度"));
        Assert.That(model.LastInput, Does.Not.Contain("用户看"));
        model.Reply = "<!---->";
        ChatMessageStatistics messages = new(activities, storage);
        ChatMessage question = new() { Content = "你人呢？", IsUser = true };
        Assert.That(messages.SendMessage(first.Name, question.Content, question), Is.True);
        await WaitFor(() => model.LastInput.Contains("你人呢？") && chat.ChatBot.IsChatOccupied == false);
        Assert.That(messages.GetMessages(first.Name).Single(m => m.IsUser).Content, Is.EqualTo("你人呢？"));
        Assert.That(model.LastInput, Does.Contain($"你人呢？\n[虚拟世界]用户看{home}").And.Contain("桌宠可显示")
            .And.Not.Contain("你在").And.Not.Contain("management:forest"));
        model.Reply = "<!---->";
        await chat.ChatBot.ChatAsync("普通对话");
        Assert.That(model.LastInput, Does.Not.Contain("用户看").And.Not.Contain("桌宠可显示"));
        Assert.That(chat.ChatBot.ChatHistory.Take(prefix.Length).Select(m => m.Content), Is.EqualTo(prefix));
        await Ask();
        Assert.That(model.LastInput, Does.Contain($"你在{home}，用户看{home}").And.Contain("桌宠可显示")
            .And.Not.Contain("用户看management:forest").And.Not.Contain("用户看desktop"));
        world.SwitchScene("desktop");
        model.Reply = "<!---->";
        chat.ChatBot.Poke("新的进度");
        await chat.ChatBot.ChatAsync("怎么看不到你");
        Assert.That(model.LastInput, Does.Contain("怎么看不到你").And.Contain("新的进度")
            .And.Contain("[虚拟世界]用户看desktop").And.Contain("桌宠不可见，仍可聊天").And.Not.Contain("你在"));
        await Ask();
        Assert.That(model.LastInput, Does.Contain("用户看desktop").And.Contain("仍可聊天"));
        Assert.That(world.GetCharacter(first.Name).WorldId, Is.EqualTo(home));
        Assert.That(inputs, Has.Count.EqualTo(7));

        void Record(ChatActivity activity)
        {
            activity.ChatBot.ChatSent += inputs.Enqueue;
            activity.Container.Instances.OfType<TestModel>().Single().Reply = "<!---->";
        }

        async Task Ask()
        {
            chat.Container.Instances.OfType<LifeSimulationService>().Single().WorldStatus();
            model.Reply = "<!---->";
            await chat.ChatBot.ChatAsync("能看见你吗？");
            Assert.That(model.LastInput, Does.Not.Contain("虚拟世界已就绪"));
        }
    }

    [Test]
    public async Task SceneChangesReportOnlyDifferencesFromTheLastNotice()
    {
        await PetActions();
        ChatActivity chat = activities.GetChatActivity(first)!;
        await SendPresenceTurn(chat, "开始");
        world.SwitchScene("management:forest");
        Assert.That(await SendPresenceTurn(chat, "你人呢？"), Does.Contain("[虚拟世界]用户看management:forest")
            .And.Contain("桌宠不可见").And.Not.Contain("你在"));
        world.SwitchScene("desktop");
        world.SwitchScene("management:forest");
        Assert.That(await SendPresenceTurn(chat, "回来了"), Does.Not.Contain("[虚拟世界]").And.Not.Contain("用户看"));
        world.SwitchScene("management:mine");
        Assert.That(await SendPresenceTurn(chat, "现在呢？"), Does.Contain("[虚拟世界]用户看management:mine")
            .And.Not.Contain("你在").And.Not.Contain("桌宠").And.Not.Contain("仍可聊天"));
    }

    [Test]
    public async Task CharacterStatusAndWorldTravelReportFullPresenceOnlyOnce()
    {
        await PetActions();
        ChatActivity chat = activities.GetChatActivity(first)!;
        LifeSimulationService service = chat.Container.Instances.OfType<LifeSimulationService>().Single();
        await SendPresenceTurn(chat, "开始");
        world.SwitchScene("management:forest");
        service.CharacterStatus();
        Assert.That(await SendPresenceTurn(chat, "检查状态"), Does.Contain("你在desktop，用户看management:forest")
            .And.Contain("桌宠不可见").And.Contain("精力 100").And.Contain("背包").And.Not.Contain("[虚拟世界]"));
        Assert.That(await SendPresenceTurn(chat, "知道了"), Does.Not.Contain("用户看").And.Not.Contain("[虚拟世界]"));
        world.SwitchScene("management:mine");
        await service.WorldTravel("management:mine");
        Assert.That(await SendPresenceTurn(chat, "到了吗？"), Does.Contain("你在management:mine，用户看management:mine")
            .And.Contain("桌宠可显示").And.Not.Contain("[虚拟世界]"));
        Assert.That(await SendPresenceTurn(chat, "看到了"), Does.Not.Contain("用户看").And.Not.Contain("[虚拟世界]"));
    }

    [Test]
    public async Task BackgroundWorldStatusOnlyUpdatesTheRequestingCharacter()
    {
        second.Modules.Add(ModuleSystem.GetModuleId(typeof(TestModel)));
        second.Modules.Add(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        await characters.SaveCharacter(second);
        ChatActivity one = (await activities.Activate(first))!;
        ChatActivity two = (await activities.Activate(second))!;
        try
        {
            await SendPresenceTurn(one, "开始");
            await SendPresenceTurn(two, "开始");
            string home = "home:" + first.Name;
            world.SwitchScene(home);
            TestModel model = (TestModel)one.ChatBot.LanguageModel!;
            model.Reply = "<!---->";
            one.Container.Instances.OfType<LifeSimulationService>().Single().WorldStatus();
            await WaitFor(() => model.LastInput.Contains($"用户看{home}") && one.ChatBot.IsChatOccupied == false);
            Assert.That(model.LastInput, Does.Contain($"你在desktop，用户看{home}").And.Contain("跨场景，无活动桌宠")
                .And.Contain("编号 物品").And.Not.Contain("[虚拟世界]"));
            Assert.That(await SendPresenceTurn(one, "你人呢？"), Does.Not.Contain("用户看").And.Not.Contain("[虚拟世界]"));
            string turn = await SendPresenceTurn(two, "你人呢？");
            Assert.That(turn.Split($"[虚拟世界]用户看{home}"), Has.Length.EqualTo(2));
            Assert.That(turn, Does.Not.Contain("你在"));
            world.SwitchScene(home);
            foreach (ChatActivity chat in new[] { one, two })
                Assert.That(await SendPresenceTurn(chat, "明白了"), Does.Not.Contain("用户看"));
        }
        finally
        {
            await activities.Deactivate(second);
        }
    }

    [TestCase("床", "Sleep", "睡觉", null)]
    [TestCase("沙发", "SitDown", "休息", null)]
    [TestCase("橡树", "ChopTree", "砍伐", "离开会暂停")]
    [TestCase("鱼塘", "StartFishing", "垂钓", "还需")]
    public async Task WorldAwarenessReportsTheRecoveredActionWithoutNewCommands(string name, string function, string action, string? timing)
    {
        world.ChangeNeeds(first.Name, new(0, 0, 0, -30));
        world.Produce(first.Name, "kit", [], [new("斧头", 1), new("鱼竿", 1), new("鱼饵", 1)]);
        WorldDrop target = world.Spawn("desktop", new(name, 1), .45, .45);
        (XmlHandlerTable table, _) = await PetActions();
        await InvokeAction(table, function, target);
        if (timing != null) await SimulationWorld.Instance.AssistAsync(target, Progress(target)!.Ticket);
        int energy = world.GetCharacter(first.Name).Needs.Energy;
        await RestartFromLiveSnapshot();
        world.SwitchScene("management:forest");
        ChatActivity chat = (await activities.Activate(first))!;
        TestModel model = (TestModel)chat.ChatBot.LanguageModel!;
        model.Reply = "<!---->";
        await WaitFor(() => model.LastInput.Contains("虚拟世界已就绪"));
        Assert.That(model.LastInput, Does.Contain("你在desktop，用户看management:forest").And.Contain("已恢复")
            .And.Contain($"精力 {energy}").And.Not.Contain("空闲"));
        CheckActivity();
        Assert.That(Progress(target) != null, Is.EqualTo(timing != null));
        chat.Container.Instances.OfType<LifeSimulationService>().Single().CharacterStatus();
        model.Reply = "<!---->";
        await chat.ChatBot.ChatAsync("检查状态");
        Assert.That(model.LastInput, Does.Not.Contain("已恢复"));
        CheckActivity();
        if (timing == null) Assert.That(SimulationWorld.Instance.RestAt(target)!.Actor, Is.EqualTo(first.Name));

        void CheckActivity()
        {
            Assert.That(model.LastInput, Does.Contain("桌宠不可见").And.Contain(timing ?? "GetUp"));
            Assert.That(model.LastInput.Contains("还需"), Is.EqualTo(timing != null));
            if (timing == null) Assert.That(model.LastInput, Does.Contain($"正在{action}（{name}）"));
            else Assert.That(model.LastInput, Does.Contain("正在" + action).And.Contain(name));
        }
    }

    static async Task<string> SendPresenceTurn(ChatActivity chat, string message)
    {
        TestModel model = (TestModel)chat.ChatBot.LanguageModel!;
        model.Reply = "<!---->";
        await chat.ChatBot.ChatAsync(message);
        Assert.That(model.LastInput, Does.Contain(message));
        return model.LastInput;
    }
}
