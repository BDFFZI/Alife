using System;
using System.Collections.Generic;
using System.Drawing;
using Alife.Function.Rendering;
using SkiaSharp;

namespace Alife.Function.DeskPet;

internal sealed class PetCaptions(VideoLayout layout)
{
    public void Subtitle(string? text, bool reaction = false)
    {
        long now = Environment.TickCount64;
        if (text is null) { speech = syllables = ""; speaking = false; until = 0; dirty = true; return; }
        if (reaction && (working || thought.Length > 0 || speaking && now < until || speech == text && now < until)) return;
        if (text.Length == 0)
        {
            if (speaking) until = now + 250;
            syllables = "";
            return;
        }
        bool append = speaking && reaction == false && now < until;
        if (append == false) scrollStart = now;
        speech = append ? speech + "\n" + text : text;
        speaking = !reaction;
        thought = "";
        syllables = reaction ? "" : text;
        syllableStart = now;
        until = reaction ? now + Math.Max(1500, text.Length * 150L) : long.MaxValue;
        dirty = true;
    }

    public void Working(bool active)
    {
        working = active;
        if (active == false && speaking) Subtitle("");
        dirty = true;
    }

    public void Thought(string text)
    {
        thought = text;
        if (thought.Length > 0) Subtitle(null);
        dirty = true;
    }

    public int MouthLevel()
    {
        int index = (int)((Environment.TickCount64 - syllableStart) / 150);
        if (index < 0 || index >= syllables.Length || char.IsLetterOrDigit(syllables, index) == false) return 0;
        ReadOnlySpan<int> rhythm = [1, 2, 3, 2, 1, 2, 2, 1, 2, 3, 3, 2];
        return rhythm[index % rhythm.Length];
    }

    public Sprite? Draw(Rectangle actor)
    {
        long now = Environment.TickCount64;
        if (until != 0 && now >= until)
        {
            speech = syllables = "";
            speaking = false;
            until = 0;
            dirty = true;
        }
        string text = speech.Length > 0 ? speech : thought.Length > 0 ? thought : working ? "•••" : "";
        if (text.Length == 0) return null;
        float dpi = layout.Dpi;
        bool below = actor.Top < 94 * dpi;
        int scroll = speech.Length == 0 ? 0 : (int)((now - scrollStart) / 1050);
        if (dirty || texture == null || below != wasBelow || scroll != offset && hasMore)
        {
            texture = Render(text, below, scroll, dpi);
            dirty = false;
            wasBelow = below;
            offset = scroll;
        }
        int x = Math.Clamp(actor.X + (actor.Width - texture.Width) / 2, (int)(layout.Area.Left * dpi),
            (int)(layout.Area.Right * dpi) - texture.Width);
        int y = below ? actor.Bottom : actor.Top - texture.Height;
        return new("caption", texture, new(x, y, texture.Width, texture.Height), Z: 200, HitBox: Rectangle.Empty);
    }

    bool working, speaking, dirty, wasBelow, hasMore;
    long until, syllableStart, scrollStart;
    int offset;
    string speech = "", syllables = "", thought = "";
    SpriteTexture? texture;

    SpriteTexture Render(string text, bool below, int scroll, float dpi)
    {
        using SKTypeface face = OperatingSystem.IsWindows()
            ? SKTypeface.FromFamilyName("Microsoft YaHei UI")
            : SKFontManager.Default.MatchCharacter('这');
        using SKFont font = new(face, 14);
        List<string> rows = [];
        float max = Math.Min(260, Math.Max(1, layout.Area.Width - 30));
        foreach (string paragraph in text.Split('\n'))
        {
            int start = 0;
            while (start < paragraph.Length)
            {
                int count = (int)font.BreakText(paragraph.AsSpan(start), max);
                if (count == 0) count = char.IsSurrogatePair(paragraph, start) ? 2 : 1;
                rows.Add(paragraph.Substring(start, count));
                start += count;
            }
        }
        int top = Math.Min(scroll, Math.Max(0, rows.Count - 3));
        hasMore = top + 3 < rows.Count;
        float width = 48, height = 16 + 20 * Math.Min(3, rows.Count);
        for (int i = top; i < Math.Min(rows.Count, top + 3); i++)
            width = Math.Max(width, font.MeasureText(rows[i]) + 26);
        using SKBitmap bitmap = new((int)Math.Ceiling(width * dpi), (int)Math.Ceiling((height + 10) * dpi),
            SKColorType.Rgba8888, SKAlphaType.Premul);
        using SKCanvas canvas = new(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(dpi);
        if (below) canvas.Translate(0, 10);
        using SKPaint paint = new() { IsAntialias = true, Color = new(80, 60, 72) };
        canvas.DrawRoundRect(0, 0, width, height, 6, 6, paint);
        using SKPath tip = new();
        float edge = below ? 0 : height;
        tip.MoveTo(width / 2 - 8, edge);
        tip.LineTo(width / 2, edge + (below ? -8 : 8));
        tip.LineTo(width / 2 + 8, edge);
        tip.Close();
        canvas.DrawPath(tip, paint);
        paint.Color = thought.Length > 0 ? new(184, 169, 222) : new(239, 181, 116);
        canvas.DrawRoundRect(2, 2, width - 4, height - 4, 4, 4, paint);
        paint.Color = thought.Length > 0 ? new(245, 241, 255) : new(255, 248, 230);
        canvas.DrawRoundRect(4, 4, width - 8, height - 8, 3, 3, paint);
        paint.Color = new(65, 47, 56);
        for (int i = top; i < Math.Min(rows.Count, top + 3); i++)
            canvas.DrawText(rows[i], 13, 23 + (i - top) * 20, SKTextAlign.Left, font, paint);
        return PetArtwork.Texture(bitmap);
    }
}
