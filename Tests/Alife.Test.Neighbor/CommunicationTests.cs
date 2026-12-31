using Alife.Foundation;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.MessageFilter;
using Alife.Function.Neighbor;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel.Agents;
using NUnit.Framework;

namespace Alife.Test.Neighbor;

[NonParallelizable]
public class CommunicationTests
{
    [Module("通讯测试模型", "使用指定的离线回复")]
    public sealed class Model : ILanguageModel
    {
        public string Reply { get; set; } = "";
        public string Input { get; private set; } = "";
        public string Prompt { get; private set; } = "";

        public Task<ChatResult> ChatStreamingAsync(ChatHistoryAgentThread thread, Action<string>? textReceived = null,
            Action<string>? thinkReceived = null, CancellationToken cancellationToken = default)
        {
            Input = thread.ChatHistory.Last().Content!;
            Prompt = string.Join("\n", thread.ChatHistory
                .Where(m => m.Role == Microsoft.SemanticKernel.ChatCompletion.AuthorRole.System).Select(m => m.Content));
            textReceived?.Invoke(Reply);
            thread.ChatHistory.AddAssistantMessage(Reply);
            return Task.FromResult(new ChatResult { AIMessage = Reply, AIThinking = "" });
        }
    }

    [Test]
    public async Task StandaloneModuleRegistersNeighborToolsAndRoutesMessages()
    {
        const string module = "Alife.Function.Neighbor.NeighborService";
        Type service = typeof(NeighborService);
        Assert.That(service.Assembly.GetName().Name, Is.EqualTo("Alife.Function.Neighbor"));
        Assert.That(ModuleSystem.GetModuleId(service), Is.EqualTo(module));
        Assert.That(service.Assembly.GetReferencedAssemblies().Select(a => a.Name), Does.Not.Contain("Alife.Function.VirtualWorld"));
        Paths paths = new(Path.Combine(TestContext.CurrentContext.WorkDirectory, "Chat-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(paths.TempFolderPath);
        await using ServiceProvider provider = new ServiceCollection().AddSingleton<IAlifeFoundation>(paths).BuildServiceProvider();
        provider.InitAlifeFoundation();
        _ = typeof(XmlFunctionCaller).Assembly.GetTypes();
        _ = typeof(MessageFilterService).Assembly.GetTypes();
        StorageSystem storage = new();
        storage.SetObject("Configuration/" + module, new { AdminName = "旧管理员", Announcement = "旧公告", CallMessageAddition = "旧提醒" });
        GroupChatLog.Initialize(storage);
        Assert.That(GroupChatLog.MessagePrefix, Is.EqualTo("[来自用户的广播消息]"));
        Assert.That(new ConfigurationSystem(storage).CanConfiguration(service), Is.False);
        CharacterSystem characters = new(storage);
        ChatActivitySystem activities = new(storage, new(storage), characters, new(storage), provider);
        Character first = characters.CreateCharacter("橙");
        Character second = characters.CreateCharacter("青");
        foreach (Character person in new[] { first, second })
        {
            person.Modules = [ModuleSystem.GetModuleId(typeof(Model)), module];
            await characters.SaveCharacter(person);
        }
        ChatActivity sender = (await activities.Activate(first))!;
        ChatActivity receiver = (await activities.Activate(second))!;
        try
        {
            Assert.That(NeighborService.GetReceivers(activities), Is.EquivalentTo(new[] { first, second }));
            XmlFunctionCaller caller = sender.Container.Instances.OfType<XmlFunctionCaller>().Single();
            Assert.That(caller.HandlerTable.GetAllHandlers().SelectMany(h => h.Functions).Select(f => f.Name),
                Is.EquivalentTo(new[] { "Call", "Broadcast" }));
            Model recipient = (Model)receiver.ChatBot.LanguageModel!;
            await Send($"<Call target='{second.Name}'>私聊测试</Call>");
            await receiver.ChatBot.ChatAsync("继续");
            Assert.That(recipient.Prompt, Does.Contain(first.Name).And.Not.Contain("管理员").And.Not.Contain("公告")
                .And.Not.Contain("骗子").And.Not.Contain("反复互相回复"));
            Assert.That(recipient.Prompt, Does.Contain("联系同一 Alife 框架中的其他角色")
                .And.Contain("## 当前邻居").And.Contain($"- {first.Name}：{first.Description}").And.Not.Contain("## 其他角色"));
            Assert.That(System.Text.RegularExpressions.Regex.Matches(recipient.Prompt, @"<Call\b"), Has.Count.EqualTo(1));
            Assert.That(System.Text.RegularExpressions.Regex.Matches(recipient.Prompt, @"<Broadcast\b"), Has.Count.EqualTo(1));
            Assert.That(recipient.Input, Does.Contain("[来自橙的私聊]私聊测试").And.Not.Contain("旧提醒")
                .And.Not.Contain("骗子").And.Not.Contain("回复对方"));
            Assert.That(GroupChatLog.GetAll(), Is.Empty);
            await Send("<Broadcast>大家好</Broadcast>");
            Assert.That(GroupChatLog.GetAll().Single().Sender, Is.EqualTo(first.Name));
            Assert.That(() => recipient.Input, Does.Contain("大家好").After(4000, 25));
            Assert.That(recipient.Input, Does.Contain("[来自橙的广播消息]大家好").And.Not.Contain("建议用"));
            first.Modules.Remove(module);
            await characters.SaveCharacter(first);
            Assert.That(NeighborService.GetReceivers(activities), Is.EqualTo(new[] { second }));
            NeighborService.SendFromUser("收到", activities);
            Assert.That(() => recipient.Input, Does.Contain("[来自用户的广播消息]收到").After(4000, 25));
            Assert.That(recipient.Input, Does.Not.Contain("管理员").And.Not.Contain("建议用"));
            Assert.That(GroupChatLog.GetAll().Last().FromUser, Is.True);
            Assert.That(GroupChatLog.GetAll().Last().Content, Is.EqualTo("收到"));
            GroupChatLog.MessagePrefix = "[来自联络站的广播消息]";
            Assert.That(storage.GetObject<string>("Neighbor/GroupMessagePrefix"), Is.EqualTo(GroupChatLog.MessagePrefix));
            await activities.Deactivate(second);
            Assert.Throws<InvalidOperationException>(() => NeighborService.SendFromUser("无人接收", activities));
        }
        finally
        {
            await activities.Deactivate(first);
            await activities.Deactivate(second);
            GroupChatLog.Clear();
        }

        async Task Send(string xml)
        {
            Model model = (Model)sender.ChatBot.LanguageModel!;
            model.Reply = xml;
            ChatResult result = await sender.ChatBot.ChatAsync("发送");
            model.Reply = "";
            Assert.That(result.Exception, Is.Null);
        }
    }

    sealed class Paths(string root) : IAlifeFoundation
    {
        public string AppVersion => "5.8.4";
        public string StorageFolderPath => Path.Combine(root, "Storage");
        public string RuntimeFolderPath => Path.Combine(root, "Runtime");
        public string TempFolderPath => Path.Combine(root, "Temp");
    }
}
