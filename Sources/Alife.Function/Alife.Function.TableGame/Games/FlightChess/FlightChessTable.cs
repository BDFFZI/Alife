using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Alife.Function.TableGame.FlightChess;

public sealed class FlightChessTable : GameTable
{
    public const int Finish = 56;
    public static FlightChessTable Instance { get; } = new();

    // -1 在机库，0 待飞，1–50 共用环道，51–56 为本色跑道。
    public static int Track(int seat, int step) => (seat * 13 + step + 2) % 52;

    public int TurnIndex { get; private set; }
    public int Face { get; private set; }
    public int RollCount { get; private set; }
    public bool Picking { get; private set; }
    public string LastAction { get; private set; } = "";
    public string Result { get; private set; } = "";
    public int this[int seat, int plane] => IsPlaying ? steps[seat, plane] : -1;

    public bool CanMove(int plane) => Picking && plane is >= 0 and < 4 &&
        steps[TurnIndex, plane] != Finish && (Face == 6 || steps[TurnIndex, plane] >= 0);

    public string? Roll(int seat)
    {
        lock (TableRooms.Gate)
        {
            if (CheckTurn(seat) is string error)
                return error;
            if (Picking)
                return "已经掷过骰子，请选择飞机。";

            RollDie();
            FinishAction(seat);
            return null;
        }
    }

    public string? Move(int seat, int plane)
    {
        lock (TableRooms.Gate)
        {
            if (CheckTurn(seat) is string error)
                return error;
            if (CanMove(plane) == false)
                return Picking ? "请选择可行动的飞机编号。" : "请先掷骰。";

            Fly(plane);
            FinishAction(seat);
            return null;
        }
    }

    internal const string Guide = "掷六可上待飞位或走六格，之后再掷；顺时针走，同色跳四格（跑道入口除外），双箭头飞十二格，跳飞各限一次。落点和飞跃线上的敌机全部撞回，超出终点折返，四架先到齐获胜。";
    internal static string[] Roles { get; } = ["红队", "蓝队", "黄队", "绿队"];

    protected override TableSeat? ActiveSeat => Result.Length == 0 ? Seats[TurnIndex] : null;
    protected override string Rules => Guide + "同格飞机分开走，系统自动掷骰和执行唯一走法。";
    protected override string StartNotice => $"飞行棋开局，{string.Join("、", Seats.Select((seat, i) => Roles[i] + seat.Name))}，红队先行。收到选机提示再行动。";
    protected override string StopNotice => "飞行棋对局已停止。";

    readonly int[,] steps = new int[4, 4];

    protected override void OnStart()
    {
        for (int seat = 0; seat < 4; seat++)
            for (int plane = 0; plane < 4; plane++)
                steps[seat, plane] = -1;
        TurnIndex = Face = RollCount = 0;
        Picking = false;
        LastAction = Result = "";
        AdvanceComputers();
    }

    protected override string DescribeTurn(TableSeat seat)
    {
        StringBuilder prompt = new($"飞行棋，{seat.Name}（{Roles[TurnIndex]}）掷出 {Face}，终点 {Finish}。");
        int[] choices = Choices().ToArray();
        foreach (int plane in choices)
        {
            int from = steps[TurnIndex, plane];
            int[] route = Route(from);
            int hits = Victims(route).Count();
            prompt.Append($"\n{plane + 1}号：{(from < 0 ? "机库" : from)}→{string.Join("→", route)}");
            if (hits > 0)
                prompt.Append($"，撞回{hits}架");
        }
        prompt.Append($"\n优先到站、撞机或走捷径，适时起飞。只选一次，如 <FlightChessMove plane=\"{choices[0] + 1}\"/>。");
        return prompt.ToString();
    }

    string? CheckTurn(int seat)
    {
        if (TurnSeat == null)
            return "当前没有飞行棋对局。";
        if (IsPaused)
            return "对局已暂停。";
        return TurnIndex == seat ? null : "还没轮到你。";
    }

    IEnumerable<int> Choices() =>
        Enumerable.Range(0, 4).Where(CanMove).DistinctBy(plane => steps[TurnIndex, plane]);

    void FinishAction(int seat)
    {
        // 连续自动行动后交还本地玩家时，保留刚才手动掷出的点数和结果。
        int face = Face;
        string action = LastAction;
        AdvanceComputers();
        if (Seats[seat].IsHuman && TurnSeat?.IsHuman == true)
            (Face, LastAction) = (face, action);
        Commit();
    }

    void AdvanceComputers()
    {
        while (TurnSeat is { IsHuman: false })
        {
            RollDie();
            if (Picking == false)
                continue;
            int[] choices = Choices().ToArray();
            if (choices.Length > 1)
                return;
            Fly(choices[0]);
        }
    }

    void RollDie()
    {
        Face = Random.Shared.Next(1, 7);
        RollCount++;
        Picking = true;
        if (Enumerable.Range(0, 4).Any(CanMove))
            return;
        LastAction = $"{Roles[TurnIndex]}掷出 {Face}，无机可走";
        Picking = false;
        TurnIndex = (TurnIndex + 1) % 4;
    }

    int[] Route(int from)
    {
        if (from < 0)
            return [0];
        int landing = from + Face;
        if (landing > Finish)
            return [2 * Finish - landing];
        return landing switch
        {
            14 => [14, 18, 30],
            18 => [18, 30, 34],
            < 50 when landing % 4 == 2 => [landing, landing + 4],
            _ => [landing]
        };
    }

    IEnumerable<(int Seat, int Plane)> Victims(int[] route)
    {
        bool shortcut = route.Length == 3;
        for (int seat = 0; seat < 4; seat++)
        {
            if (seat == TurnIndex)
                continue;
            for (int plane = 0; plane < 4; plane++)
            {
                int step = steps[seat, plane];
                bool crossed = shortcut && seat == (TurnIndex + 2) % 4 && step == 53;
                bool landed = step is >= 1 and <= 50 && route.Any(point =>
                    point is >= 1 and <= 50 && Track(TurnIndex, point) == Track(seat, step));
                if (crossed || landed)
                    yield return (seat, plane);
            }
        }
    }

    void Fly(int plane)
    {
        int[] route = Route(steps[TurnIndex, plane]);
        int hits = 0;
        foreach ((int seat, int target) in Victims(route))
        {
            steps[seat, target] = -1;
            hits++;
        }
        int end = steps[TurnIndex, plane] = route[^1];
        Picking = false;
        string action = route.Length switch
        {
            3 => route[0] == 14 ? "跳跃再飞跃" : "飞跃再跳跃",
            2 => "跳跃",
            _ => end switch { 0 => "起飞", Finish => "抵达终点", _ => $"到第 {end} 格" }
        };
        LastAction = $"{Roles[TurnIndex]} {plane + 1} 号{action}" + (hits > 0 ? $"，撞回 {hits} 架" : "");
        if (end == Finish && Enumerable.Range(0, 4).All(i => steps[TurnIndex, i] == Finish))
        {
            Result = $"{Seats[TurnIndex].Name}（{Roles[TurnIndex]}）四架飞机全部抵达，获胜！";
            NotifyAll($"【飞行棋终局】{Result}");
        }
        else if (Face != 6)
            TurnIndex = (TurnIndex + 1) % 4;
    }
}
