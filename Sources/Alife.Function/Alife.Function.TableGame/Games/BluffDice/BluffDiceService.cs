using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.BluffDice;

[Module("吹牛骰", "让角色与用户或其他角色同桌摇骰、叫点和质疑。", defaultCategory: "Alife 官方/创意娱乐")]
public sealed class BluffDiceService(XmlFunctionCaller functionCaller)
    : TableGameService(functionCaller, BluffDiceTable.Instance, 3)
{
    [XmlFunction(FunctionMode.OneShot)]
    public void BluffBid(int count, int face)
    {
        BluffDiceTable table = BluffDiceTable.Instance;
        Report(table.Raise(table.IndexOfCharacter(Character), count, face));
    }

    [XmlFunction(FunctionMode.OneShot)]
    public void BluffChallenge()
    {
        BluffDiceTable table = BluffDiceTable.Instance;
        Report(table.Challenge(table.IndexOfCharacter(Character)));
    }

    void Report(string? error)
    {
        if (error != null)
            ChatBot.Poke($"[吹牛骰] {error}");
    }
}
