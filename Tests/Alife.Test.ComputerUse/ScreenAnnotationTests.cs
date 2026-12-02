using System.Drawing;
using Alife.Function.ComputerUse;
using NUnit.Framework;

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
    public void FitSizeKeepsAspectRatioAndDoesNotUpscale()
    {
        Assert.That(ScreenAnnotation.FitSize(new Rectangle(0, 0, 1920, 1080)), Is.EqualTo(new Size(1280, 720)));
        Assert.That(ScreenAnnotation.FitSize(new Rectangle(0, 0, 800, 600)), Is.EqualTo(new Size(800, 600)));
    }

    [Test]
    public void FitSizeCapsLongEdgeOnPortraitScreens()
    {
        Assert.That(ScreenAnnotation.FitSize(new Rectangle(0, 0, 1080, 1920)), Is.EqualTo(new Size(720, 1280)));
    }

    [Test]
    public void ScaleOfMatchesRenderedImageWidth()
    {
        Assert.That(ScreenAnnotation.ScaleOf(new Rectangle(0, 0, 1600, 1000)), Is.EqualTo(0.8).Within(0.0001));
    }

    [Test]
    public void DescribeReturnsOnlyRegionRect()
    {
        string description = ScreenAnnotation.Describe(new Rectangle(100, 200, 800, 600));
        Assert.That(description, Is.EqualTo("截图 Rect：(x=100, y=200, width=800, height=600)"));
    }
}
