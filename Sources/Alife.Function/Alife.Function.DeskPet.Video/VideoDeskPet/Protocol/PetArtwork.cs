using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Alife.Function.Rendering;
using SkiaSharp;

namespace Alife.Function.DeskPet;

internal static class PetArtwork
{
    public static SpriteTexture Load(string uri)
    {
        int comma = uri.IndexOf(',');
        if (comma < 0 || uri.StartsWith("data:image/", StringComparison.Ordinal) == false)
            throw new InvalidDataException("图层需要图片 data URI。");
        byte[] data = Convert.FromBase64String(uri[(comma + 1)..]);
        if (uri.StartsWith("data:image/svg+xml;", StringComparison.Ordinal) == false) return Decode(data);

        // 分层动画只接收裁切路径和内嵌图片，不解析外部资源或脚本。
        XElement svg = XElement.Parse(Encoding.UTF8.GetString(data));
        XNamespace ns = svg.Name.Namespace;
        XElement image = svg.Element(ns + "image") ?? throw new InvalidDataException("图层缺少内嵌图片。");
        string source = (string?)image.Attribute("href") ?? throw new InvalidDataException("图层缺少图片地址。");
        if (source.StartsWith("data:image/png;base64,", StringComparison.Ordinal) == false)
            throw new InvalidDataException("裁切图层只支持内嵌 PNG。");
        using SKBitmap bitmap = SKBitmap.Decode(Convert.FromBase64String(source["data:image/png;base64,".Length..]));
        string path = (string?)svg.Descendants(ns + "clipPath").SingleOrDefault()?.Element(ns + "path")?.Attribute("d")
            ?? throw new InvalidDataException("缺少图层裁切路径。");
        using SKPath clip = SKPath.ParseSvgPathData(path);
        using SKBitmap layer = new(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using SKCanvas canvas = new(layer);
        canvas.Clear(SKColors.Transparent);
        canvas.ClipPath(clip, antialias: true);
        canvas.DrawBitmap(bitmap, 0, 0);
        return Texture(layer);
    }

    public static SpriteTexture Decode(byte[] data)
    {
        using SKBitmap bitmap = SKBitmap.Decode(data) ?? throw new InvalidDataException("图层图片解码失败。");
        return Texture(bitmap);
    }

    public static SpriteTexture Texture(SKBitmap bitmap)
    {
        using SKBitmap rgba = new(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using SKPixmap source = bitmap.PeekPixels();
        if (source.ReadPixels(rgba.Info, rgba.GetPixels(), rgba.RowBytes, 0, 0) == false)
            throw new InvalidDataException("图层无法转为 RGBA。");
        SpriteTexture texture = new(rgba.Width, rgba.Height);
        texture.Update(rgba.GetPixelSpan());
        return texture;
    }
}
