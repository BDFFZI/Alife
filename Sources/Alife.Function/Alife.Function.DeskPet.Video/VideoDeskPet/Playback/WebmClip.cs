using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using Alife.Framework;
using Alife.Function.Rendering;
using LibVpxFrameDecoder;

namespace Alife.Function.DeskPet;

internal sealed class WebmClip : IDisposable
{
#if WINDOWS
    // Windows 版解码器按库名读取色彩矩阵。先通过插件加载上下文解析 NuGet 的原生库。
    [InitializeOnLoad]
    public static void LoadColorLibrary() =>
        colorLibrary = NativeLibrary.Load("libyuv", typeof(WebmVideo).Assembly, null);

    [UninitializeOnUnload]
    public static void ReleaseColorLibrary() => NativeLibrary.Free(colorLibrary);
#elif ANDROID
    // 通过插件的原生库解析器加载 NuGet 中的 libyuv，解码器随后才能按库名读取色彩矩阵。
    [InitializeOnLoad]
    public static void LoadColorLibrary() => InitCpuFlags();

    [DllImport("libyuv")]
    static extern int InitCpuFlags();
#endif

    public WebmVideoInfo Info => video.Info;
    public SpriteTexture Texture { get; }
    public Rectangle Content { get; private set; }
    public TimeSpan Timestamp { get; private set; }
    public TimeSpan Next => pending ? next.Timestamp : Info.Duration;

    public static WebmClip Open(VideoDeskPetPack.Clip clip, VideoDeskPetPack.CanvasSize? size)
    {
        WebmVideo video = WebmVideo.Open(new Uri(clip.VideoUri).LocalPath, new() { PremultiplyAlpha = false, ThreadCount = 1 });
        try
        {
            WebmVideoInfo info = video.Info;
            if (info.Width is < 16 or > 1024 || info.Height is < 16 or > 1024 ||
                info.Duration.TotalSeconds is <= 0 or > 15 ||
                size != null && (size.Width != info.Width || size.Height != info.Height))
                throw new InvalidDataException($"视频尺寸或时长不符合角色包要求：{clip.File}");
            return new(video);
        }
        catch
        {
            video.Dispose();
            throw;
        }
    }

    public void CheckAlpha()
    {
        int visible = 0, transparent = 0;
        ReadOnlySpan<byte> rgba = video.Pixels;
        for (int i = 3; i < rgba.Length; i += 4)
        {
            if (rgba[i] < 8) transparent++;
            if (rgba[i] > 200) visible++;
            if (visible >= 4 && transparent >= 4) return;
        }
        throw new InvalidDataException("首帧需要透明背景和可见角色。");
    }

    // 保留下一帧直到它的 PTS 到达。当前帧已由纹理持有，解码器可以复用自己的缓冲区。
    public void Advance(TimeSpan elapsed)
    {
        if (elapsed < Timestamp)
        {
            video.Rewind();
            pending = video.TryReadFrame(out next);
            first = true;
        }
        while (pending && (first || next.Timestamp <= elapsed))
        {
            first = false;
            Timestamp = next.Timestamp;
            if (OperatingSystem.IsAndroid()) Content = ExpandContent(video.Pixels, Info.Width, Content);
            Texture.Update(video.Pixels);
            pending = video.TryReadFrame(out next);
        }
    }

    public void Dispose() => video.Dispose();

    // Android 透明窗也会挡住底下的应用。只扩展本片已出现的轮廓，避免每帧缩放原生窗口。
    internal static Rectangle ExpandContent(ReadOnlySpan<byte> pixels, int width, Rectangle previous)
    {
        ReadOnlySpan<uint> rgba = MemoryMarshal.Cast<byte, uint>(pixels);
        int left = width, top = rgba.Length / width, right = 0, bottom = 0;
        for (int y = 0; y < rgba.Length / width; y++)
        {
            ReadOnlySpan<uint> row = rgba.Slice(y * width, width);
            int start = row.IndexOfAnyExceptInRange(0u, 0x00ffffffu);
            if (start < 0) continue;
            left = Math.Min(left, start);
            right = Math.Max(right, row.LastIndexOfAnyExceptInRange(0u, 0x00ffffffu) + 1);
            top = Math.Min(top, y);
            bottom = y + 1;
        }
        if (right == 0) return previous;
        Rectangle current = Rectangle.FromLTRB(left, top, right, bottom);
        return previous.IsEmpty ? current : Rectangle.Union(previous, current);
    }

#if WINDOWS
    static nint colorLibrary;
#endif
    readonly WebmVideo video;
    VpxFrameInfo next;
    bool pending, first = true;

    WebmClip(WebmVideo video)
    {
        this.video = video;
        pending = video.TryReadFrame(out next);
        if (pending == false) throw new InvalidDataException("视频没有可解码的帧。");
        Texture = new(Info.Width, Info.Height);
    }
}
