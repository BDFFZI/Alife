using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Holdem;

[Module("德州扑克", "让角色与用户或其他角色同桌玩四人德州扑克。", defaultCategory: "Alife 官方/创意娱乐")]
public sealed class HoldemService(XmlFunctionCaller functionCaller) : TableGameService(functionCaller, HoldemTable.Instance, 4)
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
