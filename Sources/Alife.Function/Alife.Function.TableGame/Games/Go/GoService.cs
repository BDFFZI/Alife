using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Go;

public sealed class GoService(TableGameService center) : TableGameActions(center, GoTable.Instance, 2, "围棋")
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
