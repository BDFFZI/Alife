using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Alife.Framework;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Alife.Function.TableGame;

public abstract class SceneSurface : ComponentBase, IAsyncDisposable
{
    [Inject] PluginSystem Plugins { get; set; } = null!;
    [Inject] IJSRuntime Runtime { get; set; } = null!;

    protected ElementReference Stage { get; set; }
    protected abstract string[] Scripts { get; }

    IJSObjectReference? scene;
    bool disposed;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender == false)
            return;

        string folder = Path.Combine(Plugins.PluginContext.GetPluginDirectoryPath("Alife.Function.TableGame"), "Resources");
        string Read(string script) => File.ReadAllText(Path.Combine(folder, script));
        string source = string.Join("\n", "(() => {", Read("Rendering/three.min.js"),
            string.Join("\n", Scripts.Select(Read)), "return { mount: mountScene }; })()");
        await using IJSObjectReference module = await Runtime.InvokeAsync<IJSObjectReference>("eval", source);
        if (disposed)
            return;

        scene = await module.InvokeAsync<IJSObjectReference?>("mount", Stage);
        if (disposed)
            await DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        disposed = true;
        if (scene is not { } view)
            return;

        scene = null;
        await using (view)
        {
            try
            {
                await view.InvokeVoidAsync("dispose");
            }
            catch (JSDisconnectedException)
            {
                // Closing the WebView also releases its WebGL context.
            }
        }
    }
}