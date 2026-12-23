using Alife.Foundation;
using Alife.Framework;

namespace Alife.Client;

public class ClientDataStore(StorageSystem storageSystem, CharacterSystem characterSystem,
    IAlifeClient client, ModuleSystem moduleSystem, PluginContext pluginContext)
{
    public event Action? AvatarChanged;

    public string? GetAvatar(Character character)
    {
        return avatars.GetOrAdd(character, static target => {
            string path = AvatarPath(target);
            return File.Exists(path) ? AvatarUrl(File.ReadAllBytes(path)) : null;
        });
    }

    public async Task SetAvatarAsync(Character character, byte[]? image)
    {
        string path = AvatarPath(character);
        if (image == null)
        {
            File.Delete(path);
            avatars.TryRemove(character, out _);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, image);
            avatars[character] = AvatarUrl(image);
        }

        AvatarChanged?.Invoke();
    }

    public Character? GetLastCharacter()
    {
        string? lastCharacter = storageSystem.GetProperty("LastCharacter");
        Character? character = characterSystem.GetAllCharacters().FirstOrDefault(character => character.Name == lastCharacter);
        return character;
    }
    public void SetLastCharacter(Character character)
    {
        storageSystem.SetProperty("LastCharacter", character.Name);
    }

    internal async Task<Character> CreateCharacterAsync(CharacterCreationRequest request)
    {
        Character character = characterSystem.CreateCharacter(request.Name.Trim());
        HashSet<string> plugins = [.. client.GetRecommendedPluginIds(), .. client.GetOptionalPluginIds()];
        character.Modules = moduleSystem.GetAllModules()
            .Where(type => pluginContext.GetTypeAttachedPlugin(type) is string id && plugins.Contains(id))
            .Select(ModuleSystem.GetModuleId)
            .ToHashSet();
        try
        {
            request.Configure?.Invoke(character);
            if (request.Avatar != null)
                await SetAvatarAsync(character, request.Avatar);
            await characterSystem.SaveCharacter(character);
        }
        catch
        {
            characterSystem.DeleteCharacter(character);
            throw;
        }
        SetLastCharacter(character);
        return character;
    }

    static string AvatarUrl(byte[] image) => "data:image/png;base64," + Convert.ToBase64String(image);

    static string AvatarPath(Character character) => Path.Combine(AlifePath.StorageFolderPath, character.StorageKey, "avatar.png");

    readonly System.Collections.Concurrent.ConcurrentDictionary<Character, string?> avatars = new();
}
