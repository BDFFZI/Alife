using System;
using System.Text;

namespace Alife.Function.TableGame.Gomoku;

public sealed class GomokuTable : GameTable
{
    public const int Size = 15;
    public static GomokuTable Instance { get; } = new();

    public static string Coordinate(int x, int y) => $"{(char)('a' + x)}{y + 1}";

    public string[] Roles { get; } = new string[2];
    public int BlackIndex { get; private set; }
    public int TurnIndex => (BlackIndex + MoveCount) % 2;
    public int MoveCount { get; private set; }
    public string LastMove { get; private set; } = "";
    public (int X1, int Y1, int X2, int Y2)? WinningLine { get; private set; }
    public string Result { get; private set; } = "";
    public char this[int x, int y] => board[x, y];

    public GomokuTable()
    {
        ResetSeats();
        Changed += () =>
        {
            if (IsPlaying == false)
                ResetSeats();
        };
    }

    public string? Move(int index, string coordinate)
    {
        lock (TableRooms.Gate)
        {
            if (TurnSeat == null)
                return "当前没有进行中的五子棋对局。";
            if (IsPaused)
                return "对局已暂停，请先继续对局。";
            if (index != TurnIndex)
                return "还没轮到你落子。";

            string move = coordinate.Trim().ToLowerInvariant();
            if (move.Length < 2 || move[0] is < 'a' or > 'o' ||
                move.AsSpan(1) is not ([>= '1' and <= '9'] or ['1', >= '0' and <= '5']))
                return "坐标应为 a–o 列加 1–15 行，例如 <GomokuMove>h8</GomokuMove>。";

            int x = move[0] - 'a';
            int y = int.Parse(move.AsSpan(1)) - 1;
            if (board[x, y] != default)
                return $"{move} 已有棋子，请改选空点。";

            char stone = index == BlackIndex ? 'X' : 'O';
            board[x, y] = stone;
            LastMove = move;
            MoveCount++;
            WinningLine = FindLine(x, y, stone);
            if (WinningLine is { } line)
                Result = $"{Seats[index].Name}（{Roles[index]}）获胜，{Coordinate(line.X1, line.Y1)} 至 {Coordinate(line.X2, line.Y2)} 连成一线";
            else if (MoveCount == Size * Size)
                Result = "棋盘已满，和棋";

            if (Result.Length > 0)
                NotifyAll($"【五子棋终局】{Result}。末手 {Roles[index]} {move}。\n{DescribeBoard()}");
            Commit();
            return null;
        }
    }

    protected override TableSeat? ActiveSeat => Result.Length == 0 ? Seats[TurnIndex] : null;
    protected override string Rules => "15×15 五子棋，黑先白后，横竖斜连五子或更多即胜，无禁手，满盘未分胜负则和棋。";
    protected override string StartNotice => $"五子棋开局，{Seats[BlackIndex].Name} 执黑先行，{Seats[1 - BlackIndex].Name} 执白。收到回合棋盘后再落子。";
    protected override string StopNotice => "五子棋对局已停止。";

    readonly char[,] board = new char[Size, Size];

    protected override void OnStart()
    {
        Array.Clear(board);
        MoveCount = 0;
        LastMove = "";
        WinningLine = null;
        Result = "";
        BlackIndex = Random.Shared.Next(2);
        Roles[BlackIndex] = "黑棋";
        Roles[1 - BlackIndex] = "白棋";
    }

    protected override string DescribeTurn(TableSeat seat)
    {
        StringBuilder prompt = new();
        prompt.Append($"五子棋第 {MoveCount + 1} 手，{seat.Name} 执{Roles[TurnIndex]}。");
        if (MoveCount > 0)
            prompt.Append($"对方刚下 {LastMove}。");
        prompt.AppendLine().Append(DescribeBoard());
        prompt.Append("先找成五点，再封对手四连或跳四，争取活三、双威胁。只选一个空点，格式 <GomokuMove>h8</GomokuMove>。");
        return prompt.ToString();
    }

    void ResetSeats()
    {
        Roles[0] = "一号位";
        Roles[1] = "二号位";
    }

    string DescribeBoard()
    {
        StringBuilder text = new("X 黑，O 白，. 空\n   abcdefghijklmno\n");
        for (int y = 0; y < Size; y++)
        {
            text.Append($"{y + 1,2} ");
            for (int x = 0; x < Size; x++)
                text.Append(board[x, y] == default ? '.' : board[x, y]);
            text.AppendLine();
        }
        return text.ToString();
    }

    (int X1, int Y1, int X2, int Y2)? FindLine(int x, int y, char stone)
    {
        ReadOnlySpan<(int, int)> directions = [(1, 0), (0, 1), (1, 1), (1, -1)];
        foreach ((int dx, int dy) in directions)
        {
            int before = Count(-dx, -dy);
            int after = Count(dx, dy);
            if (before + after >= 4)
                return (x - before * dx, y - before * dy, x + after * dx, y + after * dy);
        }
        return null;

        int Count(int dx, int dy)
        {
            int count = 0;
            int column = x + dx;
            int row = y + dy;
            while (column is >= 0 and < Size && row is >= 0 and < Size && board[column, row] == stone)
            {
                count++;
                column += dx;
                row += dy;
            }
            return count;
        }
    }
}
