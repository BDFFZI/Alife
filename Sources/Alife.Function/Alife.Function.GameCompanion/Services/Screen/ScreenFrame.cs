using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using Alife.Function.Vision;
using SkiaSharp;

namespace Alife.Function.GameCompanion;

/// <summary>
/// 一次采集周期内的全屏画面快照（物理像素），
/// 支持按区域裁剪与像素读取，供验证与采集复用同一帧，减少重复截图开销。
/// 区域坐标为屏幕坐标。
/// </summary>
public sealed class ScreenFrame : IDisposable
{
    readonly SKBitmap bitmap;

    public int Width => bitmap.Width;

    public int Height => bitmap.Height;

    public ScreenFrame(SKBitmap bitmap)
    {
        this.bitmap = bitmap;
    }

    /// <summary>捕获主显示器全屏。失败返回 null。</summary>
    public static async Task<ScreenFrame?> CaptureFullscreenAsync()
    {
        try
        {
            SKBitmap bitmap = await ScreenCapture.CaptureScreenAsync();
            return new ScreenFrame(bitmap);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Companion] 屏幕捕获失败: {ex.Message}");
            return null;
        }
    }

    /// <summary>裁剪指定区域（矩形，自动夹紧到画面范围内）。</summary>
    public SKBitmap? Crop(ScreenRegion region)
    {
        if (region == null || region.IsEmpty)
            return null;

        int x = Math.Clamp(region.X, 0, bitmap.Width - 1);
        int y = Math.Clamp(region.Y, 0, bitmap.Height - 1);
        int width = Math.Min(region.Width, bitmap.Width - x);
        int height = Math.Min(region.Height, bitmap.Height - y);
        if (width <= 0 || height <= 0)
            return null;

        SKBitmap output = new(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using SKCanvas canvas = new(output);
        using SKImage source = SKImage.FromBitmap(bitmap);
        canvas.DrawImage(
            source,
            new SKRect(x, y, x + width, y + height),
            new SKRect(0, 0, width, height),
            new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None));
        return output;
    }

    /// <summary>
    /// 读取区域中心点的像素颜色。
    /// </summary>
    public Color? GetPixel(ScreenRegion region)
    {
        if (region == null)
            return null;

        int px = Math.Clamp(region.IsPoint ? region.X : region.Center.X, 0, bitmap.Width - 1);
        int py = Math.Clamp(region.IsPoint ? region.Y : region.Center.Y, 0, bitmap.Height - 1);
        return ToColor(bitmap.GetPixel(px, py));
    }

    /// <summary>
    /// 按区域采样像素颜色：矩形=区域内部所有像素；三角形=三角面内部所有像素。
    /// 返回覆盖的全部像素颜色，坐标自动夹紧到画面范围内。
    /// </summary>
    public List<Color> GetShapePixels(ScreenRegion region)
    {
        List<Color> result = new();
        if (region == null)
            return result;

        if (region.IsPoint)
        {
            Color? pixel = GetPixel(region);
            if (pixel.HasValue)
                result.Add(pixel.Value);
            return result;
        }

        if (region.IsTriangle)
        {
            SampleTriangle(result, region);
            return result;
        }

        if (region.IsSector)
        {
            SampleSector(result, region);
            return result;
        }

        if (region.IsEmpty)
            return result;
        int x0 = Math.Clamp(region.X, 0, bitmap.Width - 1);
        int y0 = Math.Clamp(region.Y, 0, bitmap.Height - 1);
        int x1 = Math.Clamp(region.X + region.Width - 1, 0, bitmap.Width - 1);
        int y1 = Math.Clamp(region.Y + region.Height - 1, 0, bitmap.Height - 1);
        for (int py = y0; py <= y1; py++)
            for (int px = x0; px <= x1; px++)
                result.Add(ToColor(bitmap.GetPixel(px, py)));
        return result;
    }

    public void Dispose()
    {
        bitmap.Dispose();
    }

    void SampleTriangle(List<Color> result, ScreenRegion region)
    {
        List<ScreenPoint>? points = region.TrianglePoints;
        if (points == null || points.Count < 3)
            return;

        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (ScreenPoint point in points)
        {
            if (point.X < minX) minX = point.X;
            if (point.Y < minY) minY = point.Y;
            if (point.X > maxX) maxX = point.X;
            if (point.Y > maxY) maxY = point.Y;
        }

        int x0 = Math.Clamp(minX, 0, bitmap.Width - 1);
        int y0 = Math.Clamp(minY, 0, bitmap.Height - 1);
        int x1 = Math.Clamp(maxX, 0, bitmap.Width - 1);
        int y1 = Math.Clamp(maxY, 0, bitmap.Height - 1);

        for (int py = y0; py <= y1; py++)
            for (int px = x0; px <= x1; px++)
                if (PointInTriangle(px, py, points))
                    result.Add(ToColor(bitmap.GetPixel(px, py)));
    }

    void SampleSector(List<Color> result, ScreenRegion region)
    {
        int centerX = region.X;
        int centerY = region.Y;
        int radius = Math.Max(1, region.Radius);
        double start = NormalizeAngle(region.StartAngle);
        double sweep = Math.Clamp(region.SweepAngle, 0, 360);

        int x0 = Math.Clamp(centerX - radius, 0, bitmap.Width - 1);
        int y0 = Math.Clamp(centerY - radius, 0, bitmap.Height - 1);
        int x1 = Math.Clamp(centerX + radius, 0, bitmap.Width - 1);
        int y1 = Math.Clamp(centerY + radius, 0, bitmap.Height - 1);

        for (int py = y0; py <= y1; py++)
        {
            for (int px = x0; px <= x1; px++)
            {
                double dx = px - centerX;
                double dy = py - centerY;
                if (dx * dx + dy * dy > (double)radius * radius)
                    continue;
                double angle = NormalizeAngle(Math.Atan2(dy, dx) * 180.0 / Math.PI);
                if (AngleInSweep(angle, start, sweep))
                    result.Add(ToColor(bitmap.GetPixel(px, py)));
            }
        }
    }

    static Color ToColor(SKColor color) => Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue);

    static double NormalizeAngle(double degrees)
    {
        degrees %= 360.0;
        if (degrees < 0) degrees += 360.0;
        return degrees;
    }

    static bool AngleInSweep(double angle, double start, double sweep)
    {
        if (sweep >= 360.0)
            return true;
        double end = start + sweep;
        if (end > 360.0)
            return angle >= start || angle < end - 360.0;
        return angle >= start && angle < end;
    }

    static bool PointInTriangle(int x, int y, List<ScreenPoint> points)
    {
        (double ax, double ay) = (points[0].X, points[0].Y);
        (double bx, double by) = (points[1].X, points[1].Y);
        (double cx, double cy) = (points[2].X, points[2].Y);

        double v0x = cx - ax, v0y = cy - ay;
        double v1x = bx - ax, v1y = by - ay;
        double v2x = x - ax, v2y = y - ay;

        double dot00 = v0x * v0x + v0y * v0y;
        double dot01 = v0x * v1x + v0y * v1y;
        double dot02 = v0x * v2x + v0y * v2y;
        double dot11 = v1x * v1x + v1y * v1y;
        double dot12 = v1x * v2x + v1y * v2y;

        double inverse = 1.0 / (dot00 * dot11 - dot01 * dot01);
        double u = (dot11 * dot02 - dot01 * dot12) * inverse;
        double v = (dot00 * dot12 - dot01 * dot02) * inverse;
        return u >= 0 && v >= 0 && u + v <= 1;
    }
}
