using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Holdem;

public sealed class HoldemService(TableGameService center) : TableGameActions(center, HoldemTable.Instance, 4, "德州扑克")
{
    [XmlFunction(FunctionMode.Content, "HoldemMove")]
    public void Move(XmlExecutorContext context)
    {
        if (context.CallMode != CallMode.Closing)
            return;

        HoldemTable table = HoldemTable.Instance;
        int index = table.IndexOfCharacter(Character);
        string? error = index < 0 ? "你未入座。" : table.Move(index, context.FullContent);
        if (error != null)
            ChatBot.Poke($"[德州扑克] {error}");
    }
}
