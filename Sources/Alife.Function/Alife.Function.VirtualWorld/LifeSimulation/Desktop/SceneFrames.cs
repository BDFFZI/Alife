using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Alife.Function.Rendering;

namespace Alife.Function.LifeSimulation;

internal readonly record struct SceneEntity(string Id, string Icon, string Kind, RectangleF Area, bool Single, int Trim = 0, PotVisual? Pot = null);

internal sealed class SceneFrames(string resources)
{
    internal const int GroundDepth = -7;
    internal Sprite[] Sprites { get; private set; } = [];
    internal int Delay { get; private set; } = -1;

    internal void Set(IEnumerable<SceneEntity> visible, IReadOnlyDictionary<string, SimulationEffect> effects, long now, float dpi)
    {
        Dictionary<string, Actor> next = [];
        HashSet<string> used = [];
        pots.Clear();
        int index = 0;
        foreach (SceneEntity entity in visible)
        {
            if (entity.Pot is PotVisual pot)
            {
                // 同一实体的盆身、表面、植株相邻提交，同层按提交顺序绘制。
                string vessel = pot.Vessel == "hydro" ? "hydro-pot" : "pot";
                used.Add(vessel);
                RectangleF area = entity.Area;
                Rectangle body = Physical(area.Left + 3, area.Top, area.Right - 3, area.Bottom, dpi);
                Rectangle surface = Physical(area.Left, area.Top, area.Right, area.Bottom, dpi);
                pots.Add((index++, new(entity.Id, Load(vessel).Texture, body, PlantDepth)));
                pots.Add((index++, new(entity.Id, surfaces.Get(pot), surface, PlantDepth)));
                if (pot.Planted == false) continue;
            }
            string name = Path.GetFileNameWithoutExtension(entity.Icon);
            Sheet sheet = Load(name);
            used.Add(name);
            Rectangle bounds = Fit(entity, sheet, dpi);
            actors.TryGetValue(entity.Id, out Actor? prior);
            // 风速按桌面逻辑像素计算，拖动后直接跟随新位置的风。
            int offset = sheet.Sways
                ? -(int)MathF.Round((entity.Area.Left + entity.Area.Width * .5f) / WindPixelsPerFrame)
                : StringComparer.Ordinal.GetHashCode(entity.Id) & 65535;
            Actor actor = new(entity.Id, sheet, bounds, entity.Kind, entity.Single, offset, entity.Trim) { Index = index++ };
            if (prior != null && prior.Sheet == sheet)
            {
                actor.Flip = prior.Flip;
                if (prior.Bounds == bounds)
                {
                    actor.Origin = prior.Origin;
                    actor.Start = prior.Start;
                    actor.Effect = prior.Effect;
                }
            }
            if (effects.TryGetValue(entity.Id, out SimulationEffect? effect) && (effect.Action != "walk" || prior?.Sheet == sheet))
            {
                actor.Start = now;
                actor.Effect = effect.Action;
                actor.Origin = prior?.Bounds ?? bounds;
                if (effect.Action == "walk") actor.Flip = effect.Flip;
            }
            next.Add(entity.Id, actor);
        }
        actors = next;
        foreach (string name in sheets.Keys)
            if (used.Contains(name) == false) sheets.Remove(name);
        if (Sprites.Length != index) Sprites = new Sprite[index];
    }

    internal bool Draw(long now)
    {
        bool changed = false;
        int delay = int.MaxValue;
        foreach ((int index, Sprite sprite) in pots) Store(index, sprite);
        foreach (Actor actor in actors.Values) Store(actor.Index, actor.Draw(now, ref delay));
        Delay = delay == int.MaxValue ? -1 : delay;
        return changed;

        void Store(int index, Sprite sprite)
        {
            if (Sprites[index] == sprite) return;
            Sprites[index] = sprite;
            changed = true;
        }
    }

    const int PlantDepth = -3;
    const int FrameMilliseconds = 125;
    const float WindPixelsPerFrame = 695f * FrameMilliseconds / 1000;

    sealed record Sheet(string Name, SpriteTexture Texture, string Motion)
    {
        // 往返动画只保存单程，两个端点各播放一次。
        public int Columns { get; } = Motion switch {
            "" => 1, "Animals" or "Glint" => 4, "Ember" => 6,
            "Ripple" => Name == "pond" ? 8 : 6, "Crown" => 11, "Leaves" => 8, "Lamp" => 10,
            "Gear" => Name switch { "clock" => 8, "watermill" => 6, _ => 16 },
            _ => throw new InvalidDataException(Motion)
        };
        public int Interval { get; } = Name == "pond" ? 3 * FrameMilliseconds : FrameMilliseconds;
        public bool Sways => Motion is "Crown" or "Leaves";
        public bool Oscillates => Sways || Motion == "Lamp" || Name == "clock";

        public Rectangle Frame(int index)
        {
            int width = Texture.Width / Columns;
            int height = Motion == "Animals" ? Texture.Height / 4 : Texture.Height;
            return new(index % Columns * width, index / Columns * height, width, height);
        }
    }

    sealed class Actor(string id, Sheet sheet, Rectangle bounds, string kind, bool single, int offset, int trim)
    {
        public int Index { get; init; }
        public Sheet Sheet => sheet;
        public Rectangle Bounds => bounds;
        public long Start { get; set; }
        public Rectangle Origin { get; set; }
        public string? Effect { get; set; }
        public bool Flip { get; set; }

        public Sprite Draw(long now, ref int delay)
        {
            long elapsed = now - Start;
            Rectangle area = bounds;
            int frame = 0;
            long tick = now / sheet.Interval + offset;
            int remaining = sheet.Interval - (int)(now % sheet.Interval);
            if (Effect != null && elapsed >= (Effect switch { "walk" => 900, "feed" => 8 * FrameMilliseconds, _ => 760 }))
                Effect = null;
            if (Effect == "walk")
            {
                float t = Math.Min(1, elapsed / 850f);
                float progress = t * t * (3 - 2 * t);
                area.X = (int)MathF.Round(Origin.X + (bounds.X - Origin.X) * progress);
                area.Y = (int)MathF.Round(Origin.Y + (bounds.Y - Origin.Y) * progress);
                if (sheet.Name == "rabbit") area.Y -= (int)(Math.Abs(Math.Sin(t * Math.PI * 2)) * bounds.Height * .17);
                delay = Math.Min(delay, 40);
            }
            if (sheet.Motion == "Animals" && single)
            {
                // 四行依次为表情、步伐和两行连续的进食动作。
                int step = (int)(elapsed / FrameMilliseconds);
                frame = Effect switch {
                    "walk" => 4 + step % 4,
                    "comfort" => step is 0 or >= 5 ? 1 : 3,
                    "refuse" => step < 3 ? 2 : 1,
                    "feed" => 8 + step,
                    _ => Idle(tick)
                };
                if (Effect != null) remaining = FrameMilliseconds - (int)(elapsed % FrameMilliseconds);
                delay = Math.Min(delay, remaining);
            }
            else if (sheet.Motion == "Glint")
            {
                int step = (int)(tick % 73);
                if (step < sheet.Columns) frame = step;
                else remaining += (73 - step) * FrameMilliseconds;
                delay = Math.Min(delay, remaining);
            }
            else if (sheet.Columns > 1 && sheet.Motion != "Animals")
            {
                int cycle = sheet.Oscillates ? 2 * (sheet.Columns - 1) : sheet.Columns;
                int step = (int)(tick % cycle);
                if (step < 0) step += cycle;
                frame = step < sheet.Columns ? step : cycle - step;
                delay = Math.Min(delay, remaining);
            }
            if (Effect == "mine" && elapsed < 260)
            {
                area.X += (int)Math.Round(Math.Sin(elapsed * Math.PI / 110) * bounds.Width * .035);
                delay = Math.Min(delay, 40);
            }
            if (Effect == "grow" && elapsed < 440)
            {
                int lift = (int)(bounds.Height * .36 * (1 - elapsed / 440f));
                area.Y += lift;
                area.Height -= lift;
                delay = Math.Min(delay, 55);
            }
            Rectangle source = sheet.Frame(frame);
            source.Height -= trim;
            return new(id, sheet.Texture, area, depth, Source: source, FlipX: Flip);
        }

        readonly int depth = kind switch {
            "ground" => GroundDepth, "wall" or "rug" => -6, "surface" => -5,
            "plant" => PlantDepth, "animal" => -2, _ => -4
        };

        static int Idle(long tick) => (tick % 65) switch {
            0 or 39 => 1,
            12 or 18 or 47 or 52 => 9,
            13 or 17 or 48 or 51 => 10,
            14 or 15 => 11,
            16 or 49 or 50 => 13,
            26 or 30 => 14,
            >= 27 and <= 29 => 2,
            _ => 0
        };
    }

    readonly Dictionary<string, string> atlases = Directory.EnumerateFiles(Path.Combine(resources, "Motion"), "*.png",
        SearchOption.AllDirectories).ToDictionary(path => Path.GetFileNameWithoutExtension(path));
    readonly Dictionary<string, Sheet> sheets = [];
    readonly PotSurfaces surfaces = new();
    readonly List<(int Index, Sprite Sprite)> pots = [];
    Dictionary<string, Actor> actors = [];

    Sheet Load(string name)
    {
        if (sheets.TryGetValue(name, out Sheet? sheet)) return sheet;
        bool animated = atlases.TryGetValue(name, out string? path);
        string motion = animated ? Path.GetFileName(Path.GetDirectoryName(path))! : "";
        sheet = new(name, SpriteTexture.Load(path ?? Path.Combine(resources, "Icons", name + ".png")), motion);
        sheets.Add(name, sheet);
        return sheet;
    }

    static Rectangle Fit(SceneEntity entity, Sheet sheet, float dpi)
    {
        Rectangle image = sheet.Frame(0);
        RectangleF area = entity.Area;
        float width = area.Width, height = area.Height;
        float bottom = area.Bottom;
        if (entity.Kind == "animal")
        {
            height = width *= 1.48f;
            bottom += 4;
        }
        if (entity.Kind == "plant")
        {
            image.Height -= entity.Trim;
            width = image.Width;
            height = image.Height;
            bottom = area.Top + 8;
        }
        float scale = Math.Min(width / image.Width, height / image.Height);
        float left = area.Left + (area.Width - image.Width * scale) * .5f;
        float top = bottom - (height + image.Height * scale) * .5f;
        // 行走时坐标的小数部分会变，不能让它影响动物的像素尺寸。
        if (entity.Kind == "animal")
            return new((int)MathF.Round(left * dpi), (int)MathF.Round(top * dpi),
                (int)MathF.Round(image.Width * scale * dpi), (int)MathF.Round(image.Height * scale * dpi));
        // 共享边缘只舍入一次，避免非整数 DPI 下相邻地块出现缝隙。
        return Physical(left, top, left + image.Width * scale, top + image.Height * scale, dpi);
    }

    static Rectangle Physical(float left, float top, float right, float bottom, float dpi) =>
        Rectangle.FromLTRB((int)MathF.Round(left * dpi), (int)MathF.Round(top * dpi),
            (int)MathF.Round(right * dpi), (int)MathF.Round(bottom * dpi));
}
