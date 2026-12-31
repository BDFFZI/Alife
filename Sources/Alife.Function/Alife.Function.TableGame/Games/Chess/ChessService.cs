using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Chess;

[Module("国际象棋", "让角色与用户或其他角色对弈国际象棋。", defaultCategory: "Alife 官方/创意娱乐")]
public sealed class ChessService(XmlFunctionCaller functionCaller) : TableGameService(functionCaller, ChessTable.Instance, 2)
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
