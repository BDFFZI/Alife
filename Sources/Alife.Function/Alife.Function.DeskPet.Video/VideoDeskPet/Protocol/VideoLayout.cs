using System;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using Alife.Framework;

namespace Alife.Function.DeskPet;

internal sealed class VideoLayout
{
    public VideoLayout(IAlifeApplication application, VideoDeskPetPack pack, VideoDeskPetConfig config)
    {
        this.application = application;
        CanRecycle = OperatingSystem.IsWindows() && config.EnableRecycleDrop && pack.Animations.ContainsKey("eat");
        Dpi = Math.Clamp(application.GetDpiScale(), .1f, 16);
        Area = GetArea();
        VideoDeskPetPack.CanvasSize canvas = pack.Size;
        float h = Math.Min(Math.Clamp(config.Height, 88, 640), Area.Height);
        float scale = Math.Min(h / canvas.Height, Area.Width / canvas.Width);
        Dimensions = new Size(Math.Max(1, (int)Math.Round(canvas.Width * scale)), Math.Max(1, (int)Math.Round(canvas.Height * scale)));
        float sx = (float)Dimensions.Width / canvas.Width, sy = (float)Dimensions.Height / canvas.Height;
        Rectangle sourceHit = pack.Hitbox is null ? new(0, 0, canvas.Width, canvas.Height) : VideoDeskPetPack.RectangleFrom(pack.Hitbox);
        Hitbox = Rectangle.FromLTRB((int)Math.Floor(sourceHit.Left * sx), (int)Math.Floor(sourceHit.Top * sy),
            (int)Math.Ceiling(sourceHit.Right * sx), (int)Math.Ceiling(sourceHit.Bottom * sy));
        Rectangle sourceBody = pack.CollisionBox is null ? sourceHit : VideoDeskPetPack.RectangleFrom(pack.CollisionBox);
        RectangleF body = RectangleF.FromLTRB(sourceBody.Left * sx, sourceBody.Top * sy, sourceBody.Right * sx, sourceBody.Bottom * sy);
        BodyBounds = new((body.Left - Dimensions.Width / 2f) * Dpi, (body.Top - Dimensions.Height / 2f) * Dpi,
            body.Width * Dpi, body.Height * Dpi);
        Start = new Vector2(Area.Right - Dimensions.Width - 18, Area.Bottom - body.Bottom);
        Physics = new(Area, body, Start, pack.Animations.ContainsKey);
    }

    public float Dpi { get; }
    public bool CanRecycle { get; }
    public Size Dimensions { get; }
    public RectangleF BodyBounds { get; }
    public Vector2 FootOffset => new(Dimensions.Width / 2f, Dimensions.Height);
    public Rectangle Hitbox { get; }
    public RectangleF Area { get; private set; }
    public Vector2 Start { get; }
    public VideoDeskPetPhysics Physics { get; }

    public Vector2 ScreenCenter(Vector2 position) =>
        (position + new Vector2(Dimensions.Width / 2f, Dimensions.Height / 2f)) * Dpi;

    public bool RefreshArea()
    {
        RectangleF current = GetArea();
        if (current == Area) return false;
        Area = current;
        Physics.SetArea(current);
        return true;
    }

    public Vector2 NativePointer()
    {
        Point raw = application.GetCursorPosition();
        return new Vector2(raw.X / Dpi, raw.Y / Dpi);
    }

    readonly IAlifeApplication application;

    [StructLayout(LayoutKind.Sequential)]
    struct WorkArea
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint action, uint parameter, out WorkArea area, uint flags);

    public RectangleF GetArea()
    {
        if (CanRecycle)
        {
            // The taskbar can take OLE drops even if the pet paints above it.
            const uint getWorkArea = 0x0030;
            if (SystemParametersInfoW(getWorkArea, 0, out WorkArea area, 0) == false)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return RectangleF.FromLTRB(MathF.Ceiling(area.Left / Dpi), MathF.Ceiling(area.Top / Dpi),
                MathF.Floor(area.Right / Dpi), MathF.Floor(area.Bottom / Dpi));
        }
        Size screen = application.GetScreenSize();
        return new RectangleF(0, 0, Math.Max(1, MathF.Floor(screen.Width / Dpi)), Math.Max(1, MathF.Floor(screen.Height / Dpi)));
    }
}
