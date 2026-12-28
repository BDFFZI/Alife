using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Alife.Function.DeskPet;

string source = args[0];
string folder;
if (Directory.Exists(source)) folder = source;
else
{
    string name = Path.GetFileNameWithoutExtension(source);
    if (VideoDeskPetPack.IsPathPart(name) == false || new FileInfo(source).Length > VideoDeskPetPack.MaxPackBytes)
        throw new InvalidDataException("ZIP 名称或容量不合规");
    folder = Directory.CreateDirectory(Path.Combine(args[1], name)).FullName;
    using ZipArchive archive = ZipFile.OpenRead(source);
    HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
    long remaining = VideoDeskPetPack.MaxPackBytes;
    int videos = 0;
    if (archive.Entries.Count > VideoDeskPetPack.MaxClips + 3)
        throw new InvalidDataException("ZIP 文件过多");
    foreach (ZipArchiveEntry entry in archive.Entries)
    {
        string file = entry.FullName;
        string extension = Path.GetExtension(file).ToLowerInvariant();
        if (VideoDeskPetPack.IsPathPart(file) == false || names.Add(file) == false ||
            file is not ("manifest.json" or "使用说明.md") && extension is not (".webm" or ".png"))
            throw new InvalidDataException("ZIP 条目非法或重名 " + file);
        remaining -= entry.Length;
        if (remaining < 0 || extension == ".webm" && ++videos > VideoDeskPetPack.MaxClips)
            throw new InvalidDataException("ZIP 内容超限");
        entry.ExtractToFile(Path.Combine(folder, file));
    }
}
DirectoryInfo directory = new(folder);
VideoDeskPetPack pack = VideoDeskPetPack.Load(directory.Parent!.FullName, directory.Name);
Console.WriteLine(JsonSerializer.Serialize(new {
    folder, pack.Name, pack.Size, pack.Hitbox, pack.Mouth, pack.Performances,
    clips = pack.Animations.ToDictionary(pair => pair.Key, pair => pair.Value.File)
}));

