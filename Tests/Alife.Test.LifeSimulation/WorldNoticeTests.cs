using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using Microsoft.SemanticKernel.ChatCompletion;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public async Task ResumingTheSameBedDoesNotSendAnotherSleepOrLocationNotice()
    {
        (XmlHandlerTable table, _) = await PetActions();
        ChatActivity chat = activities.GetChatActivity(first)!;
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .45, .45);
        await InvokeAction(table, "Sleep", bed);
        chat.Container.Instances.OfType<LifeSimulationService>().Single().CharacterStatus();
        TestModel model = (TestModel)chat.ChatBot.LanguageModel!;
        model.Reply = "<!---->";
        await chat.ChatBot.ChatAsync("检查睡眠");
        Assert.That(model.LastInput, Does.Contain("正在睡觉（床）"));

        chat = await ReopenWithHistory(chat);
        model = (TestModel)chat.ChatBot.LanguageModel!;
        model.Reply = "<!---->";
        await chat.ChatBot.ChatAsync("晚安");
        Assert.That(SimulationWorld.Instance.RestAt(bed)!.Staged, Is.True);
        Assert.That(model.LastInput, Does.Not.Contain("用户看").And.Not.Contain("睡觉").And.Not.Contain("已恢复"));
    }

    [Test]
    public async Task ReloadOnlyReportsChangedWorldFactsInTheRestoredConversation()
    {
        ChatActivity chat = (await activities.Activate(first))!;
        TestModel model = (TestModel)chat.ChatBot.LanguageModel!;
        model.Reply = "<!---->";
        await chat.ChatBot.ChatAsync("第一轮");
        Assert.That(model.LastInput, Does.Contain("虚拟世界已就绪").And.Contain("你在desktop").And.Contain("精力 100"));
        await Reopen("保持不变");
        Assert.That(model.LastInput, Does.Not.Contain("虚拟世界").And.Not.Contain("用户看").And.Not.Contain("空闲"));

        world.ChangeNeeds(first.Name, new(0, 0, 0, -2));
        await Reopen("只有精力变了");
        Assert.That(model.LastInput, Does.Contain("精力 98").And.Not.Contain("饱食").And.Not.Contain("你在").And.Not.Contain("用户看"));
        await Reopen("仍是同一个数值");
        Assert.That(model.LastInput, Does.Not.Contain("虚拟世界").And.Not.Contain("精力"));

        world.SwitchScene("management:forest");
        await Reopen("只有视角变了");
        Assert.That(model.LastInput, Does.Contain("用户看management:forest").And.Contain("跨场景")
            .And.Not.Contain("你在").And.Not.Contain("精力").And.Not.Contain("空闲"));
        await Reopen("继续对话");
        Assert.That(model.LastInput, Does.Not.Contain("用户看").And.Not.Contain("虚拟世界"));

        async Task Reopen(string question)
        {
            chat = await ReopenWithHistory(chat);
            model = (TestModel)chat.ChatBot.LanguageModel!;
            model.Reply = "<!---->";
            await chat.ChatBot.ChatAsync(question);

        }
    }

    async Task<ChatActivity> ReopenWithHistory(ChatActivity chat)
    {
        string[] prior = chat.ChatBot.ChatHistory.Where(m => m.Role == AuthorRole.User).Select(m => m.Content!).ToArray();
        await activities.Deactivate(first);
        activities.ActivatingCreated += Restore;
        try { return (await activities.Activate(first))!; }
        finally { activities.ActivatingCreated -= Restore; }

        void Restore(ChatActivity next) => next.ChatBot.EditChatHistory(thread => {
            foreach (string previous in prior) thread.ChatHistory.AddUserMessage(previous);
        }, "还原已有对话");
    }
}
