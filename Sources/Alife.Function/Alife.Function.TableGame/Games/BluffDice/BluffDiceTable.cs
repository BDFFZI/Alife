using System;
using System.Collections.Generic;
using System.Linq;

namespace Alife.Function.TableGame.BluffDice;

public sealed class BluffDiceTable : GameTable
{
    public sealed record Bid(string Player, int Count, int Face)
    {
        public override string ToString() => $"{Player} 叫了 {Count} 个 {Face} 点";
    }

    public static BluffDiceTable Instance { get; } = new();

    public string Result => IsPlaying ? result : "";
    public IReadOnlyList<Bid> History => IsPlaying ? history : [];
    public Bid? LastBid => History.Count == 0 ? null : History[^1];
    public (int Count, int Face) MinimumBid => LastBid switch
    {
        null => (1, 1),
        { Face: 6 } bid => (bid.Count + 1, 1),
        Bid bid => (bid.Count, bid.Face + 1)
    };

    internal IReadOnlyList<int> VisibleDice(int index, TableSeat? viewer)
    {
        if (IsPlaying && (Result.Length > 0 || Seats[index].IsHuman && Seats[index] == viewer))
            return dice[index];
        return [];
    }

    public string? Raise(int index, int count, int face)
    {
        lock (TableRooms.Gate)
        {
            if (CheckTurn(index) is string error)
                return error;
            if (count is < 1 or > 15 || face is < 1 or > 6)
                return "个数须为 1 至 15，点数须为 1 至 6。";
            if ((count, face).CompareTo(MinimumBid) < 0)
                return MinimumBid.Count > 15 ? "已叫到最大，只能质疑。" : $"至少要叫 {MinimumBid.Count} 个 {MinimumBid.Face} 点。";

            history.Add(new Bid(Seats[index].Name, count, face));
            turn = (turn + 1) % Seats.Count;
            Commit();
            return null;
        }
    }

    public string? Challenge(int index)
    {
        lock (TableRooms.Gate)
        {
            if (CheckTurn(index) is string error)
                return error;
            if (LastBid is not Bid bid)
                return "还没有人叫点，不能质疑。";

            int actual = dice.Sum(hand => hand.Count(face => face == bid.Face));
            string challenger = Seats[index].Name;
            string winner = actual >= bid.Count ? bid.Player : challenger;
            result = $"{challenger} 质疑，{bid}，实际有 {actual} 个，{winner} 获胜！";
            string hands = string.Join("；", Seats.Select((seat, i) => $"{seat.Name} [{string.Join(" ", dice[i])}]"));
            NotifyAll($"【吹牛骰终局】{hands}。{Result}");
            Commit();
            return null;
        }
    }

    protected override TableSeat? ActiveSeat => result.Length == 0 ? Seats[turn] : null;
    protected override string StartNotice =>
        $"吹牛骰开局，座次为 {string.Join("、", Seats.Select(seat => seat.Name))}，随机由 {Seats[turn].Name} 先叫。请等轮到你的提示再行动。";
    protected override string StopNotice => "吹牛骰对局已取消。";
    protected override string Rules => """
        【吹牛骰】三人各五骰，1 只算 1。叫点表示全桌至少有这么多个该点数。依座次加叫，个数增加可换任意点数，个数不变必须增大点数。
        质疑上家即开骰，够数上家赢，不够你赢，单局结束。另十骰每个点数平均约有 1.67 个，结合手中同点数和叫点历史判断，可虚张声势，不泄露手骰。
        """;

    readonly int[][] dice = [new int[5], new int[5], new int[5]];
    readonly List<Bid> history = [];
    int turn;
    string result = "";

    protected override void OnStart()
    {
        history.Clear();
        result = "";
        turn = Random.Shared.Next(Seats.Count);
        foreach (int[] hand in dice)
        {
            for (int i = 0; i < hand.Length; i++)
                hand[i] = Random.Shared.Next(1, 7);
        }
    }

    protected override string DescribeTurn(TableSeat seat)
    {
        string hand = string.Join(" ", dice[IndexOfSeat(seat)]);
        string prompt = $"【吹牛骰】轮到你（{seat.Name}），你的骰子 [{hand}]。";
        if (LastBid == null)
            return prompt + "请先叫，个数 1 至 15，点数 1 至 6，例如 <BluffBid count=\"3\" face=\"4\"/>。";

        prompt += $"\n依次叫点（末位为上家）{string.Join("；", History)}。";
        (int count, int face) = MinimumBid;
        if (count > 15)
            return prompt + "只能质疑 <BluffChallenge/>。";
        return prompt + $"只行动一次，加叫至少 {count} 个 {face} 点，如 <BluffBid count=\"{count}\" face=\"{face}\"/>，或质疑 <BluffChallenge/>。";
    }

    string? CheckTurn(int index)
    {
        if (TurnSeat == null)
            return "当前没有进行中的吹牛骰对局。";
        if (index < 0 || index >= Seats.Count)
            return "你未入座。";
        if (index != turn)
            return "还没轮到你。";
        return null;
    }
}
