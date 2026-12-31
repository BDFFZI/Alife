using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.VirtualWorld;

public partial class WorldTests
{
    [Test]
    public void EditCommitsChangesAndPublishesOneBatchAfterSaving()
    {
        List<IReadOnlyList<WorldEntityChange>> batches = [];
        world.EntitiesChanged += batches.Add;
        WorldDrop machine = world.Spawn(WorldPlatform.Desktop, new("装置", 1), .2, .2);
        WorldDrop material = world.Spawn(WorldPlatform.Desktop, new("材料", 2), .5, .5);
        Assert.That(batches[0].Single(), Is.EqualTo(new WorldEntityChange(null, machine)));
        batches.Clear();
        bool saved = world.TryEditWorld([new(machine, "完成", Position: (.25, .32)), new(material, QuantityDelta: -1)], new WorldSpawn("产物", 3));
        Assert.That(saved, Is.True);
        IReadOnlyList<WorldEntityChange> batch = batches.Single();
        Assert.That(batch, Has.Count.EqualTo(3));
        Assert.That(batch[0].After!.Data, Is.EqualTo("完成"));
        Assert.That((batch[0].After!.X, batch[0].After!.Y), Is.EqualTo((.25, .32)));
        Assert.That(batch[1].After!.Quantity, Is.EqualTo(1));
        Assert.That(batch[2].After!.Quantity, Is.EqualTo(3));
        Assert.That(batch.Select(change => change.After), Is.EquivalentTo(world.Drops));
        WorldDrop remaining = batch[1].After!;
        Assert.That(world.TryEditWorld([new(remaining, QuantityDelta: -1)]), Is.True);
        Assert.That(batches.Last().Single(), Is.EqualTo(new WorldEntityChange(remaining, null)));
        Assert.That(world.Drops, Does.Not.Contain(remaining));
    }

    [Test]
    public void ConcurrentEditsCanOnlySpendOnePortionOnce()
    {
        WorldDrop source = world.Spawn(WorldPlatform.Desktop, new("原料", 1), .1, .2);
        WorldDrop left = world.Spawn(WorldPlatform.Desktop, new("装置", 1), .4, .2);
        WorldDrop right = world.Spawn(WorldPlatform.Desktop, new("装置", 1), .7, .2);
        int wins = 0;
        Parallel.ForEach(new[] { left, right }, target => {
            if (world.TryEditWorld([new(target, "完成"), new(source, QuantityDelta: -1)]))
                Interlocked.Increment(ref wins);
        });
        Assert.That(wins, Is.EqualTo(1));
        Assert.That(world.Drops.Count(d => d.Data == "完成"), Is.EqualTo(1));
        Assert.That(world.Drops, Does.Not.Contain(source));
    }

    [Test]
    public void StaleCrossWorldDuplicateOverdrawnAndFullEditsDoNotCommit()
    {
        WorldDrop source = world.Spawn(WorldPlatform.Desktop, new("来源", 1), .2, .2);
        WorldDrop original = world.Spawn(WorldPlatform.Desktop, new("材料", 2), .5, .5);
        WorldDrop other = world.Spawn("home:" + first.Name, new("材料", 2), .5, .5);
        WorldDrop current = world.MoveDrop(original, .4, .4);
        int batches = 0;
        world.EntitiesChanged += _ => batches++;
        WorldEdit change = new(source, "更新", Position: (.4, .7));
        Assert.Throws<InvalidOperationException>(() => world.TryEditWorld([change, new(current, Position: (2, .2))]));
        Assert.That(world.TryEditWorld([change, new(original, QuantityDelta: -1)]), Is.False);
        Assert.That(world.TryEditWorld([change, new(other, QuantityDelta: -1)]), Is.False);
        Assert.That(world.TryEditWorld([change, change]), Is.False);
        Assert.That(world.TryEditWorld([change, new(current, QuantityDelta: -3)]), Is.False);
        Assert.That(world.TryEditWorld([change, new(current, QuantityDelta: -2)],
            Enumerable.Repeat(new WorldSpawn("产物", 1), 100).ToArray()), Is.False);
        Assert.That(batches, Is.Zero);
        Assert.That(world.Drops, Is.EquivalentTo(new[] { source, current, other }));
    }
}
