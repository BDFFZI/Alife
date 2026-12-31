using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.FlightChess;

[Module("飞行棋", "让角色与用户或其他角色同桌玩飞行棋。", defaultCategory: "Alife 官方/创意娱乐")]
public sealed class FlightChessService(XmlFunctionCaller functionCaller)
    : TableGameService(functionCaller, FlightChessTable.Instance, 4)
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
