using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.VirtualWorld;
#if ANDROID
using Bitmap = Android.Graphics.Bitmap;
#endif

namespace Alife.Function.LifeSimulation;

internal sealed record FurniturePose(string Action, int Width, int Height, string Foreground)
{
    // 和 PNG 保持同一坐标系。复用原图裁出扶手、被面和浴缸前沿。
    internal static readonly IReadOnlyDictionary<string, FurniturePose> Layouts = new Dictionary<string, FurniturePose> {
        ["椅子"] = new(nameof(LifeSimulationService.SitDown), 46, 64, "M0 44H6V64H0ZM40 44H46V64H40Z"),
        ["扶手椅"] = new(nameof(LifeSimulationService.SitDown), 76, 76, "M0 35L7 30H13L18 37V68H58V37L63 30H70L76 35V76H0Z"),
        ["沙发"] = new(nameof(LifeSimulationService.SitDown), 112, 90, "M0 54L7 48H14L19 59V78H93V59L98 48H105L112 54V90H0Z"),
        ["木凳"] = new(nameof(LifeSimulationService.SitDown), 92, 112, "M0 49H12V95H0ZM80 49H92V95H80Z"),
        ["长椅"] = new(nameof(LifeSimulationService.SitDown), 112, 77, "M0 39L13 28H21L14 47V77H0ZM91 28H99L112 39V77H98V47Z"),
        ["摇椅"] = new(nameof(LifeSimulationService.SitDown), 97, 112, "M55 54L85 45V54L71 64V98H97V112H53L64 95V65H55Z"),
        ["坐垫"] = new(nameof(LifeSimulationService.SitDown), 112, 95, "M0 51L9 69L15 84H0ZM112 51L103 69L97 84H112Z"),
        ["藤椅"] = new(nameof(LifeSimulationService.SitDown), 102, 112, "M0 50L9 43H15V80H63L69 60L95 43V112H0Z"),
        ["双人沙发"] = new(nameof(LifeSimulationService.SitDown), 112, 74, "M0 30L9 23L21 31V63H91V31L103 23L112 30V74H0Z"),
        ["秋千"] = new(nameof(LifeSimulationService.SitDown), 112, 107, "M0 17H24L31 80V107H0ZM78 17H112V107H69Z"),
        ["床"] = new(nameof(LifeSimulationService.Sleep), 81, 96, "M0 48L10 40L20 38L40 37L60 38L71 40L81 48V96H0Z"),
        ["双人床"] = new(nameof(LifeSimulationService.Sleep), 111, 112, "M0 57L12 46L25 42H86L99 46L111 57V112H0Z"),
        ["双层床"] = new(nameof(LifeSimulationService.Sleep), 112, 109, "M0 0H12V43H68V25H78V36H112V109H0Z"),
        ["吊床"] = new(nameof(LifeSimulationService.Sleep), 112, 93, "M0 30L18 38L42 49L60 53L83 45L112 26V93H0Z"),
        ["床垫"] = new(nameof(LifeSimulationService.Sleep), 112, 92, "M0 39L90 56L112 92H0Z"),
        ["帐篷"] = new(nameof(LifeSimulationService.Sleep), 112, 89, "M0 0H46L42 22L31 89H0ZM66 0H112V89H53L48 38H77Z"),
        ["睡袋"] = new(nameof(LifeSimulationService.Sleep), 112, 105, "M0 37L36 35L68 42L95 55L112 63V105H0Z"),
        ["浴缸"] = new(nameof(LifeSimulationService.Bathe), 112, 83, "M0 17L8 23L22 28L44 30H56L61 23H85L94 27L106 21L112 16V83H0Z")
    };

    internal RectangleF Bounds(RectangleF area)
    {
        float scale = Math.Min(area.Width / Width, area.Height / Height);
        return new(area.X + (area.Width - Width * scale) / 2, area.Y + (area.Height - Height * scale) / 2, Width * scale, Height * scale);
    }

    internal string Cover(string icon)
    {
        string svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="{Width}" height="{Height}">
              <clipPath id="front"><path d="{Foreground}"/></clipPath>
              <image width="{Width}" height="{Height}" href="{icon}" clip-path="url(#front)"/>
            </svg>
            """;
        return "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
    }
}

internal sealed partial class SimulationWorld
{
    async Task<bool> TryPoseAsync(ChatActivity chat, Rest rest)
    {
        WorldDrop drop = rest.Target;
        if (FindPetAnimation(chat) is not { } pet) return false;
        SimulationItem item = items[drop.Name];
        RectangleF bounds = DesktopBounds(drop);
        string action;
        string front;
        if (rest.Activity == InteractionRules.Fishing)
        {
            action = nameof(LifeSimulationService.SitDown);
            front = FishingForeground();
        }
        else
        {
            if (FurniturePose.Layouts.TryGetValue(drop.Name, out FurniturePose? pose) == false) return false;
            bounds = pose.Bounds(bounds);
            action = pose.Action;
            front = pose.Cover(item.Icon);
        }
        if (await pet.BeginPoseAsync(action, bounds, item.Icon, front, OnInterrupted) == false)
            return false;
        lock (active)
        {
            if (IsCurrent(rest))
            {
                rest.EndPose = pet.EndPoseAsync;
                return true;
            }
        }
        await pet.EndPoseAsync();
        throw new InvalidOperationException("家具使用已中断。");

        void OnInterrupted() => Interrupt(rest.Actor, rest, "桌宠动作被打断");
    }

    // 桌宠的 SVG 图层仅支持裁切。用坐姿画布定位原尺寸鱼竿，避免前景拉伸到整个鱼塘。
    string FishingForeground()
    {
        const string prefix = "data:image/png;base64,";
        const int width = 112, height = 90, x = 53, y = 9;
        byte[] icon = Convert.FromBase64String(GetIcon("fishing-rod")[prefix.Length..]);
        using MemoryStream png = new();
#if WINDOWS
        using MemoryStream source = new(icon);
        using Bitmap rod = new(source);
        using Bitmap layer = new(width, height);
        using (Graphics canvas = Graphics.FromImage(layer)) canvas.DrawImageUnscaled(rod, x, y);
        layer.Save(png, System.Drawing.Imaging.ImageFormat.Png);
#elif ANDROID
        using Bitmap rod = Android.Graphics.BitmapFactory.DecodeByteArray(icon, 0, icon.Length)!;
        using Bitmap layer = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!);
        using (Android.Graphics.Canvas canvas = new(layer)) canvas.DrawBitmap(rod, x, y, null);
        if (layer.Compress(Bitmap.CompressFormat.Png!, 100, png) == false) throw new InvalidDataException("无法编码鱼竿图层。");
#endif
        return prefix + Convert.ToBase64String(png.ToArray());
    }
}
