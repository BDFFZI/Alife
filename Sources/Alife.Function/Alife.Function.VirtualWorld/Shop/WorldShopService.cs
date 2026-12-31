using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Alife.Function.FunctionCaller;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("查全局物品图鉴。省略 tag 列出标签，传单个标签列出品名。查持有物用 CharacterStatus，查场景用 WorldStatus。")]
    public void FindItems(string tag = "")
    {
        WorldPlatform world = WorldPlatform.Current;
        if (string.IsNullOrWhiteSpace(tag))
            interactor.Poke($"物品图鉴标签：{string.Join("、", world.TagsFor(world.ItemNames))}");
        else
            interactor.Poke($"物品图鉴（不代表持有）：{world.DescribeMatches(tag, string.Join("、", world.FindItems(tag)))}");
    }

    [XmlFunction(FunctionMode.Content)]
    [Description("向妙妙商店询价、买卖、合成。多种物品和金币可混合互换，合并同类项，一次列齐双方品名和总量。")]
    public async Task AskShop(XmlExecutorContext context)
    {
        if (context.CallMode != CallMode.Closing) return;
        (string reply, WorldPlatform.Offer? offer) = await WorldPlatform.Current.TalkAsync(Character.Name, context.FullContent.Trim());
        if (offer != null) reply += $"\n报价：{offer}，id={WorldPlatform.ShortId(offer.Id)}";
        interactor.Poke($"[来自{WorldPlatform.Current.Shop.Name}的私聊]{reply}");
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("按报价 id 确认整单。先核对背包，不足先补齐或议价，条件未变勿重试。收到成交回执后再报成功。")]
    public async Task ConfirmTrade(string id) => interactor.Poke(await WorldPlatform.Current.ConfirmAsync(Character.Name, id));
}
