using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.FlightChess;

public sealed class FlightChessService(TableGameService center)
    : TableGameActions(center, FlightChessTable.Instance, 4, "飞行棋")
{
    [XmlFunction(FunctionMode.OneShot)]
    public void FlightChessMove(int plane)
    {
        FlightChessTable table = FlightChessTable.Instance;
        string? error = table.Move(table.IndexOfCharacter(Character), plane - 1);
        if (error != null)
            ChatBot.Poke($"[飞行棋] {error}");
    }
}
