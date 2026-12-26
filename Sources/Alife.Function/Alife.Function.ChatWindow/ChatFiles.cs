using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.MessageRendering;

namespace Alife.Function.ChatWindow;

static class ChatFiles
{
    public const int MaxBytes = 25 * 1024 * 1024;
    public static event Action<string>? PendingChanged;

    public static ChatAttachment[] Pending(string name)
    {
        if (Drafts.TryGetValue(name, out List<ChatAttachment>? list) == false)
            return [];
        lock (list)
            return [.. list];
    }

    public static ChatAttachment[] ForMessage(ChatMessage message) =>
        Files.TryGetValue(message, out ChatAttachment[]? files) ? files : [];

    public static async Task<string?> SelectAsync(IAlifeApplication application, string name, bool folder)
    {
        string? path = folder ? await application.SelectFolderAsync() : await application.SelectFileAsync();
        if (string.IsNullOrWhiteSpace(path))
            return null;

        if (folder == false)
        {
            Queue(name, [await ImportAsync(path, CancellationToken.None)]);
            return null;
        }

        DirectoryInfo root = new(path);
        List<ChatAttachment> files = [];
        int oversized = 0;
        await Task.Run(() => AddFolderAsync(root, root.Name));
        if (files.Count > 0)
            Queue(name, files);
        return oversized > 0 ? $"已跳过 {oversized} 个超过 {MaxBytes / 1024 / 1024} MB 的文件。" : null;

        async Task AddFolderAsync(DirectoryInfo directory, string relativeName)
        {
            if (Path.GetRelativePath(AttachmentDirectory, directory.FullName) == ".")
                return;

            bool empty = true;
            foreach (FileSystemInfo entry in directory.EnumerateFileSystemInfos())
            {
                empty = false;
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    continue;

                string childName = $"{relativeName}/{entry.Name}";
                if (entry is DirectoryInfo child)
                    await AddFolderAsync(child, childName);
                else if (entry is FileInfo file)
                {
                    if (file.Length > MaxBytes)
                        oversized++;
                    else
                        files.Add(await StoreAsync(childName, await File.ReadAllBytesAsync(file.FullName)));
                }
            }
            if (empty)
                files.Add(await StoreAsync(relativeName, null));
        }
    }

    public static async Task AddAsync(string name, string fileName, string? base64)
    {
        if (base64?.Length > (MaxBytes + 2) / 3 * 4)
            throw TooLarge(fileName);
        Queue(name, [await StoreAsync(fileName, base64 == null ? null : Convert.FromBase64String(base64))]);
    }

    public static void Remove(string name, string id)
    {
        if (Drafts.TryGetValue(name, out List<ChatAttachment>? list) == false)
            return;
        lock (list)
            list.RemoveAll(file => file.Id == id);
        PendingChanged?.Invoke(name);
    }

    public static bool Send(ChatMessageStatistics statistics, string name, string prefix, string text)
    {
        ChatAttachment[] files = Pending(name);
        ChatMessage display = new() { Content = prefix + text, IsUser = true };
        if (files.Length == 0)
            return text.Length > 0 && statistics.SendMessage(name, prefix + text, display);

        Files.Add(display, files);
        StringBuilder prompt = new(prefix);
        prompt.Append(text);
        prompt.AppendLine().AppendLine("[附件]");
        foreach (ChatAttachment file in files)
            prompt.Append(file.FileName).Append(file.IsFolder ? "  文件夹路径 " : "  路径 ").AppendLine(file.FilePath);
        if (statistics.SendMessage(name, prompt.ToString().TrimEnd(), display) == false)
            return false;

        List<ChatAttachment> list = Drafts[name];
        lock (list)
            list.RemoveAll(file => files.Contains(file));
        PendingChanged?.Invoke(name);
        return true;
    }

    public static async Task ShowAsync(ChatMessageStatistics statistics, string name, string source, CancellationToken cancellationToken)
    {
        List<ChatMessage> messages = statistics.GetMessages(name);
        ChatMessage reply;
        lock (messages)
            reply = messages.FindLast(message => message.IsUser == false)
                ?? throw new InvalidOperationException("当前还没有可展示文件的回复。");

        ChatAttachment file = await ImportAsync(source, cancellationToken);
        lock (Files)
            Files.AddOrUpdate(reply, [.. ForMessage(reply), file]);
        statistics.RefreshMessages(name);
    }

    public static ChatAttachment Find(ChatMessageStatistics statistics, string name, string id)
    {
        List<ChatMessage> messages = statistics.GetMessages(name);
        ChatAttachment? file;
        lock (messages)
            file = messages.SelectMany(ForMessage).FirstOrDefault(item => item.Id == id);
        return file ?? throw new FileNotFoundException("找不到该附件。");
    }

    public static async Task<object> PreviewAsync(ChatAttachment attachment)
    {
        string mime = attachment.MimeType!;
        string file = attachment.PreviewDataUri ??
            $"data:{mime};base64,{Convert.ToBase64String(await File.ReadAllBytesAsync(attachment.FilePath))}";
        return new {
            name = Path.GetFileName(attachment.FileName),
            file,
            size = attachment.Size,
            kind = MessageContentRendering.FileKind(mime),
            local = true,
        };
    }

    public static Task RevealAsync(IAlifeApplication application, ChatAttachment file)
    {
        if (Path.Exists(file.FilePath) == false)
            throw new FileNotFoundException("附件已不存在。", file.FilePath);
        return file.IsFolder ? application.RevealFolderAsync(file.FilePath) : application.RevealFileAsync(file.FilePath);
    }

    const int MaxPreviewBytes = 8 * 1024 * 1024;
    static string AttachmentDirectory => Path.Combine(AlifePath.TempFolderPath, "ChatAttachments");
    static readonly HttpClient Client = new() { MaxResponseContentBufferSize = MaxBytes };
    static readonly ConcurrentDictionary<string, List<ChatAttachment>> Drafts = new();
    static readonly ConditionalWeakTable<ChatMessage, ChatAttachment[]> Files = new();

    static void Queue(string name, IEnumerable<ChatAttachment> files)
    {
        List<ChatAttachment> list = Drafts.GetOrAdd(name, _ => []);
        lock (list)
            list.AddRange(files);
        PendingChanged?.Invoke(name);
    }

    static async Task<ChatAttachment> ImportAsync(string source, CancellationToken cancellationToken)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https")
        {
            using HttpResponseMessage response = await Client.GetAsync(uri, cancellationToken);
            response.EnsureSuccessStatusCode();
            string fileName = response.Content.Headers.ContentDisposition?.FileNameStar
                ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
                ?? Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
            return await StoreAsync(fileName, await response.Content.ReadAsByteArrayAsync(cancellationToken));
        }

        FileInfo info = new(source);
        if (info.Length > MaxBytes)
            throw TooLarge(info.Name);
        return await StoreAsync(info.Name, await File.ReadAllBytesAsync(info.FullName, cancellationToken));
    }

    static InvalidOperationException TooLarge(string name) => new($"文件「{name}」超过 {MaxBytes / 1024 / 1024} MB 限制。");

    static async Task<ChatAttachment> StoreAsync(string fileName, byte[]? data)
    {
        if (data?.Length > MaxBytes)
            throw TooLarge(fileName);
        string safeName = string.Join("/", fileName.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(SanitizeFileName));
        if (safeName.Length == 0)
            safeName = "未命名文件";
        string directory = AttachmentDirectory;
        string id = Guid.NewGuid().ToString("N");
        if (data == null)
        {
            DirectoryInfo folder = Directory.CreateDirectory(Path.Combine(directory, id));
            return new ChatAttachment(id, safeName, folder.FullName, 0, false, null, IsFolder: true);
        }

        Directory.CreateDirectory(directory);
        string filePath = Path.Combine(directory, id + GetSafeExtension(safeName));
        await File.WriteAllBytesAsync(filePath, data);
        string? imageMime = DetectImageMime(data);
        string mime = imageMime ?? DetectAudioMime(data) ?? DetectExtensionMime(safeName) ?? "application/octet-stream";
        string? preview = imageMime != null && data.Length <= MaxPreviewBytes
            ? $"data:{mime};base64,{Convert.ToBase64String(data)}" : null;
        return new ChatAttachment(id, safeName, filePath, data.Length, imageMime != null, preview, MimeType: mime);
    }

    static string SanitizeFileName(string fileName)
    {
        string name = fileName.Replace('\\', '/');
        int slash = name.LastIndexOf('/');
        if (slash >= 0)
            name = name[(slash + 1)..];

        char[] invalidChars = Path.GetInvalidFileNameChars();
        StringBuilder builder = new(name.Length);
        foreach (char character in name)
        {
            if (char.IsControl(character) || Array.IndexOf(invalidChars, character) >= 0)
                continue;
            builder.Append(character);
        }

        string cleaned = builder.ToString().Trim();
        if (cleaned.Length == 0)
            return "未命名文件";
        if (cleaned.Length <= 120)
            return cleaned;

        string extension = Path.GetExtension(cleaned);
        if (extension.Length > 16)
            extension = "";
        return cleaned[..(120 - extension.Length)] + extension;
    }
    static string GetSafeExtension(string fileName)
    {
        string extension = Path.GetExtension(fileName);
        if (extension.Length < 2 || extension.Length > 12)
            return ".bin";
        for (int i = 1; i < extension.Length; i++)
        {
            if (char.IsAsciiLetterOrDigit(extension[i]) == false)
                return ".bin";
        }
        return extension.ToLowerInvariant();
    }
    static string? DetectImageMime(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            return "image/jpeg";
        if (data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47)
            return "image/png";
        if (data.Length >= 6 && data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x38)
            return "image/gif";
        if (data.Length >= 12 && data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46 &&
            data[8] == 0x57 && data[9] == 0x45 && data[10] == 0x42 && data[11] == 0x50)
            return "image/webp";
        if (data.Length >= 2 && data[0] == 0x42 && data[1] == 0x4D)
            return "image/bmp";
        return null;
    }

    static string? DetectAudioMime(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 12 && data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46 &&
            data[8] == 0x57 && data[9] == 0x41 && data[10] == 0x56 && data[11] == 0x45)
            return "audio/wav";
        return null;
    }

    static string? DetectExtensionMime(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".mp3" => "audio/mpeg",
        ".wav" => "audio/wav",
        ".ogg" or ".opus" => "audio/ogg",
        ".m4a" => "audio/mp4",
        ".flac" => "audio/flac",
        ".aac" => "audio/aac",
        ".mp4" or ".m4v" => "video/mp4",
        ".webm" => "video/webm",
        ".mov" => "video/quicktime",
        ".ogv" => "video/ogg",
        ".md" => "text/markdown",
        ".csv" => "text/csv",
        ".json" => "application/json",
        ".xml" => "application/xml",
        ".txt" or ".log" or ".yaml" or ".yml" or ".ini" or ".toml" or ".html" or ".htm" or ".css" or ".js"
            or ".ts" or ".cs" or ".py" or ".java" or ".c" or ".h" or ".cpp" or ".hpp" or ".go" or ".rs"
            or ".sh" or ".bat" or ".ps1" or ".sql" => "text/plain",
        _ => null,
    };
}
