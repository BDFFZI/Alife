using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Numerics;
using Alife.Function.Rendering;

namespace Alife.Function.LifeSimulation;

internal sealed class SceneLighting
{
    internal void Set(IReadOnlyList<SceneEntity> entities, float dpi, bool underground, TimeOnly time)
    {
        Vector4 daylight = Daylight(underground, time);
        float shift = daylight.W > .9f ? 0 : Math.Clamp((12 - time.Hour - time.Minute / 60f) / 6, -1, 1);
        patches.Clear();
        foreach (SceneEntity entity in entities)
        {
            RectangleF area = entity.Area;
            if (daylight.W > 0 && Lamps.TryGetValue(Path.GetFileNameWithoutExtension(entity.Icon), out Lamp lamp))
            {
                float x = area.Left + area.Width * lamp.X;
                float y = area.Top + area.Height * lamp.Y;
                float reach = lamp.Radius * 1.3f;
                patches.Add(new(x, y, lamp.Radius * .36f, lamp.Radius * .36f, 1.15f));
                patches.Add(new(x, lamp.GlowAtSource ? y : area.Bottom, reach, reach * .92f, 1.05f));
            }
            if (entity.Kind is "ground" or "wall" or "rug" or "animal") continue;
            float length = area.Height * Math.Abs(shift) * .31f;
            patches.Add(new(area.Left + area.Width * .5f + shift * length, area.Bottom + length * .39f,
                area.Width * .48f + length, area.Height * .085f + length * .47f, -.36f));
        }
        if (daylight != sky || dpi != scale || patches.SequenceEqual(previous) == false)
            Array.Clear(original);
        sky = daylight;
        scale = dpi;
        (patches, previous) = (previous, patches);
    }

    internal Sprite[] Compose(Sprite[] sprites)
    {
        if (output.Length != sprites.Length)
        {
            Array.Resize(ref output, sprites.Length);
            Array.Resize(ref original, sprites.Length);
        }

        for (int i = 0; i < sprites.Length; i++)
        {
            Sprite sprite = sprites[i];
            if (original[i] == sprite) continue;
            original[i] = sprite;
            Rectangle frame = sprite.Source ?? new Rectangle(0, 0, sprite.Texture.Width, sprite.Texture.Height);
            SpriteTexture? texture = output[i].Texture;
            if (texture == null || texture.Width != frame.Width || texture.Height != frame.Height)
                texture = new(frame.Width, frame.Height);
            ReadOnlySpan<SpriteTint> colors = Map(sprite, frame);
            texture.TintFrom(sprite.Texture, frame, colors, sprite.FlipX);
            output[i] = sprite with { Texture = texture, Source = null, FlipX = false };
        }
        return output;
    }

    internal static Vector4 Daylight(bool underground, TimeOnly local)
    {
        if (underground) return Night;
        int minute = local.Hour * 60 + local.Minute;
        for (int i = 1; i < Sky.Length; i++)
        {
            (int end, Vector4 next) = Sky[i];
            if (minute > end) continue;
            (int start, Vector4 prior) = Sky[i - 1];
            float t = (float)(minute - start) / (end - start);
            return Vector4.Lerp(prior, next, t * t * (3 - 2 * t));
        }
        return Night;
    }

    // RGB 为环境光倍率，W 为局部暖光的强度。时间与悬浮窗一致，单位为本地分钟。
    static readonly Vector4 Night = new(.32f, .44f, .76f, 1);
    static readonly (int Minute, Vector4 Color)[] Sky = [
        (0, Night), (300, Night), (390, new(1.03f, .94f, .80f, .12f)),
        (495, new(1.04f, .98f, .91f, 0)), (720, new(1, 1, 1, 0)), (900, new(1.04f, .97f, .88f, 0)),
        (1020, new(1.07f, .87f, .70f, .14f)), (1080, new(1.01f, .72f, .53f, .45f)),
        (1170, new(.50f, .46f, .67f, .89f)), (1290, Night), (1440, Night)
    ];

    readonly record struct Lamp(float X, float Y, float Radius, bool GlowAtSource = false);
    static readonly Dictionary<string, Lamp> Lamps = new() {
        ["lamp"] = new(.5f, .26f, 166), ["desk-lamp"] = new(.68f, .36f, 86),
        ["wall-lamp"] = new(.68f, .34f, 114), ["pendant-lamp"] = new(.5f, .895f, 155),
        ["paper-lantern"] = new(.5f, .49f, 105), ["bedside-lamp"] = new(.5f, .31f, 72),
        ["garden-lamp"] = new(.5f, .55f, 134), ["desk"] = new(.22f, .13f, 106),
        ["streetlight"] = new(.5f, .32f, 156), ["lantern"] = new(.5f, .70f, 124),
        ["lit-support"] = new(.29f, .36f, 169), ["candle"] = new(.5f, .19f, 76),
        // 炉口未必在贴图中线上，按整段动画的火焰中心定位，避免光斑追着火苗跳动。
        ["furnace"] = new(.54f, .715f, 146, true), ["kiln"] = new(.48f, .80f, 136, true),
        ["fireplace"] = new(.51f, .74f, 192, true), ["oven"] = new(.49f, .645f, 120, true),
        ["grill"] = new(.5f, .44f, 86, true), ["campfire"] = new(.51f, .465f, 137, true)
    };

    readonly record struct Patch(float X, float Y, float Width, float Height, float Strength)
    {
        public float Intensity(float x, float y)
        {
            float u = (x - X) / Width, v = (y - Y) / Height;
            float distance = u * u + v * v;
            if (distance >= 1) return 0;
            float weight = 1 - distance;
            return Strength * weight * weight / (1 + 2 * distance);
        }
    }

    Vector4 sky;
    float scale;
    List<Patch> patches = [], previous = [];
    readonly List<Patch> nearby = [];
    Sprite[] original = [], output = [];
    SpriteTint[] pixels = new SpriteTint[1];

    ReadOnlySpan<SpriteTint> Map(Sprite sprite, Rectangle frame)
    {
        Rectangle bounds = sprite.Bounds;
        float left = bounds.Left / scale, top = bounds.Top / scale;
        float right = bounds.Right / scale, bottom = bounds.Bottom / scale;
        nearby.Clear();
        foreach (Patch patch in previous)
        {
            if (patch.Strength < 0 && sprite.Z != SceneFrames.GroundDepth) continue;
            if (left < patch.X + patch.Width && right > patch.X - patch.Width &&
                top < patch.Y + patch.Height && bottom > patch.Y - patch.Height)
                nearby.Add(patch);
        }
        if (nearby.Count == 0)
        {
            pixels[0] = Tint(0, 0);
            return pixels.AsSpan(0, 1);
        }
        int length = frame.Width * frame.Height;
        if (pixels.Length < length) pixels = new SpriteTint[length];
        float dx = (right - left) / frame.Width, dy = (bottom - top) / frame.Height;
        int index = 0;
        for (int row = 0; row < frame.Height; row++)
        {
            float y = top + (row + .5f) * dy;
            for (int col = 0; col < frame.Width; col++)
            {
                float x = left + (col + .5f) * dx;
                float light = 0, shadow = 0;
                foreach (Patch patch in nearby)
                {
                    float value = patch.Intensity(x, y);
                    light += Math.Max(value, 0);
                    shadow = Math.Min(shadow, value);
                }
                pixels[index++] = Tint(light, shadow);
            }
        }
        return pixels.AsSpan(0, length);
    }

    SpriteTint Tint(float light, float shadow)
    {
        float warmth = Math.Min(1, light * sky.W);
        Vector3 ambient = new(sky.X, sky.Y, sky.Z);
        Vector3 color = Vector3.Lerp(ambient, new(1.24f, 1.01f, .61f), warmth);
        Vector3 offset = Vector3.Lerp(new Vector3(.035f, .040f, .07f) * sky.W, new(.075f, .036f, .01f), warmth);
        return new(color * (1 + shadow), offset);
    }
}
