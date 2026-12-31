using System;
using System.Collections.Generic;
using System.Linq;

namespace Alife.Function.TableGame.Holdem;

public sealed class HoldemTable : GameTable
{
    public static HoldemTable Instance { get; } = new();

    public string Result => IsPlaying ? result : "";
    public int TurnIndex { get; private set; }
    public int Dealer { get; private set; }
    public int Pot => IsPlaying ? 4 * InitialStack - players.Sum(player => player.Stack) : 0;
    public int ToCall => highestBet - players[TurnIndex].Bet;
    public int Maximum => players[TurnIndex].Bet + players[TurnIndex].Stack;
    public int MinimumRaise => highestBet + lastRaise;
    public string Street => boardCount switch { 0 => "翻牌前", 3 => "翻牌", 4 => "转牌", _ => "河牌" };

    public string? Move(int index, string action)
    {
        lock (TableRooms.Gate)
        {
            if (TurnSeat == null)
                return "当前没有进行中的牌局。";
            if (IsPaused)
                return "对局已暂停，请先继续。";
            if (index != TurnIndex)
                return "还没轮到你。";

            Player player = players[index];
            action = action.Trim();
            switch (action)
            {
                case "弃牌":
                    player.Folded = true;
                    player.Action = "弃牌";
                    break;
                case "过牌":
                    if (ToCall > 0)
                        return $"还需跟注 {ToCall}，不能过牌。";
                    player.Action = "过牌";
                    break;
                case "跟注":
                    if (ToCall == 0)
                        return "无需跟注，可过牌。";
                    player.Pay(highestBet, "跟注");
                    break;
                default:
                    int target;
                    if (action == "全下")
                        target = Maximum;
                    else if (action.StartsWith("加注", StringComparison.Ordinal) == false ||
                             int.TryParse(action.AsSpan(2), out target) == false)
                        return "请选过牌、跟注、加注到指定总额（如 加注 30）、全下或弃牌。";
                    else if (target <= highestBet || target > Maximum || target < MinimumRaise && target != Maximum)
                        return RaiseOptions;

                    if (target > highestBet)
                    {
                        lastRaise = target - highestBet;
                        highestBet = target;
                    }
                    player.Pay(target, "加至");
                    break;
            }
            player.Acted = true;
            Advance();
            Commit();
            return null;
        }
    }

    internal sealed class Player
    {
        public int Stack { get; set; } = InitialStack;
        public int Bet { get; set; }
        public bool Folded { get; set; }
        public bool Acted { get; set; }
        public string Action { get; set; } = "";

        public void Pay(int target, string action)
        {
            Stack -= target - Bet;
            Bet = target;
            Action = Stack == 0 ? $"全下 {Bet}" : $"{action} {Bet}";
        }
    }

    internal const int InitialStack = 1000;
    internal bool Showdown { get; private set; }
    internal IReadOnlyList<Player> Players => players;
    internal Card[] Board => IsPlaying ? deck[8..(8 + boardCount)] : [];

    internal string Position(int index) => Positions[(index - Dealer + 4) % 4];

    internal Card[] VisibleHand(int index, TableSeat? viewer)
    {
        if (IsPlaying == false || players[index].Folded)
            return [];
        if (Result.Length > 0)
            return Showdown ? Hand(index) : [];
        return viewer is { IsHuman: true } && Seats[index] == viewer ? Hand(index) : [];
    }

    protected override TableSeat? ActiveSeat => result.Length == 0 ? Seats[TurnIndex] : null;
    protected override string Rules =>
        "四人无限注德州扑克，单手，每人 1000 虚拟筹码，盲注 5/10。两张底牌和五张公共牌任选最佳五张，平局分池。强牌加注，结合位置、成牌概率和跟注代价决策，勿透露底牌。";
    protected override string StartNotice =>
        $"德州扑克开局，{string.Join("、", Seats.Select((seat, i) => $"{seat.Name}（{Position(i)}）"))}。等收到你的回合提示再行动。";
    protected override string StopNotice => "德州扑克牌局已取消。";

    const int BigBlind = 10;
    static readonly string[] Positions = ["庄家", "小盲", "大盲", "枪口"];
    readonly Player[] players = new Player[4];
    readonly Card[] deck = (from suit in "♠♥♣♦" from rank in Enumerable.Range(2, 13) select new Card(rank, suit)).ToArray();
    int boardCount;
    int highestBet;
    int lastRaise;
    string result = "";

    string RaiseOptions => Maximum == highestBet ? "只能跟注或弃牌。" :
        MinimumRaise >= Maximum ? "加注需全下。" :
        $"加注填写本轮总额 {MinimumRaise} 至 {Maximum}，如 加注 {MinimumRaise}。";

    protected override void OnStart()
    {
        Random.Shared.Shuffle(deck);
        Dealer = Random.Shared.Next(4);
        boardCount = 0;
        highestBet = lastRaise = BigBlind;
        Showdown = false;
        result = "";
        for (int i = 0; i < players.Length; i++)
            players[i] = new();
        players[(Dealer + 1) % 4].Pay(BigBlind / 2, "盲注");
        players[(Dealer + 2) % 4].Pay(BigBlind, "盲注");
        TurnIndex = (Dealer + 3) % 4;
    }

    protected override string DescribeTurn(TableSeat seat)
    {
        int index = IndexOfSeat(seat);
        string state = string.Join("；", Seats.Select((other, i) => players[i].Folded
            ? $"{other.Name} 已弃牌"
            : $"{other.Name}（{Position(i)}）余 {players[i].Stack}，{(players[i].Action.Length == 0 ? "待行动" : players[i].Action)}"));
        string call = ToCall == 0 ? "过牌" : "跟注";
        string raise = Maximum == highestBet ? "" : $"也可全下。{(MinimumRaise < Maximum ? RaiseOptions : "")}";
        return $"【德州扑克·{Street}】轮到你（{seat.Name}），底牌 {string.Join(" ", Hand(index))}，公共牌 {BoardText}，底池 {Pot}。\n" +
               $"{state}。\n需补 {ToCall}，可{call}或弃牌。{raise}只行动一次，格式 <HoldemMove>{call}</HoldemMove>。";
    }

    Card[] Hand(int index) => [deck[index], deck[index + 4]];
    string BoardText => boardCount == 0 ? "暂无" : string.Join(" ", Board);

    void Advance()
    {
        int[] remaining = Enumerable.Range(1, 4).Select(offset => (Dealer + offset) % 4)
            .Where(i => players[i].Folded == false).ToArray();
        if (remaining.Length == 1)
        {
            Player winner = players[remaining[0]];
            int matched = players.Where(player => player.Folded).Max(player => player.Bet);
            winner.Stack += winner.Bet - matched;
            Settle(remaining, "其余玩家弃牌");
            return;
        }

        for (int i = 0; i < 4; i++)
        {
            TurnIndex = (TurnIndex + 1) % 4;
            Player next = players[TurnIndex];
            if (next.Folded == false && (next.Acted == false || next.Bet < highestBet))
                return;
        }

        // 等额开局，每轮跟齐后所有在局玩家余筹相同，全下时直接发完公共牌。
        if (boardCount == 5 || players[remaining[0]].Stack == 0)
        {
            Showdown = true;
            boardCount = 5;
            Dictionary<int, int> scores = remaining.ToDictionary(i => i, i => HoldemHand.Evaluate([.. Hand(i), .. Board]));
            foreach (int i in remaining)
                players[i].Action = HoldemHand.Name(scores[i]);
            int best = scores.Values.Max();
            Settle(remaining.Where(i => scores[i] == best).ToArray(), HoldemHand.Name(best));
            return;
        }

        boardCount = boardCount == 0 ? 3 : boardCount + 1;
        TurnIndex = remaining[0];
        highestBet = 0;
        lastRaise = BigBlind;
        foreach (Player player in players)
        {
            player.Bet = 0;
            player.Acted = false;
            if (player.Folded == false)
                player.Action = "";
        }
    }

    void Settle(int[] winners, string reason)
    {
        int pot = Pot;
        // winners 从庄家左手开始顺排，不能平分的筹码依次发给前面的赢家。
        for (int i = 0; i < winners.Length; i++)
        {
            Player player = players[winners[i]];
            int award = pot / winners.Length + (i < pot % winners.Length ? 1 : 0);
            player.Stack += award;
            player.Action = $"赢得 {award}";
        }
        string names = string.Join("、", winners.Select(i => Seats[i].Name));
        result = $"{reason}，{names}{(winners.Length == 1 ? "赢得" : "平分")}底池 {pot}";
        NotifyAll($"【德州扑克终局】{result}。公共牌 {BoardText}。");
    }
}
