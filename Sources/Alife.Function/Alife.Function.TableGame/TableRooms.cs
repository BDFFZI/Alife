using System;
using System.Collections.Generic;
using System.Linq;
using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame;

sealed class TableRooms(ChatBot bot, XmlFunctionCaller caller)
{
    internal static readonly object Gate = new();

    internal static void Register(TableGameService game, XmlFunctionCaller caller)
    {
        lock (Gate)
        {
            if (Online.TryGetValue(game.ChatBot, out TableRooms? tools) == false)
            {
                tools = new TableRooms(game.ChatBot, caller);
                Online.Add(game.ChatBot, tools);
            }
            tools.games.Add(game);
        }
    }

    internal static void Start(TableGameService game)
    {
        lock (Gate)
        {
            TableRooms tools = Online[game.ChatBot];
            // 同批游戏先全部完成 Awake，再由最后一个模块统一生成工具说明。
            if (tools.games[^1] == game)
                tools.UpdateTools();
        }
    }

    internal static void Unregister(TableGameService game)
    {
        lock (Gate)
        {
            TableRooms tools = Online[game.ChatBot];
            Room? room = Rooms.Find(room => room.Players.Contains(game));
            if (game.Table.TurnSeat != null && game.Table.IndexOfCharacter(game.Character) >= 0)
                game.Table.Stop(game.ChatBot);
            else if (room != null)
                tools.Leave(room);
            tools.games.Remove(game);
            tools.UpdateTools();
            if (tools.games.Count == 0)
                Online.Remove(game.ChatBot);
        }
    }

    internal static bool Reserved(GameTable table, IReadOnlyList<TableSeat> seats)
    {
        return Rooms.Any(room => room.Table == table || room.Players.Any(player => seats.Any(seat => seat.ChatBot == player.ChatBot)));
    }

    internal static void OnManualStart(GameTable table, IReadOnlyList<TableSeat> seats)
    {
        foreach (Room room in Rooms.Where(room => room.Full == false).ToArray())
        {
            if (room.Table == table || seats.Any(seat => seat.ChatBot == room.Players[0].ChatBot))
            {
                room.Close("已改为手动开局");
                continue;
            }
            foreach (TableSeat seat in seats)
            {
                if (seat.ChatBot != null && room.Players.Any(player => player.ChatBot == seat.ChatBot))
                    Online[seat.ChatBot].Leave(room);
            }
        }
    }

    internal static void OnFinished(GameTable table)
    {
        lock (Gate)
            Rooms.RemoveAll(room => room.Table == table && room.Full);
    }

    sealed class Room(string name, TableGameService host)
    {
        public string Name => name;
        public GameTable Table => host.Table;
        public List<TableGameService> Players { get; } = [host];
        public bool Full => Players.Count == host.PlayerCount;
        public string Summary => $"「{name}」{host.GameName} {Players.Count}/{host.PlayerCount}（{string.Join("、", Players.Select(player => player.Character.Name))}）";

        public void Close(string reason)
        {
            Rooms.Remove(this);
            foreach (TableGameService player in Players)
                player.ChatBot.Poke($"[桌游] 「{name}」已解散，{reason}。");
        }
    }

    static readonly Dictionary<ChatBot, TableRooms> Online = new();
    static readonly List<Room> Rooms = [];

    readonly List<TableGameService> games = [];
    XmlHandler? handler;

    bool Busy => Rooms.Any(room => room.Players.Any(player => player.ChatBot == bot))
        || games.Any(game => game.Table.TurnSeat != null && game.Table.IndexOfCharacter(game.Character) >= 0);

    void UpdateTools()
    {
        if (handler != null)
        {
            // 隐式文档入口单独注册，切换游戏时要一并移除，避免继续展开旧的游戏列表。
            XmlHandler trigger = caller.HandlerTable.GetAllHandlers()
                .Single(item => item.Functions.Any(function => function.Name == handler.Name));
            caller.HandlerTable.Unregister(trigger);
            caller.UnregisterHandler(handler);
        }
        if (games.Count == 0)
            return;

        string choices = string.Join("、", games.Select(game => $"{game.GameName}({game.PlayerCount}人)"));
        handler = new XmlHandler(this) {
            Description = $"桌游房间（{choices}），可建房、查房、加入或退出。",
            Explanation = "game 填游戏名，name 填房名。建房自动入座，需自行告知其他角色房名。按房名加入，满员自动开局。房主退出解散等待房。开局后仅参赛者能恢复暂停的对局或结束对局。仅收到通知无需行动时回复 <!---->，不要重复调用。"
        };
        caller.RegisterHandler(handler, DocumentMode.Implicit);
    }

    [XmlFunction(FunctionMode.OneShot)]
    void TableRoomCreate(string game, string name)
    {
        lock (Gate)
        {
            name = name.Trim();
            if (name.Length is < 1 or > 32 || name.Any(character => char.IsControl(character) || character is '<' or '>' or '"' or '\'' or '&'))
            {
                Report("房名须为1至32个字符，不含换行或XML特殊符号。");
                return;
            }
            TableGameService? host = FindGame(game);
            if (host == null)
            {
                Report($"请使用已启用的游戏名：{string.Join("、", games.Select(candidate => candidate.GameName))}。");
                return;
            }
            if (Rooms.Any(room => room.Name == name))
            {
                Report("房名已被使用，请换名或加入已有房间。");
                return;
            }
            if (Busy || host.Table.TurnSeat != null || Rooms.Any(room => room.Table == host.Table))
            {
                Report("你已入座或该游戏已有房间或对局。");
                return;
            }

            Room room = new(name, host);
            Rooms.Add(room);
            Report($"已创建{room.Summary}，请自行通知其他角色按房名加入。");
        }
    }

    [XmlFunction(FunctionMode.OneShot)]
    void TableRoomList()
    {
        lock (Gate)
        {
            string[] waiting = Rooms.Where(room => room.Full == false && games.Any(game => game.Table == room.Table))
                .Select(room => room.Summary).ToArray();
            Report(waiting.Length == 0 ? "暂无等待中的房间。" : string.Join("；", waiting));
        }
    }

    [XmlFunction(FunctionMode.OneShot)]
    void TableRoomJoin(string name)
    {
        lock (Gate)
        {
            Room? room = Rooms.Find(room => room.Name == name.Trim());
            if (room == null || room.Full)
            {
                Report("找不到等待中的同名房间，可能已开局或解散。");
                return;
            }
            TableGameService? player = games.Find(game => game.Table == room.Table);
            if (player == null || Busy)
            {
                Report("你未启用该游戏或已经入座。");
                return;
            }

            room.Players.Add(player);
            if (room.Full == false)
            {
                Report($"已加入{room.Summary}，等待满员。");
                return;
            }
            room.Table.StartRoom(room.Players.Select(member => new TableSeat {
                Name = member.Character.Name, Character = member.Character, ChatBot = member.ChatBot
            }).ToArray(), room.Name);
        }
    }

    [XmlFunction(FunctionMode.OneShot)]
    void TableRoomLeave()
    {
        lock (Gate)
        {
            Room? room = Rooms.Find(room => room.Players.Any(player => player.ChatBot == bot));
            if (room == null || room.Full)
            {
                Report("你没有正在等待的房间。");
                return;
            }
            Leave(room);
        }
    }

    [XmlFunction(FunctionMode.OneShot)]
    void TableRoomResume(string game)
    {
        lock (Gate)
        {
            GameTable? table = FindMatch(game);
            if (table == null)
                return;
            if (table.IsPaused)
                table.Resume();
            else
                Report("对局没有暂停。");
        }
    }

    [XmlFunction(FunctionMode.OneShot)]
    void TableRoomStop(string game)
    {
        lock (Gate)
            FindMatch(game)?.Stop();
    }

    TableGameService? FindGame(string game)
    {
        string title = game.Trim();
        return games.Find(candidate => candidate.GameName == title || candidate.GetType().Name.Equals(title + "Service", StringComparison.OrdinalIgnoreCase));
    }

    GameTable? FindMatch(string game)
    {
        GameTable? table = FindGame(game)?.Table;
        if (table?.TurnSeat != null && table.Seats.Any(seat => seat.ChatBot == bot))
            return table;
        Report("你没有参与该游戏的进行中对局。");
        return null;
    }

    void Leave(Room room)
    {
        if (room.Full)
            room.Table.Stop();
        else if (room.Players[0].ChatBot == bot)
            room.Close("房主退出");
        else
        {
            room.Players.RemoveAll(player => player.ChatBot == bot);
            Report($"已退出「{room.Name}」。");
        }
    }

    void Report(string message)
    {
        bot.Poke($"[桌游] {message}");
    }
}
