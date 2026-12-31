using System.Linq;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Reversi;

public sealed class ReversiService(TableGameService center) : TableGameActions(center, ReversiTable.Instance, 2, "黑白棋")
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
