using System.Text.Json;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NAudio.Wave;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public void AudioOnlyUsesVisibleSceneAndNeverReplaysMutedEvents()
    {
        TestPlayer player = new();
        using SceneAudio audio = new(storage, player);
        audio.OnScreenChanged(true);
        audio.Effect("desktop", "place");
        audio.Display("desktop");
        audio.Effect("mine", "stone");
        audio.SetSources("desktop", [new("duck", SoundTrack.Animal)]);
        long now = Environment.TickCount64;
        Assert.That(player.Sounds, Is.Empty);
        audio.Ambience(now + 5000);
        audio.Ambience(now + 10000);
        Assert.That(player.Sounds, Is.EqualTo(new[] { ("duck", .18f) }));
        audio.Display("mine");
        Assert.That(player.Active, Is.Empty);
        audio.SetSources("mine", [new("drip")]);
        audio.SetLevels(new(0, 21));
        audio.Effect("mine", "stone");
        audio.OnScreenChanged(false);
        audio.Ambience(now + 500000);
        audio.OnScreenChanged(true);
        audio.SetLevels(new(30, 0));
        audio.Ambience(now + 600000);
        Assert.That(player.Sounds, Has.Count.EqualTo(1));
        for (int i = 0; i < 50; i++) audio.Effect("mine", "stone");
        audio.Effect("mine", "collect");
        Assert.That(player.Sounds, Is.EqualTo(new[] { ("duck", .18f), ("stone", .30f) }));
        audio.OnScreenChanged(false);
        Assert.That(player.Active, Is.Empty);
        using SceneAudio reloaded = new(storage, new TestPlayer());
        Assert.That(reloaded.Levels, Is.EqualTo(new SoundLevels(30, 0)));
        audio.Dispose();
        Assert.That(player.Disposed, Is.True);
    }

    [Test]
    public void MachinesFollowVisibleInstancesAndDoNotRestartOnRefresh()
    {
        TestPlayer player = new();
        using SceneAudio audio = new(storage, player);
        audio.OnScreenChanged(true);
        audio.Display("desktop");
        WorldDrop firstMill = world.Spawn("desktop", new("风车", 1), .3, .4);
        WorldDrop secondMill = world.Spawn("desktop", new("风车", 1), .4, .4);
        WorldDrop fan = world.Spawn("desktop", new("电风扇", 1), .5, .4);
        void Sync(params WorldDrop[] drops) => audio.SetSources("desktop", SimulationWorld.Instance.Soundscape("desktop", drops));

        Sync(firstMill, secondMill, fan);
        Sync(firstMill, fan);
        audio.Effect("desktop", "water");
        Assert.That(player.Sounds.Select(entry => entry.Sound), Is.EquivalentTo(new[] { "windmill", "fan", "water" }));
        Sync(fan);
        Assert.That(player.Active, Is.EquivalentTo(new[] { SoundTrack.Fan, SoundTrack.Action }));
        audio.SetLevels(new(36, 0));
        Assert.That(player.Active, Is.EquivalentTo(new[] { SoundTrack.Action }));
        audio.SetLevels(new());
        audio.OnScreenChanged(false);
        Assert.That(player.Active, Is.Empty);
        audio.OnScreenChanged(true);
        Assert.That(player.Active, Is.EquivalentTo(new[] { SoundTrack.Fan }));
        audio.Display(null);
        Sync(firstMill);
        Assert.That(player.Active, Is.Empty);
        audio.Display("desktop");
        Sync(firstMill);
        audio.Display("mine");
        Assert.That(player.Active, Is.Empty);
    }

    [Test]
    public void AllSpeciesCallOnTheirOwnWithoutChorusing()
    {
        TestPlayer player = new();
        using SceneAudio audio = new(storage, player);
        audio.OnScreenChanged(true);
        audio.Display("desktop");
        WorldDrop[] animals = InteractionRules.Livestock.Keys.Concat(InteractionRules.WildlifeFood.Keys)
            .Select(name => world.Spawn("desktop", new(name, 1), .3, .4)).ToArray();
        HashSet<SceneSound> calls = SimulationWorld.Instance.Soundscape("desktop", animals);
        Assert.That(calls.Count, Is.EqualTo(animals.Length));
        foreach (SceneSound sound in calls)
        {
            Assert.That(sound.Track, Is.EqualTo(SoundTrack.Animal));
            Assert.That(File.Exists(Clip(sound.Name)), Is.True);
        }
        audio.SetSources("desktop", calls);
        long now = Environment.TickCount64;
        for (int i = 1; i <= animals.Length; i++)
        {
            audio.Ambience(now + i * 10000);
            audio.Ambience(now + i * 10000);
            Assert.That(player.Sounds, Has.Count.EqualTo(i));
        }
        Assert.That(player.Sounds.Select(s => s.Sound), Is.EquivalentTo(calls.Select(sound => sound.Name)));
        audio.SetSources("desktop", []);
        Assert.That(player.Active, Is.Empty);
    }

    [Test]
    public void CaughtDeadAndStackedAnimalsStayQuiet()
    {
        WorldDrop hen = world.Spawn("desktop", new("鸡", 1), .3, .4, JsonSerializer.Serialize(new AnimalState(60, Health: 0)));
        WorldDrop fox = world.Spawn("desktop", new("狐狸", 1), .4, .4, "trap");
        WorldDrop sheep = world.Spawn("desktop", new("羊", 2), .7, .2);
        Assert.That(SimulationWorld.Instance.Soundscape("desktop", [hen, fox, sheep]), Is.Empty);
    }

    [TestCase("management:forest", "birds")]
    [TestCase("management:mine", "drip")]
    [TestCase("management:beach", "surf")]
    public void NaturalAmbienceNeedsVisibleEntities(string scene, string sound)
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        Assert.That(simulation.Soundscape(scene, []), Is.Empty);
        Assert.That(simulation.Soundscape(scene, world.Drops.Where(d => d.WorldId == scene).ToArray()).Select(s => s.Name),
            Does.Contain(sound));
    }

    [TestCase("织布机", "loom")]
    [TestCase("灶台", "sizzle")]
    [TestCase("石磨", "grind")]
    public void ProductionStopsMakingNoiseWhenFinished(string name, string sound)
    {
        WorldDrop station = world.Spawn("desktop", new(name, 1), .5, .3);
        WorldDrop working = station with { Data = """{"Item":"成品","RemainingSeconds":20}""" };
        WorldDrop finished = station with { Data = """{"Item":"成品","RemainingSeconds":0}""" };
        SimulationWorld simulation = SimulationWorld.Instance;
        Assert.That(simulation.Soundscape("desktop", [station]), Is.Empty);
        Assert.That(simulation.Soundscape("desktop", [working]).Single().Name, Is.EqualTo(sound));
        Assert.That(simulation.Soundscape("desktop", [finished]), Is.Empty);
    }

    [Test]
    public void SceneClipsAreShortMonoPcm()
    {
        foreach (string file in Directory.EnumerateFiles(Path.GetDirectoryName(Clip("water"))!, "*.wav"))
        {
            using WaveFileReader reader = new(file);
            Assert.That(reader.WaveFormat.Encoding, Is.EqualTo(WaveFormatEncoding.Pcm));
            Assert.That(reader.WaveFormat.Channels, Is.EqualTo(1));
            Assert.That(reader.TotalTime.TotalSeconds, Is.InRange(.1, 5.3));
        }
    }

    static string Clip(string name) => Path.Combine(TestContext.CurrentContext.TestDirectory, "TestPlugin",
        SimulationWorld.PluginId, "Resources", "Sounds", name + ".wav");

    sealed class TestPlayer : IScenePlayer
    {
        public List<(string Sound, float Gain)> Sounds { get; } = [];
        public HashSet<SoundTrack> Active { get; } = [];
        public bool Disposed { get; private set; }

        public void Play(SceneSound sound, float gain)
        {
            Active.Add(sound.Track);
            Sounds.Add((sound.Name, gain));
        }

        public void Stop(SoundTrack track) => Active.Remove(track);
        public void Dispose() => Disposed = true;
    }
}
