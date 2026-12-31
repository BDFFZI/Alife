using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Alife.Function.TableGame.Go;

public sealed class GoTable : GameTable
{
    public static GoTable Instance { get; } = new();

    public string Result { get; private set; } = "";
    public int TurnIndex => MoveCount % 2;
    public int MoveCount { get; private set; }
    public string LastMove { get; private set; } = "";
    public bool Passed { get; private set; }
    public int BlackCaptures { get; private set; }
    public int WhiteCaptures { get; private set; }
    public char this[int point] => IsPlaying ? board[point] : '.';

    public string? Move(int index, string action)
    {
        lock (TableRooms.Gate)
        {
            if (TurnSeat == null)
                return "当前没有进行中的围棋对局。";
            if (IsPaused)
                return "对局已暂停，请先继续对局。";
            if (index != TurnIndex)
                return "还没轮到你。";

            string move = action.Trim().ToUpperInvariant();
            if (move == "RESIGN")
            {
                Passed = false;
                Result = $"{Roles[index]}认输，{Seats[1 - index].Name}（{Roles[1 - index]}）获胜";
            }
            else if (move == "PASS")
            {
                if (Passed)
                    Score();
                Passed = true;
                previous = null;
            }
            else
            {
                if (Place(move) is string error)
                    return error;
                Passed = false;
                LastMove = move;
            }

            MoveCount++;
            if (Result.Length > 0)
                NotifyAll($"【围棋终局】{Result}。\n{DescribeBoard()}");
            Commit();
            return null;
        }
    }

    internal const string Columns = "ABCDEFGHJ";
    internal const double Komi = 7.5;
    internal static string Guide => $"黑先，横竖相连的棋子无气即提，禁自杀，打劫不得立即回提。先提尽死子，双方连续各停一手后数子，棋子与独占空点各计一目，黑贴白 {Komi} 目。";
    internal static string[] Roles { get; } = ["黑棋", "白棋"];

    protected override TableSeat? ActiveSeat => Result.Length == 0 ? Seats[TurnIndex] : null;
    protected override string Rules => $"九路围棋。{Guide}";
    protected override string StartNotice => $"围棋开局，{Seats[0].Name} 执黑先行，{Seats[1].Name} 执白。收到回合棋盘后再行动。";
    protected override string StopNotice => "围棋对局已停止。";

    static IEnumerable<int> Neighbors(int point)
    {
        if (point % 9 > 0) yield return point - 1;
        if (point % 9 < 8) yield return point + 1;
        if (point >= 9) yield return point - 9;
        if (point < 72) yield return point + 9;
    }

    // 棋块的边界用于判气，空区的边界用于判归属。
    static List<int> Collect(char[] position, int start, out HashSet<char> border)
    {
        border = [];
        List<int> group = [start];
        for (int i = 0; i < group.Count; i++)
        {
            foreach (int next in Neighbors(group[i]))
            {
                if (position[next] != position[start])
                    border.Add(position[next]);
                else if (group.Contains(next) == false)
                    group.Add(next);
            }
        }
        return group;
    }

    char[] board = new char[81];
    char[]? previous;

    protected override void OnStart()
    {
        Array.Fill(board, '.');
        previous = null;
        MoveCount = BlackCaptures = WhiteCaptures = 0;
        LastMove = Result = "";
        Passed = false;
    }

    protected override string DescribeTurn(TableSeat seat)
    {
        string last = Passed ? "对方刚停一手，再停即数子。" : LastMove.Length > 0 ? $"对方刚下 {LastMove}。" : "";
        return $"""
            轮到 {seat.Name} 执{Roles[TurnIndex]}，第 {MoveCount + 1} 手。{last}
            {DescribeBoard()}
            先看提子和救棋，再抢角、连片做两眼，收官勿填己眼。仅走一手：<GoMove>E5</GoMove>，停一手填 pass，认输填 resign。
            """;
    }

    string DescribeBoard()
    {
        StringBuilder text = new("X 黑，O 白，. 空，列跳过 I");
        if (Passed && Result.Length > 0)
            text.Append("，x 黑空，o 白空");
        text.AppendLine().Append("  ").AppendJoin(' ', Columns.ToCharArray()).AppendLine();
        for (int row = 9; row >= 1; row--)
        {
            text.Append(row);
            for (int column = 0; column < 9; column++)
                text.Append(' ').Append(board[(row - 1) * 9 + column]);
            text.AppendLine();
        }
        return text.ToString();
    }

    string? Place(string move)
    {
        if (move is not [_, >= '1' and <= '9'] || Columns.Contains(move[0]) == false)
            return "坐标为 A–H 或 J 列加 1–9 行，例如 <GoMove>E5</GoMove>。";
        int point = (move[1] - '1') * 9 + Columns.IndexOf(move[0]);
        if (board[point] != '.')
            return $"{move} 已有棋子。";

        char[] next = (char[])board.Clone();
        next[point] = TurnIndex == 0 ? 'X' : 'O';
        int captured = 0;
        foreach (int neighbor in Neighbors(point))
        {
            if (next[neighbor] == '.' || next[neighbor] == next[point])
                continue;
            List<int> group = Collect(next, neighbor, out HashSet<char> border);
            if (border.Contains('.'))
                continue;
            foreach (int stone in group)
                next[stone] = '.';
            captured += group.Count;
        }

        Collect(next, point, out HashSet<char> surroundings);
        if (surroundings.Contains('.') == false)
            return $"{move} 无气，禁止自杀。";
        if (next.AsSpan().SequenceEqual(previous))
            return $"{move} 打劫，不能立即回提。";

        previous = board;
        board = next;
        if (TurnIndex == 0)
            BlackCaptures += captured;
        else
            WhiteCaptures += captured;
        return null;
    }

    void Score()
    {
        bool[] counted = new bool[board.Length];
        for (int point = 0; point < board.Length; point++)
        {
            if (board[point] != '.' || counted[point])
                continue;
            List<int> area = Collect(board, point, out HashSet<char> border);
            char owner = border.Count == 1 ? char.ToLowerInvariant(border.Single()) : '.';
            foreach (int empty in area)
            {
                counted[empty] = true;
                board[empty] = owner;
            }
        }

        int black = board.Count(value => value is 'X' or 'x');
        int white = board.Count(value => value is 'O' or 'o');
        double difference = black - white - Komi;
        int winner = difference > 0 ? 0 : 1;
        Result = $"{Seats[winner].Name}（{Roles[winner]}）胜 {Math.Abs(difference)} 目，黑 {black}，白 {white} + {Komi}";
    }
}
