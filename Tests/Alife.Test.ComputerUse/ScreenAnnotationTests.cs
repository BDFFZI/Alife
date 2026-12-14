using System.Drawing;
using Alife.Function.ComputerUse;
using NUnit.Framework;
using SkiaSharp;

namespace Alife.Test.ComputerUse;

public class ScreenAnnotationTests
{
    [Test]
    public void NormalizeRegionUsesScreenEdgeWhenWidthAndHeightAreZero()
    {
        Rectangle region = ScreenAnnotation.NormalizeRegion(new Size(1920, 1080), 100, 200, 0, 0);
        Assert.That(region, Is.EqualTo(Rectangle.FromLTRB(100, 200, 1920, 1080)));
    }

    [Test]
    public void NormalizeRegionClampsToScreen()
    {
        Rectangle region = ScreenAnnotation.NormalizeRegion(new Size(1920, 1080), 1800, 1000, 500, 500);
        Assert.That(region, Is.EqualTo(Rectangle.FromLTRB(1800, 1000, 1920, 1080)));
    }

    [Test]
    public void NormalizeRegionClampsExtremelyLargeSize()
    {
        Rectangle region = ScreenAnnotation.NormalizeRegion(new Size(1920, 1080), 100, 100, int.MaxValue, int.MaxValue);
        Assert.That(region, Is.EqualTo(Rectangle.FromLTRB(100, 100, 1920, 1080)));
    }

    [Test]
    public void NormalizeRegionRejectsAreaSmallerThanSixPixels()
    {
        Assert.That(
            () => ScreenAnnotation.NormalizeRegion(new Size(1920, 1080), 10, 10, 5, 100),
            Throws.ArgumentException);
    }

    [Test]
    public void RenderDownscalesLongEdgeTo1280()
    {
        using SKBitmap screen = new(new SKImageInfo(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using SKBitmap image = ScreenAnnotation.Render(screen, new Rectangle(0, 0, 1920, 1080), null);
        Assert.That(image.Width, Is.EqualTo(1280));
        Assert.That(image.Height, Is.EqualTo(720));
    }

    [Test]
    public void RenderKeepsSmallRegionUnscaled()
    {
        using SKBitmap screen = new(new SKImageInfo(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using SKBitmap image = ScreenAnnotation.Render(screen, new Rectangle(100, 100, 800, 600), null);
        Assert.That(image.Width, Is.EqualTo(800));
        Assert.That(image.Height, Is.EqualTo(600));
    }

    [Test]
    public void RenderCapsLongEdgeOnPortraitScreens()
    {
        using SKBitmap screen = new(new SKImageInfo(1080, 1920, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using SKBitmap image = ScreenAnnotation.Render(screen, new Rectangle(0, 0, 1080, 1920), null);
        Assert.That(image.Width, Is.EqualTo(720));
        Assert.That(image.Height, Is.EqualTo(1280));
    }

    [Test]
    public void DescribeReturnsImageResolution()
    {
        string description = ScreenAnnotation.Describe(new Size(1280, 720));
        Assert.That(description, Is.EqualTo("图片分辨率：1280×720，坐标按图片像素。"));
    }
}
