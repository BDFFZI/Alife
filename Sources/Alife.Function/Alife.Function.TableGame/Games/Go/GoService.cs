using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Go;

[Module("围棋", "让角色与用户或其他角色对弈九路围棋。", defaultCategory: "Alife 官方/创意娱乐")]
public sealed class GoService(XmlFunctionCaller functionCaller) : TableGameService(functionCaller, GoTable.Instance, 2)
{
    [XmlFunction(FunctionMode.Content, "GoMove")]
    public void Move(XmlExecutorContext context)
    {
        if (context.CallMode != CallMode.Closing)
            return;

        GoTable table = GoTable.Instance;
        int index = table.IndexOfCharacter(Character);
        string? error = index < 0 ? "你当前不在棋局中。" : table.Move(index, context.FullContent);
        if (error != null)
            ChatBot.Poke($"[围棋] {error}");
    }
}
