using System;
using System.Linq;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame;

[Module("桌游中心", "与用户或其他角色一起玩棋类、牌类等桌游，支持创建和加入房间。", defaultCategory: "Alife 官方/创意娱乐")]
public sealed class TableGameService(XmlFunctionCaller caller, ChatActivitySystem activities) : ChatBehaviour
{
    internal static bool IsEnabled(ChatActivity activity) =>
        activity.ChatBot.LanguageModel != null && activity.Container.Instances.OfType<TableGameService>().Any();

    internal ChatActivitySystem Activities => activities;

    static readonly Type[] ActionTypes = typeof(TableGameService).Assembly.GetTypes()
        .Where(type => type.IsAbstract == false && type.IsSubclassOf(typeof(TableGameActions)))
        .OrderBy(type => type.FullName, StringComparer.Ordinal)
        .ToArray();

    TableRooms rooms = null!;
    XmlHandler roomHandler = null!;

    protected override Task OnAwake()
    {
        TableGameActions[] games = ActionTypes.Select(type => (TableGameActions)Activator.CreateInstance(type, this)!).ToArray();
        XmlHandler actions = new(nameof(TableGameService));
        foreach (TableGameActions game in games)
            actions.Functions.AddRange(new XmlHandler(game).Functions);
        caller.RegisterHandlerWithoutDocument(actions, DestroyCancellationToken);

        rooms = new TableRooms(this, games);
        roomHandler = rooms.CreateHandler();
        caller.RegisterHandler(roomHandler, DocumentMode.Implicit);
        return Task.CompletedTask;
    }

    protected override Task OnDestroy()
    {
        rooms.Disconnect();
        // 隐式文档的展开入口由 FunctionCaller 单独注册。
        caller.HandlerTable.Unregister(caller.HandlerTable.GetHandlersOfFunction(roomHandler.Name)!.Single());
        caller.UnregisterHandler(roomHandler);
        return Task.CompletedTask;
    }
}

public abstract class TableGameActions(TableGameService center, GameTable table, int playerCount, string gameName)
{
    internal GameTable Table => table;
    internal int PlayerCount => playerCount;
    internal string GameName => gameName;

    protected Character Character => center.Character;
    protected ChatBot ChatBot => center.ChatBot;

    protected ChatActivity? FindOpponent(string name) => center.Activities.GetAllChatActivities()
        .FirstOrDefault(activity => activity.Character.Name == name && TableGameService.IsEnabled(activity));
}
