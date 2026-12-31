using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Alife.Function.DeskPet;

public sealed class VideoDeskPetPack
{
    static readonly Regex AssetPathPart = new(@"\A[a-zA-Z0-9\u3400-\u4dbf\u4e00-\u9fff][a-zA-Z0-9\u3400-\u4dbf\u4e00-\u9fff_.-]{0,63}\z", RegexOptions.CultureInvariant);
    static readonly JsonSerializerOptions Json = new() {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        MaxDepth = 24
    };
    static readonly HashSet<string> InteractionKeys =
        ["idle", "poke", "stroke", "grabbed", "sway", "shake", "airborne", "dizzy", "fall", "eat", "move"];
    static readonly CanvasSize DefaultSize = new();
    const int MaxClipBytes = 24 * 1024 * 1024;
    const int MaxMouthBytes = 1024 * 1024;
    internal const int MaxClips = 128;
    internal const int MaxPackBytes = 128 * 1024 * 1024;
    const int MaxManifestBytes = 128 * 1024;

    public string? Name { get; init; }
    public CanvasSize? Canvas { get; init; }
    public MouthStrip? Mouth { get; init; }
    public int[]? Hitbox { get; init; }
    public int[]? CollisionBox { get; init; }
    public Dictionary<string, string> Interactions { get; init; } = new();
    public Dictionary<string, string[]> Lines { get; init; } = new();
    public string[]? IdleMotions { get; init; }
    public int[][]? FileIcon { get; init; }
    public Dictionary<string, string>? Functions { get; init; }
    [JsonInclude] public Dictionary<string, string>? Expressions { get; private set; }
    public Dictionary<string, string>? Motions { get; init; }
    public Dictionary<string, TargetedMotion> TargetedMotions { get; init; } = new();
    public Dictionary<string, Performance> Performances { get; init; } = new();
    public Dictionary<string, Pose> Poses { get; init; } = new();
    [JsonIgnore] public Dictionary<string, Clip> Animations { get; } = new(StringComparer.Ordinal);

    internal Dictionary<string, string> FunctionClips { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal string DirectoryPath { get; private set; } = "";
    internal string? MouthUri { get; private set; }
    internal const string IdleFile = "待机.webm";
    internal CanvasSize Size => Canvas ?? DefaultSize;

    public sealed record Performance(int Count, Dictionary<int, Slot> Slots);
    public sealed record TargetedMotion
    {
        public required string File { get; init; }
        public required int X { get; init; }
        public required int Y { get; init; }
    }
    public sealed record Pose
    {
        public required string Enter { get; init; }
        public required string Loop { get; init; }
        public required string Exit { get; init; }
        public required int Top { get; init; }
        public required int Height { get; init; }
        public required int[] Hitbox { get; init; }
    }
    public sealed record Slot
    {
        public required string File { get; init; }
        public required int X { get; init; }
        public required int Y { get; init; }
        public bool Mirror { get; init; }
    }
    public sealed record CanvasSize(int Width = 240, int Height = 240);
    public sealed record MouthStrip
    {
        public required string File { get; init; }
        public required int X { get; init; }
        public required int Y { get; init; }
        public float Amplitude { get; init; } = 1;
    }
    public sealed record Clip(string File, string VideoUri);

    internal static bool IsPathPart(string name) => IsClipName(name) && IsDeviceName(name) == false;

    static bool IsDeviceName(string name)
    {
        string stem = name.Split('.')[0].ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" ||
            Regex.IsMatch(stem, "^(?:COM|LPT)[0-9]$", RegexOptions.CultureInvariant);
    }

    public static VideoDeskPetPack Load(string packRoot, string folder)
    {
        Check(IsPathPart(folder), "请使用汉字、字母或数字开头的角色包文件夹名。");
        string root = Path.GetFullPath(packRoot);
        CheckRealPath(root);
        string directory = Path.Combine(root, folder);
        CheckRealPath(directory);

        string manifest = Path.Combine(directory, "manifest.json");
        long totalBytes = 0;
        VideoDeskPetPack pack = new();
        if (File.Exists(manifest))
        {
            ResolveFile(directory, "manifest.json", ".json", MaxManifestBytes, ref totalBytes);
            using FileStream input = File.OpenRead(manifest);
            pack = JsonSerializer.Deserialize<VideoDeskPetPack>(input, Json) ?? throw new InvalidDataException("角色包清单为空。");
        }
        pack.DirectoryPath = directory;
        pack.Validate(totalBytes);
        return pack;
    }

    void Validate(long totalBytes)
    {
        (int w, int h) = Size;
        Check(w is >= 16 and <= 1024 && h is >= 16 and <= 1024, "画布宽高须为 16–1024 像素。");
        Check(Hitbox is null || IsBox(Hitbox, w, h), "点按区无效。");
        Check(CollisionBox is null || IsBox(CollisionBox, w, h), "碰撞框无效。");
        foreach ((string key, string[] choices) in Lines)
        {
            Check(key is "poke" or "stroke" or "lift" or "drop" or "drag" or "shakeDizzy" or "dizzy" or "fall" or "eat",
                $"未知的互动台词名称“{key}”。");
            Check(choices is { Length: > 0 } && Array.Exists(choices, string.IsNullOrWhiteSpace) == false,
                $"Lines.{key} 需要至少一句台词，且不能包含空白台词。");
        }
        if (Mouth is { } mouth)
        {
            Check(mouth.X >= 0 && mouth.X < w && mouth.Y >= 0 && mouth.Y < h, "口型左上角须在画布内。");
            Check(mouth.Amplitude is >= 0 and <= 2, "口型幅度须在 0–2 之间。");
            string path = ResolveFile(DirectoryPath, mouth.File, ".png", MaxMouthBytes, ref totalBytes);
            Check(HasHeader(path, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), "PNG 文件头无效 " + mouth.File);
            MouthUri = new Uri(path).AbsoluteUri;
        }
        Interactions.TryAdd("idle", IdleFile);
        Dictionary<string, Clip> videos = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string file) in Interactions)
        {
            Check(InteractionKeys.Contains(key), $"未知的交互动画名称“{key}”。");
            Animations.Add(key, videos.TryGetValue(file, out Clip? clip) ? clip : LoadClip(file));
        }
        if (FileIcon is not null)
        {
            Check(Animations.ContainsKey("eat"), "配置 FileIcon 需要先在 Interactions 中指定 eat。");
            int last = -1;
            foreach (int[] entry in FileIcon)
            {
                Check(entry is { Length: 1 or 5 } && entry[0] > last && entry[0] <= 15000 &&
                    (entry.Length == 1 || IsBox(entry[1..], w, h)), "图标时间须递增，位置须在画布内。");
                last = entry[0];
            }
        }
        if (Functions is not null)
        {
            foreach ((string name, string file) in Functions)
            {
                string key = "@" + file;
                Check(string.IsNullOrWhiteSpace(name) == false && FunctionClips.TryAdd(name, key), "函数名为空或重复 " + name);
                if (Animations.ContainsKey(key)) continue;
                Animations.Add(key, LoadClip(file));
            }
        }
        // 已发布的角色包把通用表情也登记在 Motions 中。显式分组的清单以作者的选择为准。
        if (Expressions is null && Motions is not null)
        {
            foreach (string name in new[] { "开心", "生气", "难过", "欢呼", "惊讶", "困惑", "害羞", "好奇", "犯困", "得意", "微笑" })
                if (Motions.Remove(name, out string? file)) (Expressions ??= new()).Add(name, file);
        }
        AddOptions(Expressions);
        AddOptions(Motions);

        foreach ((string name, TargetedMotion motion) in TargetedMotions)
        {
            Check(IsClipName(name) && motion is { X: >= 0, Y: >= 0 } && motion.X <= w && motion.Y <= h,
                $"定点动作名称或接触点无效：{name}");
            Check(Interactions.ContainsKey("move"), "定点动作需要配置移动视频。");
            Check(FunctionClips.ContainsKey(name) == false, $"定点动作不能同时绑定同名函数：{name}");
            Animations.Add(":" + name, LoadClip(motion.File));
        }

        foreach ((string name, Performance show) in Performances)
        {
            Check(IsClipName(name) && show is { Count: >= 2 and <= 4, Slots.Count: > 0 } && show.Slots.Count == show.Count,
                $"合演名称、人数或站位无效：{name}");
            Check(Interactions.ContainsKey("move"), "合演需要配置移动视频。");
            for (int number = 1; number <= show.Count; number++)
            {
                Check(show.Slots.TryGetValue(number, out Slot? slot) && slot is not null, $"合演「{name}」站位编号无效：{number}");
                Check(slot!.X is >= 0 and <= 1024 && slot.Y is >= 0 and <= 1024, $"合演「{name}」站位坐标无效：{number}");
                Animations.Add($"/{name}/{number}", videos.TryGetValue(slot!.File, out Clip? clip) ? clip : LoadClip(slot.File));
            }
        }

        foreach ((string name, Pose pose) in Poses)
        {
            Check(IsClipName(name) && pose is { Top: >= 0, Height: > 0 } && pose.Top <= h - pose.Height &&
                IsBox(pose.Hitbox, w, h), $"姿态名称、图层位置或点按区无效：{name}");
            Animations.Add("#" + pose.Enter, LoadClip(pose.Enter));
            Animations.Add("#" + pose.Loop, LoadClip(pose.Loop));
            Animations.Add("#" + pose.Exit, LoadClip(pose.Exit));
        }

        if (IdleMotions is not null)
        {
            HashSet<string> choices = new();
            foreach (string name in IdleMotions)
                Check(string.IsNullOrWhiteSpace(name) == false && choices.Add(name) &&
                    (Expressions?.ContainsKey(name) == true || Motions?.ContainsKey(name) == true),
                    "随机待机必须填写不重复的表情或动作名 " + name);
        }

        void AddOptions(Dictionary<string, string>? options)
        {
            if (options is null) return;
            foreach ((string key, string file) in options)
            {
                Check(IsCustom(key), "请使用非保留选项名。");
                Check(Animations.ContainsKey(key) == false, "表情与动作不可同名 " + key);
                Animations.Add(key, LoadClip(file));
            }
        }

        Clip LoadClip(string file)
        {
            Check(videos.Count < MaxClips, $"角色包最多可登记 {MaxClips} 个视频。");
            Clip clip = ReadClip(DirectoryPath, file, ref totalBytes);
            Check(videos.TryAdd(file, clip), "该视频已被其他动作或函数使用 " + file);
            return clip;
        }
    }

    static Clip ReadClip(string directory, string file, ref long totalBytes)
    {
        string path = ResolveFile(directory, file, ".webm", MaxClipBytes, ref totalBytes);
        Check(HasHeader(path, [0x1A, 0x45, 0xDF, 0xA3]), "WebM 文件头无效 " + file);
        return new Clip(file, new Uri(path).AbsoluteUri);
    }

    static bool IsCustom(string key) => IsClipName(key) && InteractionKeys.Contains(key) == false && key != "armed";

    static bool IsClipName(string key) => !string.IsNullOrEmpty(key) && AssetPathPart.IsMatch(key) && key.EndsWith('.') == false;

    static void Check(bool condition, string error)
    {
        if (condition == false) throw new InvalidDataException(error);
    }

    static bool IsBox(int[]? a, int w, int h) =>
        a is { Length: 4 } && a[0] >= 0 && a[1] >= 0 && a[2] > 0 && a[3] > 0 &&
        (long)a[0] + a[2] <= w && (long)a[1] + a[3] <= h;

    internal static Rectangle RectangleFrom(int[] a) => new(a[0], a[1], a[2], a[3]);

    internal static void CheckRealPath(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("角色包不能使用符号链接、目录联接或其他重解析点。");
    }
    static string ResolveFile(string directory, string? relative, string extension, int maxBytes, ref long totalBytes)
    {
        if (string.IsNullOrWhiteSpace(relative) ||
            !relative.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("角色包素材必须为包内的 " + extension + " 文件。");
        Check(IsPathPart(relative), "角色包素材文件名无效。");
        string path = Path.Combine(directory, relative);
        FileInfo info = new(path);
        Check(info.Exists, $"角色包缺少文件“{relative}”。");
        CheckRealPath(path);
        if (info.Length <= 0 || info.Length > maxBytes || (totalBytes += info.Length) > MaxPackBytes)
            throw new InvalidDataException("角色包素材文件不存在、为空或超出大小限制。");
        return path;
    }

    static bool HasHeader(string path, ReadOnlySpan<byte> signature)
    {
        using FileStream stream = File.OpenRead(path);
        Span<byte> head = stackalloc byte[signature.Length];
        return stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length && head.SequenceEqual(signature);
    }
}
