using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.Auditory;
using Alife.Function.FunctionCaller;

namespace Alife.Function.Neighbor;

[Module("邻里通讯",
    "通过私聊或群聊广播联系同一 Alife 框架中的其他角色。",
    defaultCategory: "Alife 官方/基础能力")]
public class NeighborService(
    XmlFunctionCaller functionService,
    CharacterSystem characterSystem,
    ChatActivitySystem chatActivitySystem,
    Interactor<NeighborService> interactor) : ChatBehaviour
{
    public static IAuditoryModel? ResolveVoiceModel(ChatActivitySystem chatActivitySystem)
    {
        return chatActivitySystem.GetAllChatActivities()
            .SelectMany(activity => activity.Container.Instances)
            .OfType<IAuditoryModel>()
            .FirstOrDefault();
    }

    public static void BroadcastMessage(string message, Character[] targets, ChatActivitySystem chatActivitySystem)
    {
        message = message.Trim();

        GroupChatLog.RecordBroadcast(message);

        lock (BroadcastMailbox)
        {
            foreach (Character character in targets)
            {
                BroadcastSlot? broadcastSlot = BroadcastMailbox.Find(slot => slot.Character == character);
                if (broadcastSlot != null)
                    broadcastSlot.Message += "\n" + message;
                else
                    BroadcastMailbox.Add(new BroadcastSlot() { Character = character, Message = message });
            }
        }

        if (broadcaster.IsCompleted)
        {
            //启动新的播音员
            broadcaster = Task.Run(async () => {
                while (true)
                {
                    lock (BroadcastMailbox)
                    {
                        if (BroadcastMailbox.Count == 0)
                            return; //排空后退出
                    }

                    (ChatBot chatBot, string msg)? target = null;
                    lock (BroadcastMailbox)
                    {
                        //移除不在线的角色
                        for (int i = 0; i < BroadcastMailbox.Count; i++)
                        {
                            BroadcastSlot slot = BroadcastMailbox[i];
                            ChatActivity? chatActivity = chatActivitySystem.GetChatActivity(slot.Character);
                            if (chatActivity == null)
                            {
                                BroadcastMailbox.RemoveAt(i);
                                i--;
                                continue;
                            }

                            if (chatActivity.ChatBot.IsChatOccupied)
                                continue;

                            target = (chatActivity.ChatBot, slot.Message);
                            BroadcastMailbox.Remove(slot);
                            break;
                        }
                    }

                    if (target == null)
                    {
                        await Task.Delay(1000);
                        continue; //等1秒空闲后再试
                    }

                    try
                    {
                        await target.Value.chatBot.ChatAsync(target.Value.msg);
                    }
                    catch (Exception e)
                    {
                        AlifeLog.LogError(e);
                    }
                }
            });
        }
    }

    public static void SendFromUser(string content, ChatActivitySystem chatActivitySystem)
    {
        content = content.Trim();
        if (content.Length == 0)
            return;

        Character[] targets = GetReceivers(chatActivitySystem);
        if (targets.Length == 0)
            throw new InvalidOperationException("当前没有其他在线角色接收群发消息");

        string fullText = GroupChatLog.MessagePrefix + content;
        GroupChatLog.ExpectOwnMessage(fullText, content);
        BroadcastMessage(fullText, targets, chatActivitySystem);
    }

    public static Character[] GetReceivers(ChatActivitySystem chatActivitySystem)
    {
        return chatActivitySystem.GetAllChatActivities()
            .Select(activity => activity.Character)
            .Where(character => character.Modules.Contains(ModuleSystem.GetModuleId(typeof(NeighborService))))
            .ToArray();
    }

    [XmlFunction(FunctionMode.Content)]
    [Description("与指定角色对话。")]
    public void Call(XmlExecutorContext context, string target)
    {
        if (context.CallMode != CallMode.Closing) return;
        IEnumerable<Character> people = Contacts();
        Character recipient = people.FirstOrDefault(c => c.Name == target)
            ?? people.FirstOrDefault(c => c.Name.Equals(target, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"找不到名为'{target}'的角色。");
        if (recipient == Character) throw new InvalidOperationException("不能给自己发消息。");
        ChatActivity? activity = chatActivitySystem.GetChatActivity(recipient);
        if (activity == null)
            interactor.Poke($"对方 '{recipient.Name}' 暂不在");
        else
            activity.ChatBot.Poke($"[来自{Character.Name}的私聊]{context.FullContent.Trim()}");
    }

    [XmlFunction(FunctionMode.Content)]
    [Description("向世界群聊发送广播消息。")]
    public void Broadcast(XmlExecutorContext context)
    {
        if (context.CallMode != CallMode.Closing) return;
        Character[] targets = GetReceivers(chatActivitySystem).Where(c => c != Character).ToArray();
        BroadcastMessage($"[来自{Character.Name}的广播消息]{context.FullContent}", targets, chatActivitySystem);
    }

    class BroadcastSlot
    {
        public required Character Character { get; init; }
        public required string Message { get; set; }
    }

    static readonly List<BroadcastSlot> BroadcastMailbox = new();
    static Task broadcaster = Task.CompletedTask;

    XmlHandler xmlHandler = null!;

    protected override Task OnAwake()
    {
        xmlHandler = new(this);
        functionService.RegisterHandlerWithoutDocument(xmlHandler, DestroyCancellationToken);
        functionService.AddPlainAreas(nameof(Call));
        characterSystem.CharacterListChanged += UpdatePrompt;
        UpdatePrompt();
        return Task.CompletedTask;
    }

    protected override Task OnDestroy()
    {
        characterSystem.CharacterListChanged -= UpdatePrompt;
        return Task.CompletedTask;
    }

    IEnumerable<Character> Contacts() => characterSystem.GetAllCharacters().Where(c => c.Owner == null);

    void UpdatePrompt()
    {
        IEnumerable<string> contacts = Contacts().Where(c => c != Character).Select(c =>
            string.IsNullOrWhiteSpace(c.Description) ? $"- {c.Name}" : $"- {c.Name}：{c.Description}");
        interactor.Prompt($"""
            你可以通过邻里通讯联系同一 Alife 框架中的其他角色。

            ## 当前邻居
            {string.Join("\n", contacts.DefaultIfEmpty("（暂无邻居）"))}

            {xmlHandler.FunctionDocument()}
            """);
    }
}
