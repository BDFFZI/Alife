namespace Alife.Function.LifeSimulation;

internal sealed class Forest() : NaturalScene("management:forest", "森林", "birds", new(75, 65),
    ["蘑菇", "黏土堆", "橡树", "草丛", "树枝", "木材", "橡树苗", "兔子", "苹果树", "苹果", "梨树", "桃树", "橙子树",
     "蓝莓", "树莓", "核桃", "板栗", "松果", "蚯蚓", "树脂", "雏菊", "草药", "竹笋", "牛肝菌", "木耳", "狐狸", "狼"], limit: 10, refillHours: 12,
    [new("橡树", .35, .37), new("树枝", .73, .48), new("木材", .53, .4), new("蘑菇", .4, .62), new("草丛", .69, .73),
     new("橡树苗", .72, .23), new("兔子", .23, .8),
     new("苹果树", .14, .32), new("苹果", .14, .52), new("鱼塘", .51, .83)])
{
    internal override void RegisterItems(SimulationWorld world)
    {
        world.RegisterWildlife("兔子", "rabbit");
        world.RegisterWildlife("狐狸", "fox");
        world.RegisterWildlife("狼", "wolf");
        world.RegisterNode("草丛", InteractionRules.Grass);
    }
}
