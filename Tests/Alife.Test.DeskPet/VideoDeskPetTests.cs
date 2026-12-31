using Alife.Function.DeskPet;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Numerics;
using System.Text.Json.Nodes;
using System.Reflection;
using System.Runtime.CompilerServices;
using Alife.Foundation;
using Alife.Framework;
using Microsoft.Extensions.DependencyInjection;

namespace Alife.Test.DeskPet;

public class VideoDeskPetTests
{
    [OneTimeSetUp]
    public void InitializeStorage()
    {
        ServiceCollection services = new();
        services.AddAlifeFoundation<PetWindowTests.TestFoundation>();
        services.BuildServiceProvider().InitAlifeFoundation();
    }

    [Test]
    public void CatalogReadsChineseNamesAndRejectsConflictingOrUnsafeFolders()
    {
        string document = "说明\r\n```json\r\n[" +
            """{"Name":"真央","Size":100,"Sha256":"00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff"}""" +
            "]\r\n```\r\n";
        OnlinePetPack pack = OnlinePetPack.ReadCatalog(document).Single();
        Assert.That(pack.Name, Is.EqualTo("真央"));
        Assert.Throws<InvalidDataException>(() => OnlinePetPack.ReadCatalog(document.Replace("真央", "../真央")));
        string duplicate = JsonSerializer.Serialize(new[] { pack with { Name = "拉菲A" }, pack with { Name = "拉菲a" } });
        Assert.Throws<InvalidDataException>(() => OnlinePetPack.ReadCatalog($"```json\n{duplicate}\n```"));
        Assert.Throws<InvalidDataException>(() => OnlinePetPack.ReadCatalog("无目录"));
    }

    [Test]
    public void OfficialPackUpdatesByZipHashAndReplacesLocalEdits()
    {
        OnlinePetPack pack = new("小猫", 100, new string('a', 64));
        DirectoryInfo directory = Directory.CreateTempSubdirectory("Alife-Pet-");
        try
        {
            DirectoryInfo root = directory.CreateSubdirectory("Packs");
            string local = root.CreateSubdirectory(pack.Name).FullName;
            string custom = root.CreateSubdirectory("我的小猫").FullName;
            string video = Path.Combine(local, "待机.webm");
            File.WriteAllText(video, "本地修改");
            File.WriteAllText(Path.Combine(local, "旧动作.webm"), "旧动作");
            File.WriteAllText(Path.Combine(custom, "待机.webm"), "自定义");
            Assert.That(pack.NeedsUpdate(root.FullName), Is.True);

            DirectoryInfo staging = root.CreateSubdirectory(".download");
            File.WriteAllText(Path.Combine(staging.CreateSubdirectory(pack.Name).FullName, "待机.webm"), "官方新版");
            pack.Commit(root.FullName, staging.FullName, update: true);
            Assert.That(File.ReadAllText(video), Is.EqualTo("官方新版"));
            Assert.That(File.Exists(Path.Combine(local, "旧动作.webm")), Is.False);
            Assert.That(File.ReadAllText(Path.Combine(custom, "待机.webm")), Is.EqualTo("自定义"));

            File.WriteAllText(video, "再次修改");
            Assert.That((pack with { Sha256 = pack.Sha256.ToUpperInvariant() }).NeedsUpdate(root.FullName), Is.False);
            Assert.That((pack with { Sha256 = new string('b', 64) }).NeedsUpdate(root.FullName), Is.True);
        }
        finally { directory.Delete(true); }
    }

    [Test]
    public void FailedVersionWriteRestoresOriginalPack()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("Alife-Pet-");
        try
        {
            OnlinePetPack pack = new("小猫", 100, new string('a', 64));
            DirectoryInfo root = directory.CreateSubdirectory("Packs");
            string video = Path.Combine(root.CreateSubdirectory(pack.Name).FullName, "待机.webm");
            File.WriteAllText(video, "原来的视频");
            DirectoryInfo staging = root.CreateSubdirectory(".download");
            staging.CreateSubdirectory(pack.Name);
            directory.CreateSubdirectory("versions.json");
            Assert.That(() => pack.Commit(root.FullName, staging.FullName, update: true),
                Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(File.ReadAllText(video), Is.EqualTo("原来的视频"));
        }
        finally { directory.Delete(true); }
    }

    [TestCase(null)]
    [TestCase("../越界.webm")]
    [TestCase("子目录/待机.webm")]
    [TestCase("CON.png")]
    [TestCase("运行.exe")]
    [TestCase("待机.WEBM")]
    [TestCase("manifest.json")]
    public void DownloadRequiresIntactFlatArchiveAndLoadablePack(string? extra)
    {
        DirectoryInfo staging = Directory.CreateTempSubdirectory("Alife-Pet-");
        try
        {
            string zip = Path.Combine(staging.FullName, ".download");
            using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                using (Stream video = archive.CreateEntry("待机.webm").Open())
                    video.Write([0x1A, 0x45, 0xDF, 0xA3]);
                if (extra != null)
                {
                    using StreamWriter writer = new(archive.CreateEntry(extra).Open());
                    writer.Write("""{"Interactions":{"move":"缺失.webm"}}""");
                }
            }
            byte[] bytes = File.ReadAllBytes(zip);
            OnlinePetPack pack = new("小猫", bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
            if (extra != null)
            {
                Assert.Throws<InvalidDataException>(() => pack.Extract(zip, staging.FullName));
                Assert.That(File.Exists(Path.Combine(staging.FullName, "越界.webm")), Is.False);
                return;
            }
            OnlinePetPack damaged = pack with { Sha256 = new string('0', 64) };
            Assert.Throws<InvalidDataException>(() => damaged.Extract(zip, staging.FullName));
            Assert.That(staging.GetDirectories(), Is.Empty);
            pack.Extract(zip, staging.FullName);
            Assert.That(VideoDeskPetPack.Load(staging.FullName, "小猫").Animations["idle"].File, Is.EqualTo("待机.webm"));
            Assert.ThrowsAsync<IOException>(() => pack.InstallAsync(staging.FullName));
        }
        finally { staging.Delete(true); }
    }

    [Test]
    public void SpeechUsesEightStepsPerSecondAndOpensWiderOnSustainedSound()
    {
        float[] pcm = new float[16000];
        pcm.AsSpan(2000, 2000).Fill(.03f);
        pcm.AsSpan(4000, 2000).Fill(.075f);
        pcm.AsSpan(6000, 6000).Fill(-.2f);
        pcm.AsSpan(12000, 2000).Fill(.085f);
        Assert.That(PlaySpeech(pcm), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 4, 3, 0 }));
    }

    [Test]
    public void SpeechIgnoresNoiseAndSoftensIsolatedPeaksIncludingThePartialTail()
    {
        float[] pcm = new float[8001];
        pcm.AsSpan(0, 2000).Fill(.012f);
        pcm.AsSpan(4000, 2000).Fill(.7f);
        pcm[^1] = .7f;
        Assert.That(PlaySpeech(pcm), Is.EqualTo(new[] { 0, 0, 2, 0, 2 }));
    }

    [Test]
    public void SpeechHoldsBetweenBlocksAndStopsWithoutReplayingQueuedSound()
    {
        MouthSequence mouth = new();
        float[] block = new float[2000];
        Array.Fill(block, .2f);
        mouth.Enqueue(block);
        Assert.That(mouth.TryUpdate(out int level), Is.True);
        Assert.That(level, Is.EqualTo(2));
        for (int i = 0; i < 10; i++)
        {
            Assert.That(mouth.TryUpdate(out level), Is.False);
            Assert.That(level, Is.EqualTo(2));
        }

        mouth.Enqueue(block);
        mouth.Enqueue([]);
        Assert.That(mouth.TryUpdate(out level), Is.True);
        Assert.That(level, Is.Zero);
        mouth.Enqueue(block);
        mouth.TryUpdate(out level);
        Assert.That(level, Is.EqualTo(2));
    }

    static IEnumerable<int> PlaySpeech(float[] pcm)
    {
        MouthSequence mouth = new();
        foreach (float[] block in pcm.Chunk(2000))
        {
            mouth.Enqueue(block);
            mouth.TryUpdate(out int level);
            yield return level;
        }
    }

    [Test]
    public void MouthIsOptionalAndUsesAnImageRelativeToThePack()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            Assert.That(VideoDeskPetPack.Load(root, "fixture").Mouth, Is.Null);
            string image = AddMouthImage(folder);
            File.WriteAllText(Path.Combine(folder, "manifest.json"), """{"Mouth":{"File":"嘴型.png","X":117,"Y":78}}""");
            VideoDeskPetPack pack = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(new Uri(pack.MouthUri!).LocalPath, Is.EqualTo(image));
            Assert.That(pack.Mouth!.Amplitude, Is.EqualTo(1));
        });
    }

    [Test]
    public void MouthRequiresValidCoordinatesAmplitudeAndPngInsideThePack()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            string image = AddMouthImage(folder);
            VideoDeskPetPack Load(string file = "嘴型.png", int x = 0, int y = 0, float amplitude = 1)
            {
                JsonObject mouth = new() { ["File"] = file, ["X"] = x, ["Y"] = y, ["Amplitude"] = amplitude };
                File.WriteAllText(Path.Combine(folder, "manifest.json"), new JsonObject { ["Mouth"] = mouth }.ToJsonString());
                return VideoDeskPetPack.Load(root, "fixture");
            }
            Assert.That(Load(amplitude: 2).Mouth!.Amplitude, Is.EqualTo(2));
            Assert.Throws<InvalidDataException>(() => Load("../嘴型.png"));
            Assert.Throws<InvalidDataException>(() => Load("待机.webm"));
            Assert.Throws<InvalidDataException>(() => Load(x: -1));
            Assert.Throws<InvalidDataException>(() => Load(y: 240));
            Assert.Throws<InvalidDataException>(() => Load(amplitude: 2.1f));
            Assert.Throws<InvalidDataException>(() => Load(amplitude: -.1f));
            using (FileStream stream = File.OpenWrite(image)) stream.SetLength(1024 * 1024 + 1);
            Assert.Throws<InvalidDataException>(() => Load());
            File.WriteAllBytes(image, [1]);
            Assert.Throws<InvalidDataException>(() => Load());
        });
    }

    [TestCase("戳击", "戳击")]
    [TestCase("抚摸", "抚摸")]
    [TestCase("戳击", "抚摸")]
    public void TwoGesturesWithinTwoSecondsNotifyImmediatelyAndOnlyOnce(string first, string next)
    {
        InteractionCombo combo = new();
        long second = Stopwatch.Frequency;
        long gap = second * 8 / 5;
        Assert.That(combo.Record(first, 0, new(15, 80)), Is.Null);
        combo.ClearIfExpired(gap);
        Assert.That(combo.Record(next, gap, new(64, 22)), Does.Contain($"2 次（屏幕像素坐标），依次是{first}（触点 (15, 80)）、{next}（触点 (64, 22)）"));
        Assert.That(combo.Record(first, gap, default), Is.Null);
    }

    [TestCase("戳击")]
    [TestCase("抚摸")]
    public void FivePointsExpireTwoSecondsAfterTheLastGesture(string action)
    {
        InteractionCombo combo = new();
        long second = Stopwatch.Frequency;
        Assert.That(combo.Record(action, 0, default), Is.Null);
        Assert.That(combo.Record("拖拽", second, default), Is.Null);
        combo.ClearIfExpired(3 * second);
        Assert.That(combo.Record("提起", 3 * second, default), Is.Null);
        Assert.That(combo.Record("撞晕", 3 * second, default), Does.Contain("2 次（屏幕像素坐标），依次是提起（桌宠中心 (0, 0)）、撞晕"));
    }

    [TestCase("撞晕")]
    [TestCase("摔倒")]
    [TestCase("吃文件")]
    public void SixPointActionNotifiesImmediatelyAndOnlyOnce(string action)
    {
        InteractionCombo combo = new();
        Assert.That(combo.Record(action, 0, default), Does.Contain($"1 次（屏幕像素坐标），依次是{action}（桌宠中心"));
        Assert.That(combo.Record("放下", 0, default), Is.Null);
    }

    [Test]
    public void SixthPointJustBeforeExpiryNotifiesImmediately()
    {
        InteractionCombo combo = new();
        long timeout = 2 * Stopwatch.Frequency;
        combo.Record("提起", 0, default);
        combo.Record("戳击", 0, default);
        Assert.That(combo.Record("放下", 0, default), Is.Null);
        combo.ClearIfExpired(timeout - 1);
        Assert.That(combo.Record("提起", timeout - 1, default), Does.Contain("4 次（屏幕像素坐标），依次是提起"));
    }

    [Test]
    public void EachInteractionRestartsTheTimerAndExcessPointsDoNotCarryOver()
    {
        InteractionCombo combo = new();
        long second = Stopwatch.Frequency;
        combo.Record("戳击", 0, default);
        Assert.That(combo.Record("拖拽", second, default), Is.Null);
        combo.ClearIfExpired(3 * second - 1);
        Assert.That(combo.Record("撞晕", 3 * second - 1, default), Does.Contain("3 次（屏幕像素坐标），依次是戳击（触点 (0, 0)）、拖拽（桌宠中心 (0, 0)）、撞晕"));
        Assert.That(combo.Record("提起", 3 * second, default), Is.Null);
    }

    [Test]
    public void RecycledFileBelongsOnlyToItsOwnInteraction()
    {
        InteractionCombo combo = new();
        Assert.That(combo.Record("提起", 0, new(-112.4f, 256)), Is.Null);
        string? summary = combo.Record("吃文件", 1, new(80, 109.8f), "猫咪、星星 01.png");
        Assert.That(summary, Does.Contain("提起（桌宠中心 (-112, 256)）、吃文件（桌宠中心 (80, 110)，已移入回收站的文件名为 \"猫咪、星星 01.png\"）"));
        Assert.That(combo.Record("摔倒", 2, new(22, 110)), Does.Not.Contain("猫咪"));
    }

    [Test]
    public void DragCountsTheFirstMoveAndAcuteCornersButNotRightAnglesOrJitter()
    {
        VideoDeskPetPhysics pet = Physics();
        pet.Grab(new(620, 454));
        Assert.That(pet.Drag(new(620, 454), .15f), Is.False);
        Assert.That(pet.IsTapCandidate, Is.False);
        Assert.That(pet.Drag(new(640, 454), .02f), Is.True);
        Assert.That(pet.Drag(new(660, 454), .02f), Is.False);
        Assert.That(pet.Drag(new(660, 474), .02f), Is.False);
        Assert.That(pet.Drag(new(659, 473), .02f), Is.False);
        Assert.That(pet.Drag(new(640, 464), .02f), Is.True);
        Assert.That(pet.Drag(new(620, 454), .02f), Is.False);
    }

    [Test]
    public void ConsecutiveMotionsWaitForTheirOwnPlaybackEvenWithTheSameName()
    {
        ClipPlayback playback = new();
        Task first = playback.PlayMotion("挥手");
        Task second = playback.PlayMotion("比心");
        Task third = playback.PlayMotion("比心");
        int wave = playback.Revision;
        Assert.That(playback.Clip, Is.EqualTo("挥手"));
        Assert.That(first.IsCompleted, Is.False);
        playback.Finish(wave, "比心", false);
        Assert.That(first.IsCompleted, Is.False);
        playback.Finish(wave, "挥手", false);
        Assert.That(first.IsCompletedSuccessfully, Is.True);
        Assert.That(second.IsCompleted, Is.False);

        int heart = playback.Revision;
        Assert.That(playback.Clip, Is.EqualTo("比心"));
        playback.Finish(heart, "比心", false);
        Assert.That(second.IsCompletedSuccessfully, Is.True);
        Assert.That(playback.Clip, Is.EqualTo("比心"));
        playback.Finish(heart, "比心", false);
        Assert.That(third.IsCompleted, Is.False);
        playback.Finish(playback.Revision, "比心", false);
        Assert.That(third.IsCompletedSuccessfully, Is.True);
        Assert.That(playback.Clip, Is.Null);
    }

    [Test]
    public void CancellingActionsPreservesPlayingAndQueuedExpressions()
    {
        ClipPlayback playback = new();
        Dictionary<string, string> actions = new() { ["挥手"] = "挥手.webm" };
        Task happy = playback.PlayMotion("开心");
        Task wave = playback.PlayMotion("挥手");
        int revision = playback.Revision;
        playback.CancelMotions(actions);
        Assert.That(wave.IsCompletedSuccessfully, Is.True);
        Assert.That(happy.IsCompleted, Is.False);
        Assert.That(playback.Revision, Is.EqualTo(revision));
        playback.Finish(revision, "开心", false);
        Task again = playback.PlayMotion("挥手");
        Task angry = playback.PlayMotion("生气");
        playback.CancelMotions(actions);
        Assert.That(again.IsCompletedSuccessfully, Is.True);
        Assert.That(playback.Clip, Is.EqualTo("生气"));
        Assert.That(angry.IsCompleted, Is.False);
        playback.Finish(playback.Revision, "生气", false);
        Assert.That(angry.IsCompletedSuccessfully, Is.True);
    }

    [Test]
    public void InteractionReleasesAllMotionWaitersAndIgnoresLateEnd()
    {
        ClipPlayback playback = new();
        Task first = playback.PlayMotion("挥手");
        Task second = playback.PlayMotion("比心");
        int wave = playback.Revision;
        playback.PlayFunction("@按键");
        playback.Interrupt("poke");
        Assert.That(first.IsCompletedSuccessfully && second.IsCompletedSuccessfully, Is.True);
        playback.Finish(wave, "挥手", false);
        Assert.That(playback.Clip, Is.EqualTo("poke"));
        playback.Finish(playback.Revision, "poke", false);
        Assert.That(playback.Clip, Is.Null);
    }

    [Test]
    public void FailedMotionReleasesTheNextOneBeforePendingFunctionFeedback()
    {
        ClipPlayback playback = new();
        Task failed = playback.PlayMotion("挥手");
        Task next = playback.PlayMotion("比心");
        playback.PlayFunction("@鼠标");
        playback.PlayFunction("@键盘");
        playback.Finish(playback.Revision, "挥手", true);
        Assert.ThrowsAsync<InvalidDataException>(async () => await failed);
        Assert.That(next.IsCompleted, Is.False);
        Assert.That(playback.Clip, Is.EqualTo("比心"));
        playback.Finish(playback.Revision, "比心", false);
        Assert.That(next.IsCompletedSuccessfully, Is.True);
        Assert.That(playback.Clip, Is.EqualTo("@键盘"));
    }

    [Test]
    public void FunctionVideosAreSharedByNameAndCannotBeSelectedAsCustomMotions()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            foreach (string file in new[] { "敲键盘.webm", "微笑.webm", "移动.webm" })
                File.Copy(Path.Combine(folder, "待机.webm"), Path.Combine(folder, file));
            string path = Path.Combine(folder, "manifest.json");
            File.WriteAllText(path, """{"Interactions":{"move":"移动.webm"},"Functions":{"PressKey":"敲键盘.webm","我的函数":"敲键盘.webm"},"Motions":{"笑":"微笑.webm"}}""");
            VideoDeskPetPack pack = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(pack.Animations.Keys, Is.EquivalentTo(new[] { "idle", "move", "@敲键盘.webm", "笑" }));
            Assert.That(pack.FunctionClips["presskey"], Is.EqualTo(pack.FunctionClips["我的函数"]));
            Assert.That(pack.Motions!.Keys, Is.EquivalentTo(new[] { "笑" }));
            File.WriteAllText(path, """{"Functions":{"Foo":"敲键盘.webm"},"Motions":{"敲键盘":"敲键盘.webm"}}""");
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
        });
    }

    [Test]
    public void IconTrackOnlyNeedsChangesInTimeOrder()
    {
        WithPack(root => {
            string directory = Path.Combine(root, "fixture");
            File.Copy(Path.Combine(directory, "待机.webm"), Path.Combine(directory, "吃文件.webm"));
            string manifest = Path.Combine(directory, "manifest.json");
            File.WriteAllText(manifest, """{"Interactions":{"eat":"吃文件.webm"},"FileIcon":[[167,2,3,10,10],[800]]}""");
            Assert.That(VideoDeskPetPack.Load(root, "fixture").FileIcon, Has.Length.EqualTo(2));
            foreach (string track in new[] { "[[2],[1]]", "[[0,0,0,241,100]]", "[[100,0,0]]", "[[-1]]" })
            {
                File.WriteAllText(manifest, "{\"Interactions\":{\"eat\":\"吃文件.webm\"},\"FileIcon\":" + track + "}");
                Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            }
        });
    }

    static VideoDeskPetPhysics Physics() =>
        new(new RectangleF(0, 0, 800, 600), new RectangleF(24, 20, 72, 150),
            new Vector2(560, 430), static _ => true);
    static void Advance(VideoDeskPetPhysics pet, Action? inspect = null)
    {
        for (int i = 0; i < 600 && !pet.IsResting; i++)
        {
            pet.Step(.0125f);
            inspect?.Invoke();
        }
    }

    [TestCase(1200, 0)]
    [TestCase(-1200, 0)]
    [TestCase(0, -1800)]
    [TestCase(720, 960)]
    [TestCase(5000, 0)]
    public void FastThrowFallsOnceWhileStillSliding(int x, int y)
    {
        VideoDeskPetPhysics pet = new(new(0, 0, 3000, 3000), new(0, 0, 80, 80), new(1400, 1400), static _ => true);
        pet.Grab(new(1440, 1440));
        pet.Drag(new(1460, 1440), .02f);
        pet.Release(new(x, y), false);
        for (int i = 0; i < 200 && pet.State == "airborne"; i++)
        {
            Assert.That(pet.ThrowReaction, Is.Null);
            Assert.That(pet.Velocity.Length(), Is.GreaterThan(80));
            pet.Step(.016f);
        }
        Assert.That(pet.State, Is.EqualTo("fall"));
        Assert.That(pet.ThrowReaction, Is.EqualTo("fall"));
        Assert.That(pet.FacingLeft, Is.EqualTo(x < 0));
        Assert.That(pet.Velocity.Length(), Is.InRange(75f, 80f));
        Vector2 start = pet.Position;
        for (int i = 0; i < 50; i++)
        {
            pet.Step(.025f);
            Assert.That(pet.ThrowReaction, Is.Null);
        }
        Assert.That(Vector2.Distance(start, pet.Position), Is.InRange(26f, 30f));
        Assert.That(pet.Velocity, Is.EqualTo(Vector2.Zero));
        Assert.That(pet.State, Is.EqualTo("fall"));
        pet.FinishThrowReaction();
        Assert.That(pet.IsResting, Is.True);
    }

    [TestCase(1199, true, 0)]
    [TestCase(1200, false, 1)]
    public void SlowerThrowOrMissingFallClipReturnsToIdle(int speed, bool hasFall, int expected)
    {
        VideoDeskPetPhysics pet = new(new(0, 0, 2000, 1000), new(0, 0, 80, 80), new(500, 300), _ => hasFall);
        pet.Grab(new(540, 340));
        pet.Drag(new(570, 340), .02f);
        pet.Release(new(speed, 0), false);
        int falls = 0;
        Advance(pet, () => {
            if (pet.ThrowReaction == "fall") falls++;
            Assert.That(pet.State, Is.AnyOf("airborne", "idle"));
        });
        Assert.That(falls, Is.EqualTo(expected));
        Assert.That(pet.IsResting, Is.True);
    }

    [Test]
    public void CatchingFastThrowCancelsFallAndNextThrowUsesItsOwnSpeed()
    {
        VideoDeskPetPhysics pet = new(new(0, 0, 3000, 1000), new(0, 0, 80, 80), new(500, 300), static _ => true);
        pet.Grab(new(540, 340));
        pet.Drag(new(570, 340), .02f);
        pet.Release(new(1700, 0), false);
        pet.Step(.04f);
        Vector2 hand = pet.Position + new Vector2(40, 40);
        pet.Grab(hand);
        pet.Drag(hand + new Vector2(15, 0), .02f);
        pet.Release(new(550, 0), false);
        Advance(pet, () => Assert.That(pet.ThrowReaction, Is.Null));
        Assert.That(pet.IsResting, Is.True);
    }

    [Test]
    public void SlowGlancingBounceDoesNotCancelFastThrowFall()
    {
        VideoDeskPetPhysics pet = new(new(0, 0, 2000, 800), new(0, 0, 80, 80), new(500, 10), static _ => true);
        pet.Grab(new(540, 50));
        pet.Drag(new(570, 50), .02f);
        pet.Release(new(1500, -160), false);
        for (int i = 0; i < 100 && pet.State == "airborne"; i++) pet.Step(.02f);
        Assert.That(pet.Velocity.Y, Is.Positive);
        Assert.That(pet.State, Is.EqualTo("fall"));
    }

    [Test]
    public void FallIsAnOptionalSystemVideo()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            File.Copy(Path.Combine(folder, "待机.webm"), Path.Combine(folder, "摔倒.webm"));
            string manifest = Path.Combine(folder, "manifest.json");
            File.WriteAllText(manifest, """{"Interactions":{"fall":"摔倒.webm"}}""");
            Assert.That(VideoDeskPetPack.Load(root, "fixture").Animations["fall"].File, Is.EqualTo("摔倒.webm"));
            File.WriteAllText(manifest, """{"Motions":{"fall":"摔倒.webm"}}""");
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
        });
    }

    [Test]
    public void FastThrowHitsWallBouncesAndSettlesAfterDizzy()
    {
        var pet = Physics();
        Assert.That(pet.Grab(new Vector2(620, 454)), Is.True);
        pet.Drag(new Vector2(680, 350), .1f);
        pet.Release(new Vector2(1800, -420), false);
        Assert.That(pet.State, Is.EqualTo("airborne"));
        int impacts = 0;
        bool sawDizzy = false, sawReflection = false;
        Advance(pet, () => {
            Assert.That(pet.ThrowReaction, Is.Not.EqualTo("fall"));
            if (pet.ThrowReaction == "dizzy")
            {
                impacts++;
                Assert.That(pet.State, Is.EqualTo("dizzy"));
            }
            if (pet.State == "dizzy" && pet.Velocity == Vector2.Zero) pet.FinishThrowReaction();
            sawDizzy |= pet.State == "dizzy";
            sawReflection |= pet.Velocity.X < 0;
            Assert.That(pet.Position.X + 96, Is.LessThanOrEqualTo(800.01f));
            Assert.That(pet.Position.Y + 170, Is.LessThanOrEqualTo(600.01f));
        });
        Assert.Multiple(() => {
            Assert.That(sawReflection, Is.True);
            Assert.That(impacts, Is.EqualTo(1));
            Assert.That(sawDizzy, Is.True);
            Assert.That(pet.State, Is.EqualTo("idle"));
            Assert.That(pet.Position.Y, Is.LessThan(325));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public void GentleOrCancelledDragDoesNotThrowOrBecomeDizzy(bool cancelled)
    {
        var pet = Physics();
        pet.Grab(new Vector2(620, 454));
        pet.Drag(new Vector2(525, 310), .1f);
        pet.Release(cancelled ? new Vector2(1200, -900) : new Vector2(100, 120), cancelled);
        Assert.That(pet.State, Is.EqualTo("idle"));
        Advance(pet, () => Assert.That(pet.State, Is.Not.EqualTo("dizzy")));
        Assert.That(pet.State, Is.EqualTo("idle"));
    }

    [Test]
    public void SlowImpactReflectsWithoutDizziness()
    {
        VideoDeskPetPhysics pet = Physics();
        pet.Grab(new(620, 454));
        pet.Drag(new(640, 454), .045f);
        pet.Release(new(480, 0), false);
        Assert.That(pet.State, Is.EqualTo("airborne"));
        bool reflected = false;
        Advance(pet, () => {
            reflected |= pet.Velocity.X < 0;
            Assert.That(pet.ThrowReaction, Is.Null);
        });
        Assert.That(reflected, Is.True);
    }

    [Test]
    public void TapDoesNotRepositionThePet()
    {
        var pet = Physics();
        Vector2 before = pet.Position;
        pet.Grab(new Vector2(630, 464));
        pet.Drag(new Vector2(631, 463), .05f);
        pet.Release(Vector2.Zero, false);
        Assert.That(pet.IsResting, Is.True);
        Assert.That(pet.Position, Is.EqualTo(before));
    }

    [Test]
    public void HorizontalThrowLosesSpeedWithoutFalling()
    {
        var pet = Physics();
        pet.Grab(new Vector2(620, 454));
        pet.Drag(new Vector2(400, 250), .1f);
        var start = pet.Position;
        pet.Release(new Vector2(-600, 0), false);
        Assert.That(pet.State, Is.EqualTo("airborne"));
        pet.Step(.04f);
        Assert.That(pet.Velocity.X, Is.EqualTo(-600 * Math.Exp(-2.25 * .04)).Within(.01));
        Advance(pet);
        Assert.That(pet.Position.Y, Is.EqualTo(start.Y));
        Assert.That(pet.Velocity, Is.EqualTo(Vector2.Zero));
    }

    [Test]
    public void OscillationsPlayShakeAndReturnToGrabWithoutReleasing()
    {
        VideoDeskPetPhysics pet = Physics();
        pet.Grab(new(620, 454));
        for (int i = 0; i < 5; i++) pet.Drag(new(i % 2 == 0 ? 650 : 590, 454), .045f);
        Assert.That(pet.State, Is.EqualTo("shake"));
        for (int i = 0; i < 10; i++) pet.Drag(new(650, 454), .05f);
        Assert.That(pet.State, Is.EqualTo("grabbed"));
    }

    [Test]
    public void FifthQuickReversalTriggersDizzinessOnceWhileHeld()
    {
        VideoDeskPetPhysics pet = Physics();
        pet.Grab(new(620, 454));
        pet.Drag(new(650, 454), .06f);
        for (int turn = 1; turn <= 7; turn++)
        {
            pet.Drag(new(turn % 2 == 0 ? 650 : 590, 454), .06f);
            Assert.That(pet.ShakeDizzyTriggered, Is.EqualTo(turn == 5));
        }
        Assert.That(pet.State, Is.EqualTo("dizzy"));
        Assert.That(pet.IsGrabbed, Is.True);
    }

    [TestCase(529, false)]
    [TestCase(531, true)]
    public void DizzinessDependsOnSpeedAtTheEdge(float launchSpeed, bool dizzy)
    {
        VideoDeskPetPhysics pet = Physics();
        pet.Grab(new(620, 454));
        pet.Drag(new(644, 454), .045f);
        // 还剩 120 个逻辑像素到右边缘，撞击时速度比初速低 270。
        pet.Release(new(launchSpeed, 0), false);
        for (int i = 0; i < 60 && pet.Velocity.X > 0; i++) pet.Step(.0125f);
        Assert.That(pet.Velocity.X, Is.LessThan(0));
        Assert.That(pet.ThrowReaction == "dizzy", Is.EqualTo(dizzy));
    }

    [Test]
    public void ShortPressDoesNotStartHoldAndSlowReleaseDoesNotToss()
    {
        var pet = new VideoDeskPetPhysics(new(0, 0, 800, 600), new(24, 20, 72, 150),
            new(350, 200), static _ => true);
        var initial = pet.Position;
        pet.Grab(new(410, 224));
        pet.Drag(new(411, 224), .04f);
        Assert.That(pet.IsTapCandidate, Is.True);
        pet.Release(Vector2.Zero, false);
        Assert.That(pet.State, Is.EqualTo("idle"));
        Assert.That(pet.Position, Is.EqualTo(initial));
        pet.Grab(new(410, 224));
        pet.Drag(new(445, 250), .015f);
        Assert.That(pet.State, Is.EqualTo("grabbed"));
        for (int i = 0; i < 10; i++) pet.Drag(new(445, 250), .025f);
        Assert.That(pet.State, Is.EqualTo("grabbed"));
        var releasedAt = pet.Position;
        pet.Release(new(120, 100), false);
        Assert.That(pet.State, Is.EqualTo("idle"));
        Assert.That(pet.Position, Is.EqualTo(releasedAt));
        Assert.That(pet.State, Is.EqualTo("idle"));
    }

    [TestCase(1, 0)]
    [TestCase(-1, 0)]
    [TestCase(0, 1)]
    [TestCase(0, -1)]
    public void AirResistanceIsSymmetricAndSettlesInPlace(int x, int y)
    {
        var pet = new VideoDeskPetPhysics(new(0, 0, 3000, 3000), new(0, 0, 80, 80),
            new(1300, 1300), static _ => true);
        pet.Grab(new(1340, 1320));
        pet.Drag(new(1350, 1320), .10f);
        var initial = pet.Position;
        var axis = new Vector2(x, y);
        pet.Release(axis * 900, false);
        Assert.That(pet.State, Is.EqualTo("airborne"));
        Advance(pet, () => Assert.That(pet.State, Is.AnyOf("airborne", "idle")));
        var offset = pet.Position - initial;
        Assert.That(Vector2.Dot(axis, offset), Is.InRange(391f, 394f));
        Assert.That(Vector2.Dot(new Vector2(y, -x), offset), Is.EqualTo(0f).Within(.001));
        Assert.That(pet.IsResting, Is.True);
    }

    static string AddMouthImage(string folder)
    {
        string path = Path.Combine(folder, "嘴型.png");
        File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        return path;
    }

    static string MakePack()
    {
        var path = Path.Combine(Path.GetTempPath(), "Alife-Animated-Pack-Test-" + Guid.NewGuid().ToString("N"));
        var pack = Directory.CreateDirectory(Path.Combine(path, "fixture")).FullName;
        File.WriteAllBytes(Path.Combine(pack, "待机.webm"), [0x1a, 0x45, 0xdf, 0xa3]);
        return path;
    }
    static void WithPack(Action<string> test)
    {
        string root = MakePack();
        try { test(root); }
        finally { RemovePack(root); }
    }
    static void RemovePack(string root)
    {
        string folder = Path.Combine(root, "fixture");
        File.Delete(Path.Combine(folder, "manifest.json"));
        File.Delete(Path.Combine(folder, "嘴型.png"));
        foreach (string video in Directory.EnumerateFiles(folder, "*.webm")) File.Delete(video);
        Directory.Delete(folder);
        Directory.Delete(root);
    }

    [TestCase(40, 30)]
    [TestCase(70, 100)]
    [TestCase(75, 160)]
    public void DragPreservesPickedPointThroughLiftAndHold(int x, int y)
    {
        VideoDeskPetPhysics pet = Physics();
        Vector2 contact = new(x, y);
        Vector2 pointer = pet.Position + contact;
        pet.Grab(pointer);
        for (int i = 0; i < 30; i++)
        {
            if (i < 15) pointer -= new Vector2(3, 4);
            pet.Drag(pointer, .016f);
            Assert.That(pointer - pet.Position, Is.EqualTo(contact));
        }
    }

    [Test]
    public void StationaryHoldReleasesDirectlyToIdle()
    {
        VideoDeskPetPhysics pet = Physics();
        pet.Grab(new(610, 470));
        pet.Drag(new(610, 470), .13f);
        Assert.That(pet.State, Is.EqualTo("grabbed"));
        pet.Release(Vector2.Zero, false);
        Assert.That(pet.IsResting, Is.True);
    }

    [Test]
    public void GrippingLowerLimitsTheFreeSwingForTheSamePointerPath()
    {
        float SwingAt(float y)
        {
            VideoDeskPetPhysics pet = Physics();
            Vector2 point = pet.Position + new Vector2(60, y);
            pet.Grab(point);
            pet.Drag(point - new Vector2(75, 0), .03f);
            return pet.Sway;
        }
        Assert.That(SwingAt(95), Is.EqualTo(SwingAt(20) * .5f).Within(.001f));
        Assert.That(SwingAt(170), Is.Zero);
    }

    [Test]
    public void SwayTrailsTheHandThenDecaysWithoutAnotherSwing()
    {
        VideoDeskPetPhysics pet = Physics();
        pet.Grab(new(620, 454));
        pet.Drag(new(684, 454), .04f);
        Assert.That(pet.Sway, Is.LessThan(-.5f));
        pet.Drag(new(604, 454), .04f);
        Assert.That(pet.Sway, Is.GreaterThan(.5f));
        for (int i = 0; i < 24; i++)
        {
            float before = pet.Sway;
            pet.Drag(new(604, 454), .02f);
            Assert.That(pet.Sway, Is.InRange(0, before));
        }
        Assert.That(pet.Sway, Is.LessThan(.01f));
    }

    [Test]
    public void SteadyDragReturnsToAnimatedHoldBeforeMouseStops()
    {
        VideoDeskPetPhysics pet = Physics();
        Vector2 point = new(620, 454);
        pet.Grab(point);
        for (int i = 1; i <= 100; i++)
        {
            point.X -= 5;
            pet.Drag(point, .02f);
            if (i == 6) Assert.That(pet.Sway, Is.GreaterThan(.15f));
            if (i >= 50) Assert.That(Math.Abs(pet.Sway), Is.LessThan(.01f));
        }
        Assert.That(pet.State, Is.EqualTo("grabbed"));
        Assert.That(pet.Position.X, Is.EqualTo(60));
        pet.Drag(point + new Vector2(25, 0), .02f);
        Assert.That(pet.Sway, Is.LessThan(-.2f));
    }

    [Test]
    public void AlternatingPointerAndTimerTicksDoNotFreezeTheHeldAnimation()
    {
        VideoDeskPetPhysics pet = Physics();
        Vector2 point = new(620, 454);
        pet.Grab(point);
        for (int i = 1; i <= 200; i++)
        {
            if (i % 2 == 0) point.X -= 5;
            pet.Drag(point, .01f);
            if (i > 100) Assert.That(Math.Abs(pet.Sway) * 5, Is.LessThan(.4f));
        }
    }

    [Test]
    public void ReversingAtACornerMovesImmediately()
    {
        VideoDeskPetPhysics pet = Physics();
        pet.Grab(new(620, 454));
        pet.Drag(new(799, 599), .1f);
        Vector2 corner = pet.Position;
        pet.Drag(new(797, 596), .016f);
        Assert.That(pet.Position, Is.EqualTo(corner - new Vector2(2, 3)));
    }

    [TestCase(-1, 0)]
    [TestCase(1, 0)]
    [TestCase(0, -1)]
    [TestCase(0, 1)]
    [TestCase(-1, -1)]
    public void DizzyAlwaysFacesFrontWhileMomentumReflects(int x, int y)
    {
        VideoDeskPetPhysics pet = new(new(0, 0, 800, 800), new(0, 0, 80, 80), new(360, 360), static _ => true);
        Vector2 direction = Vector2.Normalize(new(x, y));
        pet.Grab(new(400, 400));
        pet.Drag(new Vector2(400, 400) + direction * 30, .1f);
        pet.Release(direction * 1900, false);
        Assert.That(pet.FacingLeft, Is.EqualTo(x < 0));
        for (int i = 0; i < 60 && pet.State == "airborne"; i++) pet.Step(.01f);
        Assert.That(pet.State, Is.EqualTo("dizzy"));
        Assert.That(pet.ThrowReaction, Is.EqualTo("dizzy"));
        Assert.That(Vector2.Dot(pet.Velocity, direction), Is.Negative);
        Assert.That(pet.FacingLeft, Is.False);
        Vector2 impact = pet.Position;
        for (int i = 0; i < 25; i++) pet.Step(.01f);
        Assert.That(Vector2.Dot(pet.Position - impact, direction), Is.Negative);
        Assert.That(pet.FacingLeft, Is.False);
        Assert.That(pet.State, Is.EqualTo("dizzy"));
        pet.FinishThrowReaction();
        Assert.That(pet.State, Is.EqualTo("idle"));
        Assert.That(pet.Velocity, Is.EqualTo(Vector2.Zero));
    }

    [TestCase(0, -48, 0)]
    [TestCase(0, 48, 0)]
    [TestCase(1, -48, 0)]
    [TestCase(-1, -48, 0)]
    [TestCase(48, 0, -1)]
    [TestCase(-48, 0, 1)]
    public void SwayRequiresHorizontalMotionAndTrailsTheHand(int dx, int dy, int expected)
    {
        VideoDeskPetPhysics pet = new(new(0, 0, 800, 800), new(0, 0, 80, 80), new(360, 360), static _ => true);
        pet.Grab(new(400, 370));
        pet.Drag(new(400 + dx, 370 + dy), .025f);
        Assert.That(pet.SwayDirection, Is.EqualTo(expected));
    }

    [Test]
    public void MoveMirrorsHorizontallyAndKeepsDirectionWhenMovingVertically()
    {
        VideoDeskPetPhysics pet = Physics();
        pet.SetPosition(pet.Position - new Vector2(30, 0));
        Assert.That(pet.FacingLeft, Is.True);
        pet.SetPosition(pet.Position - new Vector2(0, 10));
        Assert.That(pet.FacingLeft, Is.True);
        pet.SetPosition(pet.Position + new Vector2(20, 0));
        Assert.That(pet.FacingLeft, Is.False);
    }

    [Test]
    public void ReloadReadsEditedMotionMapWithoutRewritingThePack()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            string manifest = Path.Combine(folder, "manifest.json");
            VideoDeskPetPack original = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(File.Exists(manifest), Is.False);
            File.Copy(Path.Combine(folder, "待机.webm"), Path.Combine(folder, "点头.webm"));
            const string content = """{"Motions":{"点头":"点头.webm"}}""";
            File.WriteAllText(manifest, content);
            Assert.That(original.Motions, Is.Null);
            VideoDeskPetPack updated = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(updated.Motions!.Keys, Is.EquivalentTo(new[] { "点头" }));
            Assert.That(updated.Animations["点头"].File, Is.EqualTo("点头.webm"));
            Assert.That(File.ReadAllText(manifest), Is.EqualTo(content));
            File.WriteAllText(manifest, "{}");
            Assert.That(VideoDeskPetPack.Load(root, "fixture").Animations.Keys, Is.EquivalentTo(new[] { "idle" }));
        });
    }

    [Test]
    public void LoadsIndependentPackAndCapturesPortableUrls()
    {
        WithPack(root => {
            var pack = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(pack.Animations.Keys, Is.EquivalentTo(new[] { "idle" }));
            Assert.That(pack.Size.Width, Is.EqualTo(240));
            Uri video = new(pack.Animations["idle"].VideoUri!);
            Assert.That(video.IsFile, Is.True);
            Assert.That(video.LocalPath, Is.EqualTo(Path.Combine(root, "fixture", "待机.webm")));
            Assert.That(pack.Motions, Is.Null);
        });
    }

    [Test]
    public void OnlyIdleIsImplicitAndInteractionFilesCanBeRenamedOrShared()
    {
        WithPack(root => {
            string directory = Path.Combine(root, "fixture");
            foreach (string file in new[] { "眩晕.webm", "别碰我.webm", "滑翔.webm" })
                File.Copy(Path.Combine(directory, "待机.webm"), Path.Combine(directory, file));
            Assert.That(VideoDeskPetPack.Load(root, "fixture").Animations.Keys, Is.EquivalentTo(new[] { "idle" }));
            File.Move(Path.Combine(directory, "待机.webm"), Path.Combine(directory, "休息.webm"));
            File.WriteAllText(Path.Combine(directory, "manifest.json"),
                """{"Interactions":{"idle":"休息.webm","poke":"别碰我.webm","move":"滑翔.webm","airborne":"滑翔.webm"}}""");
            VideoDeskPetPack pack = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(pack.Animations["idle"].File, Is.EqualTo("休息.webm"));
            Assert.That(pack.Animations["poke"].File, Is.EqualTo("别碰我.webm"));
            Assert.That(pack.Animations["move"], Is.SameAs(pack.Animations["airborne"]));
            Assert.That(pack.Animations.ContainsKey("dizzy"), Is.False);
        });
    }

    [TestCase("tease", "待机.webm")]
    [TestCase("放下", "待机.webm")]
    [TestCase("poke", "../待机.webm")]
    [TestCase("eat", "不存在.webm")]
    public void RejectsUndefinedInteractionsAndInvalidBindings(string action, string file)
    {
        WithPack(root => {
            JsonObject node = new() { ["Interactions"] = new JsonObject { [action] = file } };
            File.WriteAllText(Path.Combine(root, "fixture", "manifest.json"), node.ToJsonString());
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
        });
    }

    [Test]
    public void MissingDizzyVideoStillReportsTheImpact()
    {
        VideoDeskPetPhysics pet = new(new(0, 0, 800, 600), new(24, 20, 72, 150), new(560, 430), static clip => clip == "fall");
        pet.Grab(new(600, 470));
        pet.Drag(new(635, 470), .03f);
        pet.Release(new(2000, 0), false);
        Assert.That(pet.State, Is.EqualTo("airborne"));
        int impacts = 0;
        Advance(pet, () => {
            Assert.That(pet.ThrowReaction, Is.Not.EqualTo("fall"));
            if (pet.ThrowReaction == "dizzy") impacts++;
            Assert.That(pet.State, Is.AnyOf("airborne", "idle"));
        });
        Assert.That(impacts, Is.EqualTo(1));
        Assert.That(pet.IsResting, Is.True);
    }

    [Test]
    public void PublishedPackSplitsEmotionsWithoutRewritingItsManifest()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            string path = Path.Combine(folder, "manifest.json");
            const string manifest = """{"Motions":{"开心":"笑.webm","挥手":"手.webm"},"IdleMotions":["开心","挥手"]}""";
            foreach (string file in new[] { "笑.webm", "手.webm" })
                File.Copy(Path.Combine(folder, "待机.webm"), Path.Combine(folder, file));
            File.WriteAllText(path, manifest);
            VideoDeskPetPack pack = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(pack.Expressions!.Keys, Is.EquivalentTo(new[] { "开心" }));
            Assert.That(pack.Motions!.Keys, Is.EquivalentTo(new[] { "挥手" }));
            Assert.That(pack.Animations["开心"].File, Is.EqualTo("笑.webm"));
            Assert.That(pack.Animations["挥手"].File, Is.EqualTo("手.webm"));
            Assert.That(File.ReadAllText(path), Is.EqualTo(manifest));
        });
    }

    [Test]
    public void CustomExpressionsAndMotionsRespectExplicitGroupsAndRejectConflicts()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            string path = Path.Combine(folder, "manifest.json");
            foreach (string file in new[] { "笑.webm", "跳.webm" })
                File.Copy(Path.Combine(folder, "待机.webm"), Path.Combine(folder, file));
            File.WriteAllText(path, """{"Expressions":{"窃喜":"笑.webm"},"Motions":{"欢呼":"跳.webm"},"IdleMotions":["窃喜","欢呼"]}""");
            VideoDeskPetPack pack = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(pack.Expressions!.Keys, Is.EquivalentTo(new[] { "窃喜" }));
            Assert.That(pack.Motions!.Keys, Is.EquivalentTo(new[] { "欢呼" }));
            File.WriteAllText(path, """{"Expressions":{"窃喜":"笑.webm"},"Motions":{"窃喜":"跳.webm"}}""");
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            File.WriteAllText(path, """{"Expressions":{"窃喜":"笑.webm"},"Motions":{"跳":"笑.webm"}}""");
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            File.WriteAllText(path, """{"Expressions":{"poke":"笑.webm"}}""");
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
        });
    }

    [Test]
    public void IdleChoicesMustBeUniqueCustomMotionNames()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            File.Copy(Path.Combine(folder, "待机.webm"), Path.Combine(folder, "困.webm"));
            string path = Path.Combine(folder, "manifest.json");
            File.WriteAllText(path, """{"Motions":{"犯困":"困.webm"},"IdleMotions":["犯困"]}""");
            Assert.That(VideoDeskPetPack.Load(root, "fixture").IdleMotions, Is.EqualTo(new[] { "犯困" }));
            File.WriteAllText(path, """{"Motions":{"犯困":"困.webm"},"IdleMotions":["犯困","犯困"]}""");
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            File.WriteAllText(path, """{"IdleMotions":["idle"]}""");
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
        });
    }

    [Test]
    public void ContactUsesNearestReachableSideAndKeepsTheVerticalAnchor()
    {
        VideoDeskPetPhysics pet = Physics();
        Vector2 contact = new(22, 112);
        PointF target = new(400, 300);
        Size size = new(120, 180);
        Assert.That(pet.PlanContact(target, contact, size), Is.EqualTo((new Vector2(378, 188), false)));
        pet.SetPosition(new(20, 300));
        Assert.That(pet.PlanContact(target, contact, size), Is.EqualTo((new Vector2(302, 188), true)));
        Assert.That(pet.PlanContact(target, contact, size, p => p.X > target.X && p.Y == 278),
            Is.EqualTo((new Vector2(378, 188), false)));
        Assert.That(pet.PlanContact(target, contact, size, p => p.Y > 300), Is.Null);
        Assert.That(pet.PlanContact(new(1, 300), contact, size), Is.EqualTo((new Vector2(-21, 188), false)));
        Assert.That(pet.PlanContact(new(799, 300), contact, size), Is.EqualTo((new Vector2(701, 188), true)));
        Assert.That(pet.PlanContact(new(100, 50), contact, size), Is.Null);
        Assert.That(pet.PlanContact(new(100, 599), contact, size), Is.Null);
        Assert.That(pet.PlanContact(new(-1, 300), contact, size), Is.Null);
    }

    [Test]
    public void TargetedMotionOnlyCompletesOnItsOwnEndAndCancelsOnInterrupt()
    {
        ClipPlayback playback = new();
        Task first = playback.PlayMotion(":target", true);
        int revision = playback.Revision;
        Assert.That(playback.TargetMirror, Is.True);
        playback.Interrupt();
        Assert.That(first.IsCanceled, Is.True);
        Task second = playback.PlayMotion(":target", false);
        playback.Finish(revision, ":target", false);
        Assert.That(second.IsCompleted, Is.False);
        Assert.That(playback.TargetMirror, Is.False);
        playback.Finish(playback.Revision, ":target", false);
        Assert.That(second.IsCompletedSuccessfully, Is.True);
        Assert.That(playback.TargetMirror, Is.Null);
        Task failed = playback.PlayMotion(":target", true);
        playback.Finish(playback.Revision, ":target", true);
        Assert.ThrowsAsync<InvalidDataException>(async () => await failed);
    }

    [Test]
    public void TargetedMotionRequiresMoveAndOneInCanvasContactWithoutAutomaticReplay()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            File.Copy(Path.Combine(folder, "待机.webm"), Path.Combine(folder, "浇水.webm"));
            File.Copy(Path.Combine(folder, "待机.webm"), Path.Combine(folder, "待机2.webm"));
            string manifest = Path.Combine(folder, "manifest.json");
            const string json = """
                {
                  "Interactions":{"move":"待机.webm"},
                  "TargetedMotions":{"WaterPlant":{"File":"浇水.webm","X":44,"Y":224}}
                }
                """;
            File.WriteAllText(manifest, json);
            VideoDeskPetPack pack = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(pack.Animations[":WaterPlant"].File, Is.EqualTo("浇水.webm"));
            Assert.That(pack.FunctionClips, Is.Empty);
            File.WriteAllText(manifest, json.Replace("\"X\":44,", ""));
            Assert.Throws<JsonException>(() => VideoDeskPetPack.Load(root, "fixture"));
            foreach (string invalid in new[] { json.Replace("\"move\"", "\"poke\""), json.Replace("44", "-1"),
                json.Replace("224", "241"),
                json.Replace("\"TargetedMotions\"", "\"Functions\":{\"waterplant\":\"待机2.webm\"},\"TargetedMotions\"") })
            {
                File.WriteAllText(manifest, invalid);
                Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            }
        });
    }

    [Test]
    public void PoseClipsAreSeparateFromFunctionsAndExpressions()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            foreach (string file in new[] { "浇水.webm", "坐下.webm", "休息.webm", "起身.webm" })
                File.Copy(Path.Combine(folder, "待机.webm"), Path.Combine(folder, file));
            string manifest = Path.Combine(folder, "manifest.json");
            const string json = """
                {
                  "Functions": { "WaterPlant": "浇水.webm" },
                  "Poses": {
                    "SitDown": {
                      "Enter": "坐下.webm", "Loop": "休息.webm", "Exit": "起身.webm",
                      "Top": 50, "Height": 160, "Hitbox": [70, 30, 100, 160]
                    }
                  }
                }
                """;
            File.WriteAllText(manifest, json);
            VideoDeskPetPack pack = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(pack.FunctionClips["WaterPlant"], Is.EqualTo("@浇水.webm"));
            Assert.That(pack.Animations.Keys, Is.EquivalentTo(new[] { "idle", "@浇水.webm", "#坐下.webm", "#休息.webm", "#起身.webm" }));
            Assert.That(pack.Motions, Is.Null);
            foreach (string invalid in new[] { json.Replace("160", "0"), json.Replace("50,", "81,"),
                json.Replace("70,", "-1,"), json.Replace("起身.webm", "缺少.webm"), json.Replace("休息.webm", "浇水.webm") })
            {
                File.WriteAllText(manifest, invalid);
                Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            }
        });
    }

    [Test]
    public void PerformanceManifestRegistersSlotClipsAndRequiresMove()
    {
        WithPack(root => {
            string folder = Path.Combine(root, "fixture");
            foreach (string file in new[] { "移动.webm", "左.webm", "右.webm" })
                File.Copy(Path.Combine(folder, "待机.webm"), Path.Combine(folder, file));
            string manifest = Path.Combine(folder, "manifest.json");
            File.WriteAllText(manifest, """
                {
                  "Interactions": { "move": "移动.webm" },
                  "Performances": {
                    "抱抱": {
                      "Count": 2,
                      "Slots": {
                        "1": { "File": "左.webm", "X": 130, "Y": 224, "Mirror": false },
                        "2": { "File": "右.webm", "X": 350, "Y": 221, "Mirror": true }
                      }
                    }
                  }
                }
                """);
            VideoDeskPetPack pack = VideoDeskPetPack.Load(root, "fixture");
            Assert.That(pack.Animations.Keys, Does.Contain("/抱抱/1").And.Contain("/抱抱/2"));
            Assert.That(pack.Performances["抱抱"].Slots[2].File, Is.EqualTo("右.webm"));
            Assert.That(pack.Performances["抱抱"].Slots[2].X, Is.EqualTo(350));
            Assert.That(pack.Performances["抱抱"].Slots[2].Y, Is.EqualTo(221));
            Assert.That(pack.Performances["抱抱"].Slots[2].Mirror, Is.True);
            File.WriteAllText(manifest, """
                {"Performances":{"抱抱":{"Count":2,"Slots":{"1":{"File":"左.webm","X":0,"Y":0},"2":{"File":"右.webm","X":0,"Y":0}}}}}
                """);
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            File.WriteAllText(manifest, """
                {"Interactions":{"move":"移动.webm"},"Performances":{"抱抱":{"Count":1,"Slots":{"1":{"File":"左.webm","X":0,"Y":0}}}}}
                """);
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            File.WriteAllText(manifest, """
                {"Interactions":{"move":"移动.webm"},"Performances":{"抱抱":{"Count":2,"Slots":{"1":{"File":"左.webm","X":0,"Y":0}}}}}
                """);
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            File.WriteAllText(manifest, """
                {"Interactions":{"move":"移动.webm"},"Performances":{"抱抱":{"Count":2,"Slots":{"1":{"File":"左.webm","Y":0},"2":{"File":"右.webm","X":0,"Y":0}}}}}
                """);
            Assert.Throws<JsonException>(() => VideoDeskPetPack.Load(root, "fixture"));
            File.WriteAllText(manifest, """
                {"Interactions":{"move":"移动.webm"},"Performances":{"抱抱":{"Count":2,"Slots":{"1":{"File":"左.webm","X":-1,"Y":0},"2":{"File":"左.webm","X":0,"Y":0}}}}}
                """);
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            File.WriteAllText(manifest, """
                {"Interactions":{"move":"移动.webm"},"Performances":{"抱抱":{"Count":5,"Slots":{"1":{"File":"左.webm","X":0,"Y":0},"2":{"File":"左.webm","X":0,"Y":0},"3":{"File":"左.webm","X":0,"Y":0},"4":{"File":"左.webm","X":0,"Y":0},"5":{"File":"左.webm","X":0,"Y":0}}}}}
                """);
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
            File.WriteAllText(manifest, """
                {"Interactions":{"move":"移动.webm"},"Performances":{"抱抱":{"Count":2,"Slots":{"1":{"File":"左.webm","X":0,"Y":0},"2":{"File":"左.webm","X":0,"Y":0}}}}}
                """);
            Assert.That(VideoDeskPetPack.Load(root, "fixture").Animations.Keys, Does.Contain("/抱抱/2"));
        });
    }

    [Test]
    public void PerformanceOptionsIncludeExactCastWithoutOverrunning()
    {
        FieldInfo actorsField = typeof(VideoDeskPet).GetField("Actors", BindingFlags.Static | BindingFlags.NonPublic)!;
        object stageGate = typeof(VideoDeskPet).GetField("StageGate", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        HashSet<VideoDeskPet> actors = (HashSet<VideoDeskPet>)actorsField.GetValue(null)!;
        VideoDeskPet host = PerformanceActor("真央", 2);
        VideoDeskPet partner = PerformanceActor("拉菲", 2);
        lock (stageGate)
        {
            actors.Add(host);
            actors.Add(partner);
        }
        try
        {
            Assert.That(host.PerformanceOptions(), Is.EqualTo(new[] { "抱抱（拉菲、真央）" }));
        }
        finally
        {
            lock (stageGate)
            {
                actors.Remove(host);
                actors.Remove(partner);
            }
        }

        VideoDeskPet third = PerformanceActor("第三人", 3);
        host = PerformanceActor("真央", 3);
        partner = PerformanceActor("拉菲", 3);
        lock (stageGate)
        {
            actors.Add(host);
            actors.Add(partner);
            actors.Add(third);
        }
        try
        {
            Assert.That(host.PerformanceOptions(), Is.EqualTo(new[] { "抱抱（拉菲、真央、第三人）" }));
        }
        finally
        {
            lock (stageGate)
            {
                actors.Remove(host);
                actors.Remove(partner);
                actors.Remove(third);
            }
        }
    }

    [Test]
    public void PerformanceSlotsUseMinimumTotalTwoDimensionalDistance()
    {
        Vector2[] twoSlots = [new(130, 224), new(350, 221)];
        Assert.That(StageLayout.AssignSlots([new(250, 470), new(450, 470)], twoSlots, .8f), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(StageLayout.AssignSlots([new(450, 470), new(250, 470)], twoSlots, .8f), Is.EqualTo(new[] { 2, 1 }));

        Vector2[] threeSlots = [new(100, 200), new(240, 80), new(380, 210)];
        Vector2[] threeFeet = [new(604, 468), new(380, 460), new(492, 364)];
        Assert.That(StageLayout.AssignSlots(threeFeet, threeSlots, .8f), Is.EqualTo(new[] { 3, 1, 2 }));

        Vector2[] fourSlots = [new(100, 80), new(100, 200), new(380, 200), new(380, 80)];
        Vector2[] fourFeet = [new(554, 364), new(330, 460), new(554, 460), new(330, 364)];
        Assert.That(StageLayout.AssignSlots(fourFeet, fourSlots, .8f), Is.EqualTo(new[] { 4, 2, 3, 1 }));
    }

    [TestCase("图集.png")]
    [TestCase("../test.webm")]
    [TestCase("C:target.webm")]
    [TestCase("/test.webm")]
    [TestCase("test.webm:hid.webm")]
    [TestCase("CON.webm")]
    public void RejectsAssetPathsOutsideThePack(string unsafePath)
    {
        WithPack(root => {
            var manifest = Path.Combine(root, "fixture", "manifest.json");
            JsonObject node = new() { ["Motions"] = new JsonObject { ["点头"] = unsafePath } };
            File.WriteAllText(manifest, node.ToJsonString());
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
        });
    }

    [Test]
    public void RejectsInvalidCanvasDimensions()
    {
        WithPack(root => {
            var manifest = Path.Combine(root, "fixture", "manifest.json");
            File.WriteAllText(manifest, """{"Canvas":{"Width":0,"Height":16}}""");
            Assert.Throws<InvalidDataException>(() => VideoDeskPetPack.Load(root, "fixture"));
        });
    }

    static VideoDeskPet PerformanceActor(string name, int count)
    {
        VideoDeskPet actor = (VideoDeskPet)RuntimeHelpers.GetUninitializedObject(typeof(VideoDeskPet));
        typeof(ChatBehaviour).GetField("<Character>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(actor, new Character { Name = name });
        VideoDeskPetPack pack = new();
        pack.Performances["抱抱"] = new VideoDeskPetPack.Performance(count,
            Enumerable.Range(1, count).ToDictionary(index => index, index => new VideoDeskPetPack.Slot {
                File = $"slot{index}.webm", X = index * 100, Y = 200
            }));
        typeof(VideoDeskPet).GetField("pack", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(actor, pack);
        return actor;
    }
}

