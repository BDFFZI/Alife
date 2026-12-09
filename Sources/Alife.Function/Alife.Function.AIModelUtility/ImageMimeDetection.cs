using System;
using System.IO;

namespace Alife.Function.AIModelUtility;

/// <summary>识别图片 MIME 类型：优先按文件头嗅探，扩展名仅作补充。</summary>
public static class ImageMimeDetection
{
    public static string Detect(string path, byte[] data)
    {
        string? sniffed = Sniff(data);
        if (sniffed != null)
            return sniffed;

        string fromExtension = Path.GetExtension(path).ToLowerInvariant() switch {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".bmp" => "image/bmp",
            _ => ""
        };
        if (fromExtension != "")
            return fromExtension;

        //拿到的大概率是鉴权过期返回的 HTML/JSON 或损坏文件，直接抛错比发 octet-stream 更易排查
        if (IsTextResponse(data))
            throw new NotSupportedException("内容不是图片（可能是链接失效或文件损坏），请检查来源后重试。");

        return "image/jpeg";
    }

    static string? Sniff(byte[] data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            return "image/jpeg";
        if (data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47)
            return "image/png";
        if (data.Length >= 6 && data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x38)
            return "image/gif";
        if (data.Length >= 12 && data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46
            && data[8] == 0x57 && data[9] == 0x45 && data[10] == 0x42 && data[11] == 0x50)
            return "image/webp";
        if (data.Length >= 2 && data[0] == 0x42 && data[1] == 0x4D)
            return "image/bmp";
        return null;
    }

    static bool IsTextResponse(byte[] data)
    {
        int i = 0;
        while (i < data.Length && (data[i] == 0x20 || data[i] == 0x09 || data[i] == 0x0D || data[i] == 0x0A || data[i] == 0xEF ||
                                   data[i] == 0xBB || data[i] == 0xBF))
            i++;
        if (i >= data.Length)
            return true;
        byte b = data[i];
        return b == 0x3C || b == 0x7B || b == 0x5B; // < / { / [
    }
}
