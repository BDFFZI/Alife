using System;
using System.Collections.Generic;
using Alife.Framework;
using System.ComponentModel;
using System.Linq;
using Alife.Function.FunctionCaller;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("查所在世界、桌宠显隐、当前动作和剩余时间、四项属性及自己背包中的物品。省略 tag 查全部，指定单个标签精确筛选背包。")]
    public void CharacterStatus(string tag = "")
    {
        WorldPlatform platform = WorldPlatform.Current;
        WorldCharacter person = platform.GetCharacter(Character.Name);
        IEnumerable<string> items = person.Inventory.Where(pair => platform.MatchesTag(pair.Key, tag))
            .Select(pair => $"{pair.Key} × {pair.Value}")
            .Concat(person.Instances.Values.Where(d => platform.MatchesTag(d.Name, tag)).Select(d => $"{d.Name} instanceId={WorldPlatform.ShortId(d.Id)}"));
        interactor.Poke($"""
            {ReportPresence(platform)}。{DescribeState(person)}
            背包：{platform.DescribeMatches(tag, string.Join("、", items), person.Inventory.Keys)}
            """);
    }

    [XmlFunction(FunctionMode.Content)]
    [Description("从自己的背包送礼给其他角色。内容为完整道具名，quantity 为正整数，省略时送一件。")]
    public void Give(XmlExecutorContext context, string target, string quantity = "1", string? instanceId = null)
    {
        if (context.CallMode != CallMode.Closing) return;
        IEnumerable<Character> people = characters.GetAllCharacters().Where(c => c.Owner == null);
        Character recipient = people.FirstOrDefault(c => c.Name == target)
            ?? people.FirstOrDefault(c => c.Name.Equals(target, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"不存在名为'{target}'的普通角色。");
        if (int.TryParse(quantity, out int count) == false) throw new InvalidOperationException("数量必须是正整数。");
        WorldItem item = new(context.FullContent.Trim(), count);
        WorldPlatform.Current.Give(Character.Name, recipient.Name, item, instanceId == null ? null :
            WorldPlatform.ResolveId(instanceId, WorldPlatform.Current.GetCharacter(Character.Name).Instances.Keys));
        activities.GetChatActivity(recipient)?.ChatBot.Poke($"[来自{Character.Name}的物品]{item} 已放入背包。");
        interactor.Poke($"已将{item}送给{recipient.Name}。");
    }
}
