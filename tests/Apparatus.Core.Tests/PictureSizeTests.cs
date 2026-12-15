using Apparatus.Core.Capture;

namespace Apparatus.Core.Tests;

public class PictureSizeTests
{
    // One byte per pixel tells them apart: pixel n has n in its four channels.
    private static byte[] Picture(int width, int height) =>
        Enumerable.Range(0, width * height).SelectMany(n => new[] { (byte)n, (byte)n, (byte)n, (byte)n }).ToArray();

    private static int[] Pixels(byte[] bgra) => Enumerable.Range(0, bgra.Length / 4).Select(i => (int)bgra[i * 4]).ToArray();

    [Fact]
    public void TheWantedSize_IsReturnedUntouched()
    {
        var picture = Picture(4, 3);
        Assert.Same(picture, PictureSize.Fit(picture, 4, 3, 4, 3));
    }

    [Fact]
    public void ALargerPicture_IsSampled_NotCutAtTheWrongRowWidth()
    {
        // 6 × 6 wanted as 4 × 4 (drawn at 150%): each row comes from one row of the source, never from two.
        var fitted = PictureSize.Fit(Picture(6, 6), 6, 6, 4, 4);

        Assert.Equal(new[] { 0, 2, 3, 5, 12, 14, 15, 17, 18, 20, 21, 23, 30, 32, 33, 35 }, Pixels(fitted));
    }

    [Fact]
    public void APixelShort_RepeatsOnePixel()
    {
        Assert.Equal(new[] { 0, 1, 1, 2, 3, 4, 4, 5 }, Pixels(PictureSize.Fit(Picture(3, 2), 3, 2, 4, 2)));
    }

    [Fact]
    public void APictureThatIsNotTheSizeSaid_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => PictureSize.Fit(Picture(3, 3), 4, 3, 4, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => PictureSize.Fit(Picture(3, 3), 3, 3, 0, 3));
    }
}
