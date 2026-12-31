using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Mahjong;

public sealed class MahjongService(TableGameService center)
    : TableGameActions(center, MahjongTable.Instance, 4, "麻将")
{
    [XmlFunction(FunctionMode.Content, "MahjongMove")]
    public void Move(XmlExecutorContext context)
    {
        if (context.CallMode != CallMode.Closing)
            return;

        MahjongTable table = MahjongTable.Instance;
        string? error = table.Play(table.IndexOfCharacter(Character), context.FullContent);
        if (error != null)
            ChatBot.Poke($"[麻将] {error}");
    }
}
