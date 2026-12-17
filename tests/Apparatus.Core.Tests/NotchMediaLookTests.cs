using Apparatus.Core.Notch;
using Xunit;

namespace Apparatus.Core.Tests;

public class NotchMediaLookTests
{
    [Theory]
    [InlineData("", 20)]
    [InlineData(null, 20)]
    [InlineData("whatever", 20)]
    [InlineData("cover", 20)]   // saved by the versions before the level could be chosen
    [InlineData(" COVER ", 20)]
    [InlineData("cover:80", 80)]
    [InlineData("cover:0", 0)]
    [InlineData("cover:250", 100)]
    [InlineData("cover:-5", 0)]
    [InlineData("cover:abc", 20)]
    public void TheArgument_IsReadForgivingly(string? arg, int blur) => Assert.Equal(blur, NotchMediaLook.Parse(arg).Blur);

    [Fact]
    public void WhatIsWritten_IsReadBack_AndTheUsualLevelIsWrittenAsNothing()
    {
        Assert.Equal("", NotchMediaLook.Format(NotchMediaLook.DefaultBlur));
        Assert.Equal("cover:80", NotchMediaLook.Format(80));
        Assert.Equal("cover:100", NotchMediaLook.Format(900));

        foreach (int level in NotchMediaLook.BlurLevels)
            Assert.Equal(level, NotchMediaLook.Parse(NotchMediaLook.Format(level)).Blur);
    }

    [Fact]
    public void TheMoreTheBlur_TheFewerThePixelsTheCoverIsDecodedAt()
    {
        Assert.Equal(160, new NotchMediaLook(0).DecodeWidth);
        Assert.Equal(8, new NotchMediaLook(100).DecodeWidth);

        int before = int.MaxValue;
        foreach (int level in NotchMediaLook.BlurLevels)
        {
            int width = new NotchMediaLook(level).DecodeWidth;
            Assert.InRange(width, 8, 160);
            Assert.True(width < before, $"{level} % must be softer than the level before");
            before = width;
        }
    }

    [Fact]
    public void TheMediaCardKeepsItsLevelThroughNormalize()
    {
        var pages = new List<NotchPage> { new() { Cards = { NotchCatalog.NewCard(NotchCatalog.Media, "cover:80") } } };

        Assert.Equal("cover:80", NotchLayout.Normalize(pages)[0].Cards[0].Arg);
    }
}
