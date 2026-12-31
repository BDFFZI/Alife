using System;
using System.Drawing;
using System.Linq;
using System.Numerics;
using Alife.Function.LifeSimulation;
using Alife.Function.Rendering;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public class SceneLightingTests
{
    [Test]
    public void TintUsesOnlyCurrentFrameAndPreservesPremultipliedAlpha()
    {
        SpriteTexture source = new(3, 1);
        source.Update([255, 0, 0, 255, 100, 50, 0, 128, 17, 90, 255, 0]);
        byte[] snapshot = source.Pixels.ToArray();
        SpriteTexture output = new(2, 1);
        output.TintFrom(source, new(1, 0, 2, 1), [new(new(3, 1, 1), new(0, .25f, .5f))], true);
        Assert.That(output.Pixels, Is.EqualTo(new byte[] { 0, 0, 0, 0, 128, 57, 64, 128 }));
        Assert.That(source.Pixels, Is.EqualTo(snapshot));
        Assert.Throws<ArgumentException>(() => output.TintFrom(source, new(2, 0, 2, 1), [], false));
    }

    [TestCase(1)]
    [TestCase(2)]
    public void MovingALightOnlyWarmsNearbyPixelsAndRemovalRestoresNight(int dpi)
    {
        SceneLighting lighting = new();
        SceneEntity lamp = new("lamp", "../Icons/lamp.png", "furniture", new(0, 0, 20, 40), true);
        SpriteTexture texture = new(12, 1);
        texture.Update(Enumerable.Repeat(new byte[] { 200, 200, 200, 255 }, texture.Width).SelectMany(pixel => pixel).ToArray());
        Sprite[] scene = [new("desk", texture, new(0, 30 * dpi, 240 * dpi, 20 * dpi), -4, new(2, 1, 10, 10))];
        lighting.Set([], dpi, false, new(22, 0));
        Sprite dark = lighting.Compose(scene).Single();
        byte[] night = dark.Texture.Pixels.ToArray();
        Assert.That(night[0], Is.LessThan(night[2]));
        Assert.That(dark.HitBox, Is.EqualTo(scene[0].HitBox));
        lighting.Set([lamp], dpi, false, new(22, 0));
        Sprite lit = lighting.Compose(scene).Single();
        Assert.That(lit.Texture, Is.SameAs(dark.Texture));
        Assert.That(lit.Texture.Pixels[0], Is.GreaterThan(lit.Texture.Pixels[2]));
        // 落地灯外圈半径 166 × 1.3，距灯 200 像素处仍有余光，220 像素处恢复夜色。
        int inner = lit.Texture.Pixels[5 * 4], outer = lit.Texture.Pixels[10 * 4];
        Assert.That(inner, Is.GreaterThan(outer));
        Assert.That(outer, Is.GreaterThan(night[0]));
        Assert.That(lit.Texture.Pixels[^4], Is.EqualTo(night[^4]));
        int version = lit.Texture.Version;
        lighting.Set([lamp], dpi, false, new(22, 0));
        Assert.That(lighting.Compose(scene)[0].Texture.Version, Is.EqualTo(version));
        lighting.Set([lamp with { Area = new(220, 0, 20, 40) }], dpi, false, new(22, 0));
        byte[] moved = lighting.Compose(scene)[0].Texture.Pixels;
        Assert.That(moved[0], Is.EqualTo(night[0]));
        Assert.That(moved[^4], Is.GreaterThan(moved[^2]));
        lighting.Set([], dpi, false, new(22, 0));
        Assert.That(lighting.Compose(scene)[0].Texture.Pixels, Is.EqualTo(night));
        lighting.Set([], dpi, false, new(12, 0));
        Assert.That(lighting.Compose(scene)[0].Texture.Pixels, Is.EqualTo(texture.Pixels));
        lighting.Set([], dpi, true, new(12, 0));
        Assert.That(lighting.Compose(scene)[0].Texture.Pixels, Is.EqualTo(night));
    }

    [TestCase("furnace", 101, 110, 54, 78)]
    [TestCase("kiln", 107, 101, 51, 80)]
    [TestCase("fireplace", 110, 108, 56, 79)]
    [TestCase("oven", 92, 89, 45, 57)]
    [TestCase("grill", 77, 80, 38, 35)]
    [TestCase("campfire", 68, 70, 34, 32)]
    public void FirelightFallsOffAroundTheVisibleFlame(string icon, int width, int height, int x, int y)
    {
        SceneEntity fire = new(icon, $"../Icons/{icon}.png", "furniture", new(0, 0, width, height), true);
        SceneLighting lighting = new();
        lighting.Set([fire], 1, false, new(22, 30));
        SpriteTexture gray = new(1, 1);
        gray.Update([160, 160, 160, 255]);
        Sprite[] probes = lighting.Compose([
            new("left", gray, new(x - 60, y, 1, 1), -4),
            new("right", gray, new(x + 60, y, 1, 1), -4),
            new("above", gray, new(x, y - 60, 1, 1), -4),
            new("below", gray, new(x, y + 60, 1, 1), -4)
        ]);
        Assert.That(probes[0].Texture.Pixels[0], Is.EqualTo(probes[1].Texture.Pixels[0]).Within(3));
        Assert.That(probes[2].Texture.Pixels[0], Is.EqualTo(probes[3].Texture.Pixels[0]).Within(3));
    }

    [TestCase("lantern", 32, 50, 16, 35, 16, 5)]
    [TestCase("lit-support", 160, 146, 46, 53, 80, 64)]
    public void MineLightIsStrongerAtTheFlameThanAtTheHandleOrSupport(
        string icon, int width, int height, int x, int y, int frameX, int frameY)
    {
        SceneEntity lamp = new(icon, $"../Icons/{icon}.png", "furniture", new(0, 0, width, height), true);
        SceneLighting lighting = new();
        lighting.Set([lamp], 1, true, new(12, 0));
        SpriteTexture gray = new(1, 1);
        gray.Update([120, 120, 120, 255]);
        Sprite[] probes = lighting.Compose([
            new("flame", gray, new(x, y, 1, 1), -4),
            new("frame", gray, new(frameX, frameY, 1, 1), -4)
        ]);
        Assert.That(probes[0].Texture.Pixels[0], Is.GreaterThan(probes[1].Texture.Pixels[0]));
    }

    [Test]
    public void DaylightIsContinuousAtMidnightAndAcrossMinutes()
    {
        Vector4 last = SceneLighting.Daylight(false, new(23, 59));
        for (int minute = 0; minute < 1440; minute++)
        {
            Vector4 next = SceneLighting.Daylight(false, new(minute / 60, minute % 60));
            Assert.That(Vector4.Distance(last, next), Is.LessThan(.025f));
            last = next;
        }
    }
}
