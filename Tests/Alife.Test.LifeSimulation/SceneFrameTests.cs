using System.Drawing;
using System.Text.Json;
using Alife.Function.LifeSimulation;
using Alife.Function.Rendering;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [TestCase("电视柜", "平板电视")]
    [TestCase("电视柜", "电视机")]
    [TestCase("床头柜", "床头灯")]
    [TestCase("床头柜", "精装书")]
    [TestCase("茶几", "花瓶")]
    [TestCase("茶几", "茶")]
    [TestCase("书桌", "摊开的书")]
    [TestCase("书桌", "羽毛笔")]
    [TestCase("书桌", "台灯")]
    [TestCase("壁炉", "蜡烛")]
    [TestCase("壁炉", "常春藤盆栽")]
    public void DecorationOverlapsInFrontOfTheSurfaceAndPacksSeparately(string furniture, string decoration)
    {
        string actor = first.Name;
        world.Produce(actor, "furniture", [], [new(furniture, 1), new(decoration, 1)]);
        WorldDrop surface = world.Place(actor, new(furniture, 1), .5, .5, null, "desktop");
        double center = Visual(surface).Area.Top + 7 - SimulationWorld.Instance.GetItem(decoration).Height / 2d;
        WorldDrop prop = world.Place(actor, new(decoration, 1), .503, center / 800, null, "desktop");
        SceneFrames frames = NewFrames();
        frames.Set([Visual(prop), Visual(surface)], new Dictionary<string, SimulationEffect>(), 0, 2);
        frames.Draw(0);
        Assert.That(frames.Sprites[0].Bounds.Bottom - frames.Sprites[1].Bounds.Top, Is.EqualTo(14));
        Assert.That(frames.Sprites[0].Z, Is.GreaterThan(frames.Sprites[1].Z));
        world.PickUp(actor, prop.Id, prop.Revision);
        Assert.That(world.GetCharacter(actor).StackCount(decoration), Is.EqualTo(1));
        Assert.That(world.Drops.Where(drop => drop.WorldId == "desktop"), Is.EquivalentTo(new[] { surface }));
    }

    [Test]
    public void EmptyDeskOnlyLightsUpWithASeparateLamp()
    {
        SceneEntity desk = Visual(world.Spawn("desktop", new("书桌", 1), .5, .5));
        SceneEntity lamp = Visual(world.Spawn("desktop", new("台灯", 1), .5, .43));
        SceneFrames frames = NewFrames();
        frames.Set([desk], new Dictionary<string, SimulationEffect>(), 0, 1);
        frames.Draw(0);
        SceneLighting lighting = new();
        lighting.Set([], 1, false, new(22, 0));
        byte[] night = lighting.Compose(frames.Sprites).Single().Texture.Pixels.ToArray();
        lighting.Set([desk, lamp], 1, false, new(22, 0));
        Assert.That(lighting.Compose(frames.Sprites).Single().Texture.Pixels, Is.Not.EqualTo(night));
        lighting.Set([desk], 1, false, new(22, 0));
        Assert.That(lighting.Compose(frames.Sprites).Single().Texture.Pixels, Is.EqualTo(night));
    }

    [TestCase("窑炉")]
    [TestCase("熔炉")]
    [TestCase("烤箱")]
    [TestCase("烧烤架")]
    [TestCase("壁炉")]
    [TestCase("篝火")]
    [TestCase("蜡烛")]
    [TestCase("台灯")]
    [TestCase("落地灯")]
    [TestCase("路灯")]
    [TestCase("矿灯")]
    [TestCase("挂灯矿架")]
    [TestCase("壁灯")]
    [TestCase("吊灯")]
    [TestCase("纸灯笼")]
    [TestCase("床头灯")]
    [TestCase("庭院灯")]
    public void LightSourceStaysBrightAndLightsTheAdjacentWorkbenchAtNight(string name)
    {
        SceneEntity source = Visual(world.Spawn("desktop", new(name, 1), .4, .5));
        double benchX = (source.Area.Right + SimulationWorld.Instance.GetItem("工作台").Width / 2d) / 1200;
        SceneEntity bench = Visual(world.Spawn("desktop", new("工作台", 1), benchX, .51));
        SceneFrames frames = NewFrames();
        SceneLighting lighting = new();
        SetScene([bench]);
        byte[] dark = lighting.Compose(frames.Sprites).Single().Texture.Pixels.ToArray();
        SetScene([source, bench]);
        // 最长的灯光动画有 10 帧，往返一轮 18 步。
        for (int i = 0; i < (frames.Delay < 0 ? 1 : 18); i++)
        {
            frames.Draw(i * 125);
            byte[] glow = lighting.Compose(frames.Sprites)[0].Texture.Pixels;
            Assert.That(Enumerable.Range(0, glow.Length / 4).Any(p => glow[p * 4] > 200 && glow[p * 4 + 1] > 90), Is.True, name);
        }
        byte[] warm = lighting.Compose(frames.Sprites)[1].Texture.Pixels;
        Assert.That(Enumerable.Range(0, warm.Length / 4).Any(p => warm[p * 4] > dark[p * 4]), Is.True);
        SetScene([bench]);
        Assert.That(lighting.Compose(frames.Sprites).Single().Texture.Pixels, Is.EqualTo(dark));

        void SetScene(SceneEntity[] scene)
        {
            frames.Set(scene, new Dictionary<string, SimulationEffect>(), 0, 1);
            frames.Draw(0);
            lighting.Set(scene, 1, false, new(22, 30));
        }
    }

    [TestCase("落地灯", 45)]
    [TestCase("熔炉", 20)]
    [TestCase("窑炉", 14)]
    [TestCase("床头灯", 2)]
    public void NightLightReachesTwoFloorTilesThenFades(string name, int minimumWarmth)
    {
        SceneEntity source = Visual(world.Spawn("desktop", new(name, 1), .4, .5));
        SceneEntity Floor(int index) => Visual(world.Spawn("desktop", new("木地板", 1),
            (source.Area.Right + 24 + index * 48) / 1200d, source.Area.Bottom / 800d));
        SceneEntity[] scene = [source, Floor(0), Floor(1), Floor(8)];
        SceneFrames frames = NewFrames();
        frames.Set(scene, new Dictionary<string, SimulationEffect>(), 0, 1);
        frames.Draw(0);
        SceneLighting lighting = new();
        lighting.Set(scene, 1, false, new(22, 30));
        Sprite[] lit = lighting.Compose(frames.Sprites);
        int near = FloorRed(lit[1]), next = FloorRed(lit[2]), far = FloorRed(lit[3]);
        Assert.That(near, Is.GreaterThan(next));
        Assert.That(next - far, Is.GreaterThanOrEqualTo(minimumWarmth));

        // 小灯的光只覆盖第二块地板靠灯的一侧。
        static int FloorRed(Sprite sprite) => sprite.Texture.Pixels[
            (sprite.Texture.Height / 2 * sprite.Texture.Width + sprite.Texture.Width / 4) * 4];
    }

    [Test]
    public void AllLivingAnimalsBlinkAndStepButCaughtAnimalsAndStacksHoldStill()
    {
        SceneFrames frames = NewFrames();
        SimulationWorld simulation = SimulationWorld.Instance;
        List<SceneEntity> living = [];
        List<SceneEntity> resting = [];
        foreach (AnimalSpecies species in InteractionRules.Livestock.Values)
        {
            foreach (int age in new[] { 0, 2 })
            {
                WorldDrop animal = world.Spawn("desktop", new(species.Name, 1), .3, .5,
                    JsonSerializer.Serialize(new AnimalState(20, Age: age)));
                living.Add(Visual(animal));
            }
            WorldDrop dead = world.Spawn("desktop", new(species.Name, 1), .3, .5,
                JsonSerializer.Serialize(new AnimalState(20, Health: 0)));
            Assert.That(simulation.RenderIcon(dead), Is.EqualTo("🪦"));
        }
        foreach (string name in InteractionRules.WildlifeFood.Keys)
        {
            living.Add(Visual(world.Spawn("desktop", new(name, 1), .3, .5)));
            resting.Add(Visual(world.Spawn("desktop", new(name, 1), .3, .5, "trap")));
        }

        frames.Set(living, new Dictionary<string, SimulationEffect>(), 0, 1);
        HashSet<Rectangle?>[] poses = living.Select(_ => new HashSet<Rectangle?>()).ToArray();
        for (int time = 0; time < 8300; time += 100)
        {
            frames.Draw(time);
            for (int i = 0; i < poses.Length; i++) poses[i].Add(frames.Sprites[i].Source);
        }
        for (int i = 0; i < poses.Length; i++)
            Assert.That(poses[i].Count, Is.GreaterThanOrEqualTo(8), living[i].Icon);

        resting.Add(living[0] with { Single = false });
        frames.Set(resting, new Dictionary<string, SimulationEffect>(), 0, 1);
        frames.Draw(0);
        Assert.That(frames.Delay, Is.EqualTo(Timeout.Infinite));
        Assert.That(frames.Draw(3000), Is.False);
    }

    [Test]
    public void ContinuousMotionAdvancesEightTimesPerSecondWithoutDriftingOnSceneRefresh()
    {
        SceneFrames frames = NewFrames();
        string[] names = ["windmill", "fan", "watermill", "clock", "campfire", "lamp", "fountain"];
        SceneEntity[] items = names.Select(name => new SceneEntity(name, $"../Icons/{name}.png", "item", new(0, 0, 112, 112), true))
            .Append(new("another", "../Icons/windmill.png", "item", new(150, 0, 112, 112), true)).ToArray();
        Dictionary<string, SimulationEffect> effects = [];
        frames.Set(items, effects, 0, 1);
        frames.Draw(0);
        Assert.That(frames.Sprites[^1].Texture, Is.SameAs(frames.Sprites[0].Texture));
        Rectangle? start = frames.Sprites[0].Source;
        for (int time = 125; time <= 2500; time += 125)
        {
            Rectangle?[] before = frames.Sprites.Select(sprite => sprite.Source).ToArray();
            frames.Set(items, effects, time - 14, 1);
            Assert.That(frames.Draw(time - 14), Is.False);
            Assert.That(frames.Delay, Is.EqualTo(14));
            Assert.That(frames.Draw(time), Is.True);
            Assert.That(frames.Delay, Is.EqualTo(125));
            for (int i = 0; i < items.Length; i++)
                Assert.That(frames.Sprites[i].Source, Is.Not.EqualTo(before[i]), items[i].Icon);
            if (time == 2000) Assert.That(frames.Sprites[0].Source, Is.EqualTo(start));
        }
    }

    [TestCase("tulip", 8)]
    [TestCase("wheat-stage3", 8)]
    [TestCase("apple-tree", 11)]
    [TestCase("oak-sapling", 11)]
    public void WindTravelsByDistanceAcrossPlantKindsAndDisplayScales(string name, int columns)
    {
        SceneFrames frames = NewFrames();
        SceneEntity left = new("left", $"../Icons/{name}.png", "item", new(0, 0, 48, 60), true);
        SceneEntity right = left with { Id = "right", Area = new(695, 0, 48, 60) };
        SceneEntity near = left with { Id = "near", Area = new(43, 120, 48, 60) };
        Dictionary<string, SimulationEffect> effects = [];
        frames.Set([right, left, near], effects, 0, 1);
        int[] cycle = [.. Enumerable.Range(0, columns), .. Enumerable.Range(1, columns - 2).Reverse()];
        for (int i = 0; i < 3 * cycle.Length; i++)
        {
            int time = i * 125;
            if (i == 17) frames.Set([right, left, near with { Id = "new" }], effects, time, 1.5f);
            frames.Draw(time);
            Assert.That(frames.Delay, Is.EqualTo(125));
            Assert.That(Pose(1), Is.EqualTo(cycle[i % cycle.Length]));
            Assert.That(Pose(2), Is.EqualTo(cycle[(i + cycle.Length - 1) % cycle.Length]));
            Assert.That(Pose(0), Is.EqualTo(cycle[(i + cycle.Length - 8) % cycle.Length]));
        }

        int Pose(int index)
        {
            Sprite sprite = frames.Sprites[index];
            Rectangle source = sprite.Source!.Value;
            Assert.That(source.Width * columns, Is.EqualTo(sprite.Texture.Width));
            Assert.That(source.Right, Is.LessThanOrEqualTo(sprite.Texture.Width));
            return source.X / source.Width;
        }
    }

    [Test]
    public void PondUsesAThreeSecondCycleWithoutSlowingOtherSprites()
    {
        SceneFrames frames = NewFrames();
        SceneEntity pond = new("pond", "../Icons/pond.png", "item", new(0, 0, 112, 89), true);
        SceneEntity fountain = pond with { Id = "fountain", Icon = "../Icons/fountain.png" };
        Dictionary<string, SimulationEffect> effects = [];
        frames.Set([pond], effects, 0, 1);
        frames.Draw(0);
        Rectangle? start = frames.Sprites[0].Source;
        Assert.That(frames.Delay, Is.EqualTo(375));
        frames.Set([pond], effects, 374, 1);
        Assert.That(frames.Draw(374), Is.False);
        Assert.That(frames.Delay, Is.EqualTo(1));
        for (int time = 375; time <= 3000; time += 375)
        {
            Assert.That(frames.Draw(time), Is.True);
            Assert.That(frames.Sprites[0].Source == start, Is.EqualTo(time == 3000));
        }

        frames.Set([pond, fountain], effects, 3000, 1);
        frames.Draw(3000);
        Assert.That(frames.Delay, Is.EqualTo(125));
        Assert.That(frames.Draw(3125), Is.True);
        Assert.That(frames.Sprites[0].Source, Is.EqualTo(start));
    }

    [TestCase("鸭", "玉米")]
    [TestCase("鸡", "小麦")]
    public async Task FullFeedingSequencePlaysOnOneTextureAtEightFps(string name, string food)
    {
        WorldDrop animal = world.Spawn("desktop", new(name, 1), .2, .4,
            JsonSerializer.Serialize(new AnimalState(720, Fullness: 30, Age: 2)));
        world.Produce(first.Name, "feed", [], [new(food, 1)]);
        Dictionary<string, SimulationEffect> effects = [];
        SimulationWorld.Instance.EffectPlayed += Record;
        try
        {
            await world.InteractAsync(first.Name, animal.Id, food);
            SceneFrames frames = NewFrames();
            SceneEntity entity = Visual(Current(animal));
            frames.Set([entity], effects, 37, 1);
            effects.Clear();
            frames.Draw(37);
            Sprite start = frames.Sprites.Single();
            int size = start.Texture.Width / 4;
            for (int i = 0; i < 8; i++)
            {
                int time = 37 + i * 125;
                frames.Set([entity], effects, time, 1);
                frames.Draw(time);
                Sprite pose = frames.Sprites.Single();
                Assert.That(pose.Texture, Is.SameAs(start.Texture));
                Assert.That(pose.Source, Is.EqualTo(new Rectangle(i % 4 * size, (2 + i / 4) * size, size, size)));
                Assert.That(pose.Bounds, Is.EqualTo(start.Bounds));
                Assert.That(frames.Draw(time + 124), Is.False);
                Assert.That(frames.Delay, Is.EqualTo(1));
            }
            frames.Draw(1037);
            Assert.That(frames.Sprites.Single().Source, Is.Not.EqualTo(new Rectangle(3 * size, 3 * size, size, size)));
        }
        finally { SimulationWorld.Instance.EffectPlayed -= Record; }

        void Record(SimulationEffect effect) => effects[effect.Id] = effect;
    }

    [TestCase(1f)]
    [TestCase(1.25f)]
    [TestCase(1.5f)]
    public void AnimalDimensionsStayFixedAcrossFractionalPositions(float dpi)
    {
        SceneFrames frames = NewFrames();
        Dictionary<string, SimulationEffect> effects = [];
        Size? original = null;
        for (int i = 0; i < 16; i++)
        {
            SceneEntity duck = new("duck", "../Icons/duck-adult.png", "animal", new(100 + i * .17f, 120 + i * .21f, 49, 32), true);
            frames.Set([duck], effects, i * 125, dpi);
            frames.Draw(i * 125);
            Size size = frames.Sprites[0].Bounds.Size;
            original ??= size;
            Assert.That(size, Is.EqualTo(original));
        }
    }

    [Test]
    public async Task FeedingAndWalkingUseDifferentFramesAndNeverSnapTheAnimal()
    {
        WorldDrop duck = world.Spawn("desktop", new("鸭", 1), .2, .4);
        world.Produce(first.Name, "feed", [], [new("玉米", 1)]);
        SceneFrames frames = NewFrames();
        Dictionary<string, SimulationEffect> effects = [];
        SimulationWorld.Instance.EffectPlayed += Record;
        try
        {
            await world.InteractAsync(first.Name, duck.Id, "玉米");
            frames.Set([Visual(Current(duck))], effects, 0, 1);
            frames.Draw(0);
            Sprite feeding = frames.Sprites.Single();
            frames.Draw(125);
            Assert.That(feeding.Source, Is.Not.EqualTo(frames.Sprites.Single().Source));
            frames.Draw(900);
            WorldDrop moved = world.MoveDrop(Current(duck), .281, .424);
            effects[duck.Id] = new(duck.Id, "desktop", "walk", [], true);
            frames.Set([Visual(moved)], effects, 910, 1);
            frames.Draw(910);
            Assert.That(frames.Sprites[0].Bounds, Is.EqualTo(feeding.Bounds));
            frames.Draw(1320);
            Assert.That(frames.Sprites[0].Bounds.Left, Is.InRange(feeding.Bounds.Left + 30, feeding.Bounds.Left + 60));
            frames.Draw(1810);
            Assert.That(frames.Sprites[0].FlipX, Is.True);
            Assert.That(frames.Sprites[0].Bounds.Left, Is.EqualTo(feeding.Bounds.Left + 97).Within(1));
        }
        finally { SimulationWorld.Instance.EffectPlayed -= Record; }

        void Record(SimulationEffect effect) => effects[effect.Id] = effect;
    }

    [Test]
    public void TilesSharePhysicalEdgesAndPlantFoliageStaysRootedAboveThePot()
    {
        SceneFrames frames = NewFrames();
        SceneEntity floor = new("tile", "../Icons/wood-floor.png", "ground", new(117, 136, 48, 48), true);
        SceneEntity neighbor = floor with { Id = "next", Area = new(165, 136, 48, 48) };
        SceneEntity plant = new("pot", "../Icons/wheat-stage3.png", "plant", new(120, 125, 58, 46), true, 3);
        frames.Set([floor, neighbor, plant], new Dictionary<string, SimulationEffect>(), 0, 1.33f);
        frames.Draw(0);
        Sprite[] scene = frames.Sprites;
        Assert.That(scene[0].Bounds.Right, Is.EqualTo(scene[1].Bounds.Left));
        Assert.That(scene[2].Bounds.Bottom, Is.EqualTo(Math.Round((125 + 8) * 1.33)));
        Assert.That(scene[2].Bounds.Left + scene[2].Bounds.Width / 2f, Is.EqualTo(149 * 1.33).Within(.5));
        Assert.That(scene[2].Z, Is.GreaterThan(scene[0].Z));
        Sprite original = scene[2];
        Assert.That(frames.Draw(450), Is.True);
        Assert.That(scene[2].Bounds, Is.EqualTo(original.Bounds));
        Assert.That(scene[2].Source, Is.Not.EqualTo(original.Source));
        frames.Set([], new Dictionary<string, SimulationEffect>(), 900, 1);
        frames.Draw(900);
        Assert.That(frames.Sprites, Is.Empty);
        Assert.That(frames.Delay, Is.EqualTo(Timeout.Infinite));
    }

    [TestCase(1f)]
    [TestCase(1.33f)]
    [TestCase(2.75f)]
    public void EveryCropStageDrawsOverItsOwnPotAndKeepsItsRootAtTheWateringPoint(float dpi)
    {
        SceneFrames frames = NewFrames();
        List<SceneEntity> plants = [];
        foreach (string vessel in new[] { InteractionRules.Pot, InteractionRules.HydroPot })
        foreach (Crop crop in InteractionRules.Crops.Values)
        {
            if (crop.Cultivation.Supports(vessel) == false) continue;
            for (int stage = 0; stage < 3; stage++)
            {
                PotState state = new(crop.Seed, Stage: stage, Water: stage * 50);
                plants.Add(Visual(new($"{vessel}-{crop.Asset}-{stage}", "desktop", vessel, 1, .314, .441, JsonSerializer.Serialize(state))));
            }
        }
        frames.Set(plants, new Dictionary<string, SimulationEffect>(), 0, dpi);
        Assert.That(frames.Draw(0), Is.True);
        Sprite[] firstFrame = [.. frames.Sprites];
        Assert.That(firstFrame, Has.Length.EqualTo(plants.Count * 3));
        Assert.That(frames.Draw(125), Is.True);
        for (int i = 0; i < plants.Count; i++)
        {
            SceneEntity plant = plants[i];
            int index = 3 * i;
            Sprite body = firstFrame[index], surface = firstFrame[index + 1], foliage = firstFrame[index + 2];
            RectangleF area = plant.Area;
            Assert.That(body.Bounds, Is.EqualTo(Pixels(area.Left + 3, area.Top, area.Right - 3, area.Bottom)));
            Assert.That(surface.Bounds, Is.EqualTo(Pixels(area.Left, area.Top, area.Right, area.Bottom)));
            Assert.That(foliage.Bounds.Bottom, Is.EqualTo(MathF.Round((area.Top + 8) * dpi)), plant.Id);
            Assert.That(foliage.Source!.Value.Height, Is.EqualTo(foliage.Texture.Height - plant.Trim));
            Assert.That(frames.Sprites[index], Is.EqualTo(body));
            Assert.That(frames.Sprites[index + 1], Is.EqualTo(surface));
            Assert.That(frames.Sprites[index + 2].Bounds, Is.EqualTo(foliage.Bounds));
            if (foliage.Texture.Width > foliage.Source.Value.Width)
                Assert.That(frames.Sprites[index + 2].Source, Is.Not.EqualTo(foliage.Source), plant.Id);
            for (int layer = index; layer < index + 3; layer++)
            {
                Assert.That(firstFrame[layer].Id, Is.EqualTo(plant.Id));
                Assert.That(firstFrame[layer].Z, Is.EqualTo(-3));
                Assert.That(firstFrame[layer].HitBox, Is.Null);
            }
        }

        Rectangle Pixels(float left, float top, float right, float bottom) =>
            Rectangle.FromLTRB((int)MathF.Round(left * dpi), (int)MathF.Round(top * dpi),
                (int)MathF.Round(right * dpi), (int)MathF.Round(bottom * dpi));
    }

    [TestCase(InteractionRules.Pot)]
    [TestCase(InteractionRules.HydroPot)]
    public void EmptyPotsShareSurfacesUntilWaterChangesAndLeaveNoFoliageAfterHarvest(string vessel)
    {
        SceneFrames frames = NewFrames();
        Dictionary<string, SimulationEffect> effects = [];
        WorldDrop drop = new("pot", "desktop", vessel, 1, .2, .4);
        SceneEntity Pot(PotState pot) => Visual(drop with { Data = JsonSerializer.Serialize(pot) });
        SceneEntity dry = Pot(new(Water: 0));
        frames.Set([dry, dry with { Id = "second" }], effects, 0, 1);
        frames.Draw(0);
        Assert.That(frames.Sprites, Has.Length.EqualTo(4));
        Assert.That(frames.Delay, Is.EqualTo(Timeout.Infinite));
        SpriteTexture body = frames.Sprites[0].Texture, surface = frames.Sprites[1].Texture;
        Assert.That(frames.Sprites[2].Texture, Is.SameAs(body));
        Assert.That(frames.Sprites[3].Texture, Is.SameAs(surface));
        frames.Set([Pot(new(Water: 100)), dry with { Id = "second" }], effects, 0, 1);
        Assert.That(frames.Draw(0), Is.True);
        Assert.That(frames.Sprites[1].Texture, Is.Not.SameAs(surface));
        Assert.That(frames.Sprites[3].Texture, Is.SameAs(surface));
        Assert.That(frames.Draw(125), Is.False);
        frames.Set([Pot(new("小麦种子", Stage: 3))], effects, 125, 1);
        frames.Draw(125);
        Assert.That(frames.Sprites, Has.Length.EqualTo(3));
        Assert.That(frames.Sprites[0].Texture, Is.SameAs(body));
        frames.Set([dry], effects, 250, 1);
        frames.Draw(250);
        Assert.That(frames.Sprites, Has.Length.EqualTo(2));
        Assert.That(frames.Sprites[1].Texture, Is.SameAs(surface));
        Assert.That(frames.Delay, Is.EqualTo(Timeout.Infinite));
    }

    static SceneFrames NewFrames() => new(Path.Combine(TestContext.CurrentContext.TestDirectory,
        "TestPlugin", "Alife.Function.VirtualWorld", "Resources"));

    static SceneEntity Visual(WorldDrop drop)
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        SimulationItem item = simulation.GetItem(drop.Name);
        PotVisual? pot = simulation.VisualPot(drop);
        return new(drop.Id, simulation.RenderIcon(drop), item.Kind,
            SimulationWorld.DesktopBounds(drop, item, new(1200, 800)), drop.Quantity == 1, pot?.Trim ?? 0, pot);
    }
}
