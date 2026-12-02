#if WINDOWS
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Alife.Function.ComputerUse;

static class ScreenAnnotation
{
    const int MaxImageWidth = 1280;
    const int MaxImageHeight = 1280;

    static readonly PointF[] CursorShape = [
        new(0, 0),
        new(0, 16),
        new(4, 12.5f),
        new(6.5f, 18.5f),
        new(9.5f, 17.2f),
        new(7, 11.5f),
        new(12, 11.5f)
    ];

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

    public static double ScaleOf(Rectangle region)
    {
        return FitSize(region).Width / (double)region.Width;
    }

    public static Bitmap Render(Bitmap screen, Rectangle region, Point? cursor, Point? marker = null, Point? endMarker = null)
    {
        using Bitmap cropped = screen.Clone(region, screen.PixelFormat);
        Size size = FitSize(region);
        Bitmap image = size.Width == region.Width && size.Height == region.Height
            ? (Bitmap)cropped.Clone()
            : Downscale(cropped, size.Width, size.Height);
        double actualScale = (double)image.Width / region.Width;

        using Graphics graphics = Graphics.FromImage(image);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (cursor.HasValue)
            DrawCursor(graphics, ToImage(cursor.Value, region, actualScale));
        if (marker.HasValue && endMarker.HasValue)
            DrawDragPath(graphics, ToImage(marker.Value, region, actualScale), ToImage(endMarker.Value, region, actualScale));
        if (marker.HasValue)
            DrawMarker(graphics, ToImage(marker.Value, region, actualScale), Color.FromArgb(255, 255, 40, 40));
        if (endMarker.HasValue)
            DrawMarker(graphics, ToImage(endMarker.Value, region, actualScale), Color.FromArgb(40, 160, 255));
        return image;
    }

    public static string Describe(Rectangle region)
    {
        return $"截图 Rect：(x={region.X}, y={region.Y}, width={region.Width}, height={region.Height})";
    }

    static Point ToImage(Point screen, Rectangle region, double scale)
    {
        return new Point(
            (int)Math.Round((screen.X - region.X) * scale),
            (int)Math.Round((screen.Y - region.Y) * scale));
    }

    static Bitmap Downscale(Bitmap source, int width, int height)
    {
        using Bitmap normalized = source.Clone(new Rectangle(0, 0, source.Width, source.Height), PixelFormat.Format32bppArgb);
        Bitmap output = new(width, height, PixelFormat.Format32bppArgb);
        BitmapData sourceData = normalized.LockBits(new Rectangle(0, 0, normalized.Width, normalized.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData outputData = output.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            int sourceStride = sourceData.Stride;
            int outputStride = outputData.Stride;
            byte[] sourcePixels = new byte[sourceStride * normalized.Height];
            byte[] outputPixels = new byte[outputStride * height];
            Marshal.Copy(sourceData.Scan0, sourcePixels, 0, sourcePixels.Length);

            for (int outputY = 0; outputY < height; outputY++)
            {
                int sourceY0 = outputY * normalized.Height / height;
                int sourceY1 = Math.Max(sourceY0 + 1, (outputY + 1) * normalized.Height / height);
                for (int outputX = 0; outputX < width; outputX++)
                {
                    int sourceX0 = outputX * normalized.Width / width;
                    int sourceX1 = Math.Max(sourceX0 + 1, (outputX + 1) * normalized.Width / width);
                    int blue = 0;
                    int green = 0;
                    int red = 0;
                    int count = 0;
                    for (int sourceY = sourceY0; sourceY < sourceY1; sourceY++)
                    {
                        int index = sourceY * sourceStride + sourceX0 * 4;
                        for (int sourceX = sourceX0; sourceX < sourceX1; sourceX++, index += 4)
                        {
                            blue += sourcePixels[index];
                            green += sourcePixels[index + 1];
                            red += sourcePixels[index + 2];
                            count++;
                        }
                    }
                    int target = outputY * outputStride + outputX * 4;
                    outputPixels[target] = (byte)(blue / count);
                    outputPixels[target + 1] = (byte)(green / count);
                    outputPixels[target + 2] = (byte)(red / count);
                    outputPixels[target + 3] = 255;
                }
            }
            Marshal.Copy(outputPixels, 0, outputData.Scan0, outputPixels.Length);
        }
        finally
        {
            normalized.UnlockBits(sourceData);
            output.UnlockBits(outputData);
        }
        return output;
    }

    static void DrawCursor(Graphics graphics, Point point)
    {
        PointF[] shape = new PointF[CursorShape.Length];
        for (int index = 0; index < CursorShape.Length; index++)
            shape[index] = new PointF(CursorShape[index].X + point.X, CursorShape[index].Y + point.Y);
        using SolidBrush fill = new(Color.Black);
        using Pen outline = new(Color.White, 1.5f);
        graphics.FillPolygon(fill, shape);
        graphics.DrawPolygon(outline, shape);
    }

    static void DrawMarker(Graphics graphics, Point point, Color color)
    {
        using Pen outline = new(Color.White, 5f);
        using Pen mark = new(color, 2f);
        graphics.DrawLine(outline, point.X - 26, point.Y, point.X + 26, point.Y);
        graphics.DrawLine(outline, point.X, point.Y - 26, point.X, point.Y + 26);
        graphics.DrawEllipse(outline, point.X - 14, point.Y - 14, 28, 28);
        graphics.DrawLine(mark, point.X - 26, point.Y, point.X + 26, point.Y);
        graphics.DrawLine(mark, point.X, point.Y - 26, point.X, point.Y + 26);
        graphics.DrawEllipse(mark, point.X - 14, point.Y - 14, 28, 28);
    }

    static void DrawDragPath(Graphics graphics, Point start, Point end)
    {
        using Pen outline = new(Color.White, 5f);
        using Pen path = new(Color.FromArgb(220, 40, 160, 255), 2f);
        graphics.DrawLine(outline, start, end);
        graphics.DrawLine(path, start, end);

        double angle = Math.Atan2(end.Y - start.Y, end.X - start.X);
        PointF left = new(
            (float)(end.X - 16 * Math.Cos(angle - 0.45)),
            (float)(end.Y - 16 * Math.Sin(angle - 0.45)));
        PointF right = new(
            (float)(end.X - 16 * Math.Cos(angle + 0.45)),
            (float)(end.Y - 16 * Math.Sin(angle + 0.45)));
        graphics.DrawLine(outline, end, Point.Round(left));
        graphics.DrawLine(outline, end, Point.Round(right));
        graphics.DrawLine(path, end, Point.Round(left));
        graphics.DrawLine(path, end, Point.Round(right));
    }
}
#endif
