using System;
using System.IO;
using System.Numerics;
#if WINDOWS
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
#elif ANDROID
using Android.Graphics;
#endif

namespace Alife.Function.Rendering;

public readonly record struct SpriteTint(Vector3 Scale, Vector3 Offset);

public sealed class SpriteTexture(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;

    public static SpriteTexture Load(string path)
    {
#if WINDOWS
        using Bitmap bitmap = new(path);
        SpriteTexture texture = new(bitmap.Width, bitmap.Height);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            Marshal.Copy(data.Scan0, texture.Pixels, 0, texture.Pixels.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
#elif ANDROID
        using Bitmap bitmap = BitmapFactory.DecodeFile(path) ?? throw new InvalidDataException(path);
        SpriteTexture texture = new(bitmap.Width, bitmap.Height);
        int[] colors = new int[bitmap.Width * bitmap.Height];
        bitmap.GetPixels(colors, 0, bitmap.Width, 0, 0, bitmap.Width, bitmap.Height);
        Buffer.BlockCopy(colors, 0, texture.Pixels, 0, texture.Pixels.Length);
#endif
        for (int index = 0; index < texture.Pixels.Length; index += 4)
            (texture.Pixels[index], texture.Pixels[index + 2]) = (texture.Pixels[index + 2], texture.Pixels[index]);
        texture.Update(texture.Pixels);
        return texture;
    }

    public void Update(ReadOnlySpan<byte> rgba)
    {
        if (rgba.Length != Pixels.Length) throw new ArgumentException("Expected width × height × 4 RGBA bytes.", nameof(rgba));
        lock (Pixels)
        {
            for (int index = 0; index < rgba.Length; index += 4)
            {
                int alpha = rgba[index + 3];
                Pixels[index] = (byte)((rgba[index] * alpha + 127) / 255);
                Pixels[index + 1] = (byte)((rgba[index + 1] * alpha + 127) / 255);
                Pixels[index + 2] = (byte)((rgba[index + 2] * alpha + 127) / 255);
                Pixels[index + 3] = (byte)alpha;
            }
            Version++;
        }
    }

    // 只处理本次显示的帧。颜色偏移按原始透明度缩放，保持预乘 alpha，透明像素不会漏光。
    public void TintFrom(SpriteTexture source, System.Drawing.Rectangle frame, ReadOnlySpan<SpriteTint> colors, bool flipX)
    {
        if (source == this || frame.Width != Width || frame.Height != Height ||
            frame.Left < 0 || frame.Top < 0 || frame.Right > source.Width || frame.Bottom > source.Height)
            throw new ArgumentException("Expected a matching frame from another texture.", nameof(frame));
        if (colors.Length != 1 && colors.Length != Width * Height)
            throw new ArgumentException("Expected one tint or one per pixel.", nameof(colors));
        lock (source.Pixels)
        lock (Pixels)
        {
            int step = flipX ? -4 : 4;
            int start = flipX ? frame.Right - 1 : frame.Left;
            int target = 0;
            for (int y = 0; y < Height; y++)
            {
                int from = ((frame.Top + y) * source.Width + start) * 4;
                for (int x = 0; x < Width; x++, from += step, target += 4)
                {
                    byte alpha = source.Pixels[from + 3];
                    SpriteTint tint = colors[colors.Length == 1 ? 0 : target / 4];
                    Vector3 rgb = new(source.Pixels[from], source.Pixels[from + 1], source.Pixels[from + 2]);
                    rgb = Vector3.Clamp(rgb * tint.Scale + alpha * tint.Offset + new Vector3(.5f), Vector3.Zero, new(alpha));
                    Pixels[target] = (byte)rgb.X;
                    Pixels[target + 1] = (byte)rgb.Y;
                    Pixels[target + 2] = (byte)rgb.Z;
                    Pixels[target + 3] = alpha;
                }
            }
            Version++;
        }
    }

    internal byte[] Pixels { get; } = new byte[checked(width * height * 4)];
    internal int Version { get; private set; }
}
