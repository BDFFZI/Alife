using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame.Mahjong;

[Module("麻将", "与用户或其他角色同桌打四人推倒胡。", defaultCategory: "Alife 官方/创意娱乐")]
public sealed class MahjongService(XmlFunctionCaller functionCaller)
    : TableGameService(functionCaller, MahjongTable.Instance, 4)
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
