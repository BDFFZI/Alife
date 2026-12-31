using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Chess;

public sealed class ChessService(TableGameService center) : TableGameActions(center, ChessTable.Instance, 2, "国际象棋")
{
    [XmlFunction(FunctionMode.Content, "ChessMove")]
    public void Move(XmlExecutorContext context)
    {
        if (context.CallMode != CallMode.Closing)
            return;

        ChessTable table = ChessTable.Instance;
        string? error = table.Move(table.IndexOfCharacter(Character), context.FullContent);
        if (error != null)
            ChatBot.Poke($"[国际象棋] {error}");
    }
}
