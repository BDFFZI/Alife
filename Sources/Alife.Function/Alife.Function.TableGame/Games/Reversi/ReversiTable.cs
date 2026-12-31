using System;
using System.Linq;
using System.Text;

namespace Alife.Function.TableGame.Reversi;

public sealed class ReversiTable : GameTable
{
    public static ReversiTable Instance { get; } = new();

    public string Result => Board.IsOver ? result : "";

    public ReversiTable()
    {
        // MatchUI 持有同一个座位标签数组，换人后要撤去上一局的棋色。
        Changed += () =>
        {
            if (IsPlaying == false)
                (Roles[0], Roles[1]) = ("玩家一", "玩家二");
        };
    }

    internal ReversiBoard Board => IsPlaying ? board : ReversiBoard.Opening;
    internal string[] Roles { get; } = ["玩家一", "玩家二"];
    internal int BlackSeat { get; private set; }
    internal string PassNotice => Board.Passed
        ? $"{Roles[1 - TurnIndex]}无子可下，跳过一手，{Roles[TurnIndex]}继续。"
        : "";

    internal string? Move(TableSeat seat, string coordinate)
    {
        lock (TableRooms.Gate)
        {
            if (TurnSeat == null)
                return "当前没有进行中的对局。";
            if (TurnSeat != seat)
                return "还没轮到你。";
            if (IsPaused)
                return "对局已暂停。";

            coordinate = coordinate.Trim().ToLowerInvariant();
            if (coordinate is not [>= 'a' and <= 'h', >= '1' and <= '8'])
                return $"请用列字母和行号落子。合法点：{LegalPoints}。";
            int square = (coordinate[1] - '1') * 8 + coordinate[0] - 'a';
            if (board.Moves.ContainsKey(square) == false)
                return $"这里不能落子。合法点：{LegalPoints}。";

            board = board.Play(square);
            if (board.IsOver)
            {
                int difference = board.BlackCount - board.WhiteCount;
                int winner = difference > 0 ? BlackSeat : 1 - BlackSeat;
                string outcome = difference == 0 ? "平局" : $"{Seats[winner].Name}（{Roles[winner]}）获胜";
                result = $"黑 {board.BlackCount} 比 {board.WhiteCount} 白，{outcome}";
                NotifyAll($"【黑白棋终局】双方均无子可下。{result}。\n{DescribeBoard()}");
            }
            else if (board.Passed)
                Seats[1 - TurnIndex].ChatBot?.Poke($"[黑白棋] {PassNotice}");

            Commit();
            return null;
        }
    }

    protected override TableSeat? ActiveSeat => board.IsOver ? null : Seats[TurnIndex];
    protected override string StartNotice => $"黑白棋开局，{Seats[BlackSeat].Name}执黑先行，{Seats[1 - BlackSeat].Name}执白。收到回合提示再落子。";
    protected override string StopNotice => "黑白棋对局已取消。";
    protected override string Rules => """
        黑白棋：B 黑，W 白，. 空。横、竖、斜连续夹住的对方棋子全部翻面。无棋可下自动跳过，双方都不能下时子多者胜。
        优先占角，防止送角，限制对方合法点，残局再争子数。每回合只下一子，例如 <ReversiMove>d3</ReversiMove>。
        """;

    ReversiBoard board = ReversiBoard.Opening;
    string result = "";
    int TurnIndex => board.Turn == 'B' ? BlackSeat : 1 - BlackSeat;
    string LegalPoints => string.Join(" ", board.Moves.Keys.Select(ReversiBoard.Coordinate));

    protected override void OnStart()
    {
        board = ReversiBoard.Opening;
        BlackSeat = Random.Shared.Next(2);
        Roles[BlackSeat] = "黑棋";
        Roles[1 - BlackSeat] = "白棋";
    }

    protected override string DescribeTurn(TableSeat seat)
    {
        StringBuilder prompt = new();
        prompt.AppendLine($"[黑白棋] {seat.Name}，轮到你执{Roles[TurnIndex]}。黑 {board.BlackCount}，白 {board.WhiteCount}。");
        if (board.LastMove >= 0)
            prompt.AppendLine($"上手 {ReversiBoard.Coordinate(board.LastMove)} 翻 {board.Flipped.Count} 子。{PassNotice}");
        prompt.Append(DescribeBoard());
        prompt.AppendLine($"合法点：{LegalPoints}");
        prompt.Append("兼顾抢角与防守，从合法点选一处回复 <ReversiMove>坐标</ReversiMove>。");
        return prompt.ToString();
    }

    string DescribeBoard()
    {
        StringBuilder diagram = new();
        diagram.AppendLine("  a b c d e f g h");
        for (int y = 0; y < 8; y++)
        {
            diagram.Append(y + 1);
            for (int x = 0; x < 8; x++)
                diagram.Append(' ').Append(board[y * 8 + x]);
            diagram.AppendLine();
        }
        return diagram.ToString();
    }
}
