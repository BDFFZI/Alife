using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Gomoku;

[Module("五子棋", "让角色与用户或其他角色对弈五子棋。", defaultCategory: "Alife 官方/创意娱乐")]
public sealed class GomokuService(XmlFunctionCaller functionCaller) : TableGameService(functionCaller, GomokuTable.Instance, 2)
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
