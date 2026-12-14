using System;
using System.Drawing;
using SkiaSharp;

namespace Alife.Function.ComputerUse;

static class ScreenAnnotation
{
    const int MaxImageWidth = 1280;
    const int MaxImageHeight = 1280;

    static readonly SKPoint[] CursorShape = [
        new(0, 0),
        new(0, 16),
        new(4, 12.5f),
        new(6.5f, 18.5f),
        new(9.5f, 17.2f),
        new(7, 11.5f),
        new(12, 11.5f)
    ];

    public static Rectangle NormalizeRegion(Size bounds, int x, int y, int width, int height)
    {
        if (x < 0 || x >= bounds.Width)
            throw new ArgumentOutOfRangeException(nameof(x), $"区域起点 x={x} 超出范围 0-{bounds.Width - 1}");
        if (y < 0 || y >= bounds.Height)
            throw new ArgumentOutOfRangeException(nameof(y), $"区域起点 y={y} 超出范围 0-{bounds.Height - 1}");
        if (width < 0)
            throw new ArgumentOutOfRangeException(nameof(width), "区域宽度不能为负数");
        if (height < 0)
            throw new ArgumentOutOfRangeException(nameof(height), "区域高度不能为负数");

        long right = width == 0 ? bounds.Width : Math.Min((long)bounds.Width, (long)x + width);
        long bottom = height == 0 ? bounds.Height : Math.Min((long)bounds.Height, (long)y + height);
        if (right - x < 6 || bottom - y < 6)
            throw new ArgumentException("区域太小，至少需要 6×6 像素");

        return Rectangle.FromLTRB(x, y, (int)right, (int)bottom);
    }

    public static SKBitmap Render(SKBitmap screen, Rectangle region, Point? cursor)
    {
        Size size = FitSize(region);
        SKBitmap image = new(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        try
        {
            using SKCanvas canvas = new(image);
            using SKImage source = SKImage.FromBitmap(screen);
            canvas.DrawImage(
                source,
                new SKRect(region.Left, region.Top, region.Right, region.Bottom),
                new SKRect(0, 0, size.Width, size.Height),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
            if (cursor.HasValue)
                DrawCursor(canvas, ToImage(cursor.Value, region, (double)size.Width / region.Width));
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    public static string Describe(Size image)
    {
        return $"图片分辨率：{image.Width}×{image.Height}，坐标按图片像素。";
    }

    static Size FitSize(Rectangle region)
    {
        double scale = Math.Min(1.0, Math.Min((double)MaxImageWidth / region.Width, (double)MaxImageHeight / region.Height));
        return new Size(
            Math.Max(1, (int)Math.Round(region.Width * scale)),
            Math.Max(1, (int)Math.Round(region.Height * scale)));
    }

    static SKPoint ToImage(Point screen, Rectangle region, double scale)
    {
        return new SKPoint(
            (float)((screen.X - region.X) * scale),
            (float)((screen.Y - region.Y) * scale));
    }

    static void DrawCursor(SKCanvas canvas, SKPoint point)
    {
        using SKPath path = new();
        path.MoveTo(point.X + CursorShape[0].X, point.Y + CursorShape[0].Y);
        for (int index = 1; index < CursorShape.Length; index++)
            path.LineTo(point.X + CursorShape[index].X, point.Y + CursorShape[index].Y);
        path.Close();

        using SKPaint fill = new()
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = SKColors.Black
        };
        using SKPaint outline = new()
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            StrokeJoin = SKStrokeJoin.Round,
            Color = SKColors.White
        };
        canvas.DrawPath(path, fill);
        canvas.DrawPath(path, outline);
    }
}
