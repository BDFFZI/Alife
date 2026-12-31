using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.BluffDice;

public sealed class BluffDiceService(TableGameService center)
    : TableGameActions(center, BluffDiceTable.Instance, 3, "吹牛骰")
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
