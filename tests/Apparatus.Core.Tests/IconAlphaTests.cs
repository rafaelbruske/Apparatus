using Apparatus.Core.Icons;
using Xunit;

namespace Apparatus.Core.Tests;

public class IconAlphaTests
{
    [Fact]
    public void StraightPixels_AreMultipliedByTheirAlpha()
    {
        // A half transparent white edge, a transparent pixel that kept its color and an opaque one.
        byte[] pixels = { 255, 255, 255, 128, 200, 100, 50, 0, 10, 20, 30, 255 };

        Assert.True(IconAlpha.EnsurePremultiplied(pixels));

        Assert.Equal(new byte[] { 128, 128, 128, 128, 0, 0, 0, 0, 10, 20, 30, 255 }, pixels);
    }

    [Fact]
    public void PremultipliedPixels_AreLeftAlone()
    {
        byte[] pixels = { 100, 60, 20, 128, 0, 0, 0, 0, 255, 255, 255, 255 };
        byte[] before = (byte[])pixels.Clone();

        Assert.False(IconAlpha.EnsurePremultiplied(pixels));

        Assert.Equal(before, pixels);
    }

    [Fact]
    public void RoundingAboveTheAlpha_IsNotTakenForStraightPixels()
    {
        byte[] pixels = { 130, 129, 64, 128 };

        Assert.False(IconAlpha.EnsurePremultiplied(pixels));
    }

    [Fact]
    public void ConvertingTwice_ChangesNothingMore()
    {
        byte[] pixels = { 255, 0, 255, 64 };
        IconAlpha.EnsurePremultiplied(pixels);
        byte[] once = (byte[])pixels.Clone();

        Assert.False(IconAlpha.EnsurePremultiplied(pixels));
        Assert.Equal(once, pixels);
    }
}
