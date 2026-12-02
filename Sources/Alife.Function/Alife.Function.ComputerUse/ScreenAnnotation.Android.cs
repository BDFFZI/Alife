#if ANDROID
using System;
using System.Drawing;
using Android.Graphics;
using Bitmap = Android.Graphics.Bitmap;
using Color = Android.Graphics.Color;
using Paint = Android.Graphics.Paint;
using Point = System.Drawing.Point;
using PointF = Android.Graphics.PointF;
using Rectangle = System.Drawing.Rectangle;

namespace Alife.Function.ComputerUse;

static class ScreenAnnotation
{
    const int MaxImageWidth = 1280;
    const int MaxImageHeight = 1280;

    public static Rectangle NormalizeRegion(Size screen, int x, int y, int width, int height)
    {
        if (x < 0 || x >= screen.Width)
            throw new ArgumentOutOfRangeException(nameof(x), $"区域起点 x={x} 超出屏幕范围 0-{screen.Width - 1}");
        if (y < 0 || y >= screen.Height)
            throw new ArgumentOutOfRangeException(nameof(y), $"区域起点 y={y} 超出屏幕范围 0-{screen.Height - 1}");
        if (width < 0)
            throw new ArgumentOutOfRangeException(nameof(width), "区域宽度不能为负数");
        if (height < 0)
            throw new ArgumentOutOfRangeException(nameof(height), "区域高度不能为负数");

        long right = width == 0 ? screen.Width : Math.Min((long)screen.Width, (long)x + width);
        long bottom = height == 0 ? screen.Height : Math.Min((long)screen.Height, (long)y + height);
        if (right - x < 6 || bottom - y < 6)
            throw new ArgumentException("区域太小，至少需要 6×6 像素");

        return Rectangle.FromLTRB(x, y, (int)right, (int)bottom);
    }

    public static Size FitSize(Rectangle region)
    {
        double scale = Math.Min(1.0, Math.Min((double)MaxImageWidth / region.Width, (double)MaxImageHeight / region.Height));
        return new Size(
            Math.Max(1, (int)Math.Round(region.Width * scale)),
            Math.Max(1, (int)Math.Round(region.Height * scale)));
    }

    public static Bitmap Render(Bitmap screen, Rectangle region, Point? marker, Point? endMarker)
    {
        using Bitmap cropped = Bitmap.CreateBitmap(screen, region.X, region.Y, region.Width, region.Height)!;
        Size size = FitSize(region);
        Bitmap image = Bitmap.CreateBitmap(size.Width, size.Height, Bitmap.Config.Argb8888!)!;
        using Canvas canvas = new(image);
        using Paint bitmapPaint = new() { AntiAlias = true, FilterBitmap = true };
        canvas.DrawBitmap(cropped, null, new RectF(0, 0, size.Width, size.Height), bitmapPaint);

        double actualScale = (double)size.Width / region.Width;
        if (marker.HasValue && endMarker.HasValue)
            DrawDragPath(canvas, ToImage(marker.Value, region, actualScale), ToImage(endMarker.Value, region, actualScale));
        if (marker.HasValue)
            DrawMarker(canvas, ToImage(marker.Value, region, actualScale), Color.Rgb(255, 40, 40));
        if (endMarker.HasValue)
            DrawMarker(canvas, ToImage(endMarker.Value, region, actualScale), Color.Rgb(40, 160, 255));
        return image;
    }

    public static string Describe(Rectangle region)
    {
        return $"截图 Rect：(x={region.X}, y={region.Y}, width={region.Width}, height={region.Height})";
    }

    static PointF ToImage(Point screen, Rectangle region, double scale)
    {
        return new PointF(
            (float)((screen.X - region.X) * scale),
            (float)((screen.Y - region.Y) * scale));
    }

    static void DrawMarker(Canvas canvas, PointF point, Color color)
    {
        using Paint outline = new() {
            AntiAlias = true,
            Color = Color.White,
            StrokeWidth = 5,
            StrokeCap = Paint.Cap.Round
        };
        using Paint mark = new() {
            AntiAlias = true,
            Color = color,
            StrokeWidth = 2,
            StrokeCap = Paint.Cap.Round
        };
        outline.SetStyle(Paint.Style.Stroke);
        mark.SetStyle(Paint.Style.Stroke);
        canvas.DrawLine(point.X - 26, point.Y, point.X + 26, point.Y, outline);
        canvas.DrawLine(point.X, point.Y - 26, point.X, point.Y + 26, outline);
        canvas.DrawCircle(point.X, point.Y, 14, outline);
        canvas.DrawLine(point.X - 26, point.Y, point.X + 26, point.Y, mark);
        canvas.DrawLine(point.X, point.Y - 26, point.X, point.Y + 26, mark);
        canvas.DrawCircle(point.X, point.Y, 14, mark);
    }

    static void DrawDragPath(Canvas canvas, PointF start, PointF end)
    {
        using Paint outline = new() {
            AntiAlias = true,
            Color = Color.White,
            StrokeWidth = 5,
            StrokeCap = Paint.Cap.Round
        };
        using Paint path = new() {
            AntiAlias = true,
            Color = Color.Rgb(40, 160, 255),
            StrokeWidth = 2,
            StrokeCap = Paint.Cap.Round
        };
        outline.SetStyle(Paint.Style.Stroke);
        path.SetStyle(Paint.Style.Stroke);
        canvas.DrawLine(start.X, start.Y, end.X, end.Y, outline);
        canvas.DrawLine(start.X, start.Y, end.X, end.Y, path);

        double angle = Math.Atan2(end.Y - start.Y, end.X - start.X);
        PointF left = new(
            (float)(end.X - 16 * Math.Cos(angle - 0.45)),
            (float)(end.Y - 16 * Math.Sin(angle - 0.45)));
        PointF right = new(
            (float)(end.X - 16 * Math.Cos(angle + 0.45)),
            (float)(end.Y - 16 * Math.Sin(angle + 0.45)));
        canvas.DrawLine(end.X, end.Y, left.X, left.Y, outline);
        canvas.DrawLine(end.X, end.Y, right.X, right.Y, outline);
        canvas.DrawLine(end.X, end.Y, left.X, left.Y, path);
        canvas.DrawLine(end.X, end.Y, right.X, right.Y, path);
    }
}
#endif
