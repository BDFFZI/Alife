using System.Reflection;
using Alife.Framework;
using NUnit.Framework;

namespace Alife.Test.Framework;

public class ExtensionSystemTests
{
    [Test]
    public void SelectsOneImplementationPerContractAndId()
    {
        string directory = TestContext.CurrentContext.WorkDirectory;
        PluginContext context = new(directory, directory, [], new TestCompiler());
        PluginMarket market = new(context, new FileSystemPluginProvider(directory), new FileSystemPluginInstaller(directory), directory);
        ExtensionSystem extensions = new(new PluginSystem(market, context));

        Assert.That(extensions.GetEnabledRegistration<SampleAttribute>("shared")?.ImplementationType, Is.EqualTo(typeof(Replacement)));
        Assert.That(extensions.GetEnabledRegistration<OtherAttribute>("shared")?.ImplementationType, Is.EqualTo(typeof(Independent)));
        Assert.That(extensions.GetEnabledRegistration<SampleAttribute>("tie")?.ImplementationType, Is.EqualTo(typeof(Alpha)));
        Assert.That(extensions.GetEnabledRegistration<SampleAttribute>(typeof(ImplicitId).FullName!)?.ImplementationType, Is.EqualTo(typeof(ImplicitId)));
        Assert.That(extensions.GetEnabledRegistrations<SampleAttribute>(), Has.Count.EqualTo(3));
        Assert.That(extensions.GetAllRegistrations().Single(item => item.ImplementationType == typeof(Original)).IsActive, Is.False);
    }

    class SampleAttribute : ExtensionAttribute;
    sealed class DerivedAttribute : SampleAttribute;
    sealed class OtherAttribute : ExtensionAttribute;

    [Sample(Id = "shared")]
    sealed class Original;

    [Derived(Id = "shared", Priority = 1)]
    sealed class Replacement;

    [Other(Id = "shared")]
    sealed class Independent;

    [Sample(Id = "tie")]
    sealed class Beta;

    [Sample(Id = "tie")]
    sealed class Alpha;

    [Sample]
    sealed class ImplicitId;

    sealed class TestCompiler : CSharpCompiler
    {
        protected override IEnumerable<string> GetAssemblyReferenceFiles(IEnumerable<Assembly> assemblies) => [];
    }
}
