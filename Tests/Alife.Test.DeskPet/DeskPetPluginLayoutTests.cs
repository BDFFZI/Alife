using Alife.Framework;
using Alife.Function.DeskPet;
using System.IO;
using System.Runtime.CompilerServices;

namespace Alife.Test.DeskPet;

public sealed class DeskPetPluginLayoutTests
{
    const string Control = "Alife.Function.DeskPet";
    const string Live2D = Control + ".Live2D";
    const string Video = Control + ".Video";

    [Test]
    public void ProviderAssembliesAreIndependentAndShareTheControlContract()
    {
        var core = typeof(IDeskPet).Assembly;
        var live = typeof(Live2DDeskPet).Assembly;
        var video = typeof(VideoDeskPet).Assembly;
        Assert.Multiple(() => {
            Assert.That(core.GetName().Name, Is.EqualTo(Control));
            Assert.That(live.GetName().Name, Is.EqualTo(Live2D));
            Assert.That(video.GetName().Name, Is.EqualTo(Video));
            Assert.That(typeof(VideoDeskPet).IsAssignableTo(typeof(IDeskPet)), Is.True);
            Assert.That(typeof(VideoDeskPet).IsAssignableTo(typeof(IDeskPetAnimation)), Is.True);
            Assert.That(typeof(IDeskPetAnimation).Assembly, Is.SameAs(core));
            Assert.That(typeof(IDeskPetAnimation).IsAssignableTo(typeof(IDeskPet)), Is.False);
            Assert.That(typeof(IDeskPet).IsAssignableTo(typeof(IDeskPetAnimation)), Is.False);
            Assert.That(typeof(Live2DDeskPet).IsAssignableTo(typeof(IDeskPet)), Is.True);
            Assert.That(core.GetTypes().Where(t => t.IsClass && t.IsAssignableTo(typeof(IDeskPet))), Is.Empty);
            Assert.That(core.GetReferencedAssemblies().Select(a => a.Name), Does.Not.Contain(Live2D).And.Not.Contain(Video));
            Assert.That(live.GetReferencedAssemblies().Select(a => a.Name), Does.Contain(Control).And.Not.Contain(Video));
            Assert.That(video.GetReferencedAssemblies().Select(a => a.Name), Does.Contain(Control).And.Not.Contain(Live2D));
            Assert.That(video.GetReferencedAssemblies().Select(a => a.Name), Does.Contain("Alife.Function.Speech"));
        });
    }

    [Test]
    public void RoleSelectionUsesDeskPetModuleIds()
    {
        Assert.Multiple(() => {
            Assert.That(ModuleSystem.GetModuleId(typeof(DeskPetService)), Is.EqualTo(Control + ".DeskPetService"));
            Assert.That(ModuleSystem.GetModuleId(typeof(Live2DDeskPet)), Is.EqualTo(Control + ".Live2DDeskPet"));
            Assert.That(ModuleSystem.GetModuleId(typeof(VideoDeskPet)), Is.EqualTo(Control + ".VideoDeskPet"));
        });
    }

    [Test]
    public void VideoUsesNativeRenderingWithoutAnEmbeddedPage()
    {
        string directory = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, "..", "..",
            "Sources", "Alife.Function", "Alife.Function.DeskPet.Video"));
        string[] references = typeof(VideoDeskPet).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();
        Assert.That(references, Does.Contain("Alife.Function.Rendering").And.Not.Contain("Alife.Function.VirtualWorld"));
        Assert.That(File.ReadAllText(Path.Combine(directory, "manifest.json")), Does.Contain("Alife.Function.Rendering"));
        Assert.That(Directory.GetFiles(Path.Combine(directory, "Resources"), "*.html", SearchOption.AllDirectories), Is.Empty);
    }

    static string SourcePath([CallerFilePath] string path = "") => path;
}

