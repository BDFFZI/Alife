using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Gomoku;

public sealed class GomokuService(TableGameService center) : TableGameActions(center, GomokuTable.Instance, 2, "五子棋")
{
    [XmlFunction(FunctionMode.Content, "GomokuMove")]
    public void Move(XmlExecutorContext context)
    {
        if (context.CallMode != CallMode.Closing)
            return;

        GomokuTable table = GomokuTable.Instance;
        int index = table.IndexOfCharacter(Character);
        string? error = index < 0 ? "你当前不在棋局中。" : table.Move(index, context.FullContent);
        if (error != null)
            ChatBot.Poke($"[五子棋] {error}");
    }
}
