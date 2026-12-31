using System;
using System.Collections.Generic;
using System.Text;

namespace Alife.Function.TableGame.Chess;

public sealed class ChessTable : GameTable
{
    public static ChessTable Instance { get; } = new();

    public int TurnIndex => Position.White ? 0 : 1;
    public string Result { get; private set; } = "";

    public string? Move(int index, string coordinate)
    {
        lock (TableRooms.Gate)
        {
            if (TurnSeat == null || index < 0)
                return "你当前没有进行中的国际象棋对局。";
            if (IsPaused)
                return "对局已暂停，请先继续对局。";
            if (index != TurnIndex)
                return "还没轮到你走棋。";

            string input = coordinate.Trim();
            int choice = LegalMoves.FindIndex(move => input.Equals(move.ToString(), StringComparison.OrdinalIgnoreCase));
            if (choice < 0)
                return $"走法无效，请从合法走法中选一个，升变须带末尾字母。\n{string.Join(" ", LegalMoves)}";

            ChessMove move = LegalMoves[choice];
            LastMove = move;
            Position = Position.Play(move);
            LegalMoves = Position.LegalMoves();
            if (LegalMoves.Count == 0)
                Result = Position.CheckedKing >= 0 ? $"{Seats[index].Name}（{Color(index)}）将死对方，获胜" : "逼和，和棋";
            else if (Position.HasInsufficientMaterial())
                Result = "子力不足，和棋";
            else if (Position.HalfMoves >= 100)
                Result = "双方各走 50 步未动兵或吃子，和棋";
            else if (CountPosition() == 3)
                Result = "三次重复局面，和棋";

            if (Result.Length != 0)
                NotifyAll($"【国际象棋终局】{Result}。末手 {Color(index)} {move}。\n{DescribeBoard()}");
            Commit();
            return null;
        }
    }

    internal ChessPosition Position { get; private set; } = ChessPosition.Initial;
    internal ChessMove? LastMove { get; private set; }
    internal List<ChessMove> LegalMoves { get; private set; } = [];

    protected override TableSeat? ActiveSeat => Result.Length == 0 ? Seats[TurnIndex] : null;
    protected override string Rules => "白先，按标准国际象棋规则将死对方。易位写王的起止格，升变加 q/r/b/n。逼和、子力不足、三次重复或双方各 50 步未动兵或吃子自动和棋。";
    protected override string StartNotice => $"国际象棋开局，{Seats[0].Name} 执白先行，{Seats[1].Name} 执黑。收到回合棋盘后再走。";
    protected override string StopNotice => "国际象棋对局已停止。";

    static string Color(int index) => index == 0 ? "白方" : "黑方";

    readonly Dictionary<(string, bool, string, int), int> occurrences = [];

    protected override void OnStart()
    {
        Position = ChessPosition.Initial;
        LastMove = null;
        LegalMoves = Position.LegalMoves();
        Result = "";
        occurrences.Clear();
        CountPosition();
    }

    protected override string DescribeTurn(TableSeat seat)
    {
        StringBuilder prompt = new($"国际象棋，{seat.Name} 执{Color(TurnIndex)}。");
        if (LastMove is { } last)
            prompt.Append($"对方走了 {last}。");
        if (Position.CheckedKing >= 0)
            prompt.Append("你正被将军。");
        prompt.AppendLine().Append(DescribeBoard());
        prompt.Append("合法走法：").AppendJoin(" ", LegalMoves).AppendLine();
        prompt.Append("先看杀棋与威胁，保护王和未受保护的子，争中心、出轻子。只从列表选一步，格式 <ChessMove>e2e4</ChessMove>。");
        return prompt.ToString();
    }

    int CountPosition()
    {
        (string, bool, string, int) key = Position.RepetitionKey(LegalMoves);
        return occurrences[key] = occurrences.GetValueOrDefault(key) + 1;
    }

    string DescribeBoard()
    {
        StringBuilder text = new("大写白、小写黑，K王 Q后 R车 B象 N马 P兵，.空\n  abcdefgh\n");
        for (int rank = 7; rank >= 0; rank--)
            text.Append(rank + 1).Append(' ').Append(Position.Board, rank * 8, 8).AppendLine();
        return text.ToString();
    }
}
