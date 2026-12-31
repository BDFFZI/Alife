namespace Alife.Function.LifeSimulation;

internal sealed class Coast() : NaturalScene(Coast.SceneId, "海岸", "surf", new(100, 90),
    ["沙滩贝壳堆", "海藻", "海螺", "黏土堆", "椰子树", "椰树苗", "螃蟹", "贝壳", "浮木", "鹅卵石", "沙子",
     "牡蛎", "扇贝", "海星", "珊瑚", "海胆", "珍珠"], limit: 6, refillHours: 12,
    [new("椰子树", .26, .43), new("沙滩贝壳堆", .61, .42), new("海螺", .83, .38),
     new("海藻", .53, .64), new("螃蟹", .76, .79), new("海钓浮漂", .27, .75)])
{
    internal const string SceneId = "management:beach";

    internal override void RegisterItems(SimulationWorld world)
    {
        world.RegisterFishing();
        world.RegisterWildlife("螃蟹", "crab");
        world.RegisterNode("沙滩贝壳堆", InteractionRules.Shells);
    }

    internal override long NextRefill(long from)
    {
        long time = base.NextRefill(from);
        long phase = time % (12 * 3600);
        return phase < 6 * 3600 ? time : time + 12 * 3600 - phase;
    }
}
