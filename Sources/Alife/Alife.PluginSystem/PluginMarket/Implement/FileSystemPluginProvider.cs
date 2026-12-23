using Newtonsoft.Json;

namespace Alife.Framework;

public class FileSystemPluginProvider(string directoryPath) : IPluginProvider
{
    public Task<PluginPackage[]> GetPluginsAsync(Action<long, long>? progress = null)
    {
        if (!Directory.Exists(directoryPath))
            return Task.FromResult(Array.Empty<PluginPackage>());

        string[] files = Directory.GetFiles(directoryPath, "*.json");
        List<PluginPackage> plugins = new();

        foreach (string file in files)
        {
            try
            {
                string json = File.ReadAllText(file);
                PluginPackage? plugin = JsonConvert.DeserializeObject<PluginPackage>(json);
                if (plugin != null)
                    plugins.Add(plugin);
            }
            catch
            {
                // 忽略解析失败的文件
            }
        }

        return Task.FromResult(plugins.ToArray());
    }
}
