using System.Linq;
using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Reversi;

[Module("黑白棋", "让角色与用户或其他角色对弈黑白棋。", defaultCategory: "Alife 官方/创意娱乐")]
public sealed class ReversiService(XmlFunctionCaller functionCaller) : TableGameService(functionCaller, ReversiTable.Instance, 2)
{
    [XmlFunction(FunctionMode.Content, "ReversiMove")]
    public void Move(XmlExecutorContext context)
    {
        if (context.CallMode != CallMode.Closing)
            return;

        ReversiTable table = ReversiTable.Instance;
        TableSeat? seat = table.Seats.FirstOrDefault(player => player.Character == Character);
        string? error = seat == null ? "你当前不在棋局中。" : table.Move(seat, context.FullContent);
        if (error != null)
            ChatBot.Poke($"[黑白棋] {error}");
    }
}
