using System.Runtime.InteropServices;

namespace Apparatus.Core.Capture;

/// <summary>
/// A picture drawn by the interface does not have to come out at the size in screen pixels that was wanted: the size is asked for in
/// view units, and at 150% or 175% rounding can miss by a pixel. Everything after it counts in screen pixels, and reading a row with
/// the wrong width turns the picture into interleaved copies, so it is brought to the wanted size first.
/// </summary>
public static class PictureSize
{
    /// <summary>
    /// The BGRA picture of <paramref name="width"/> × <paramref name="height"/> pixels at the target size, taking the nearest pixel.
    /// The same array when it already has that size.
    /// </summary>
    public static byte[] Fit(byte[] bgra, int width, int height, int targetWidth, int targetHeight)
    {
        if (width <= 0 || height <= 0 || bgra.Length != (long)width * height * 4)
            throw new ArgumentException($"The picture does not have {width} × {height} pixels.", nameof(bgra));
        if (targetWidth <= 0 || targetHeight <= 0) throw new ArgumentOutOfRangeException(nameof(targetWidth));
        if (width == targetWidth && height == targetHeight) return bgra;

        var result = new byte[checked(targetWidth * targetHeight * 4)];
        var from = MemoryMarshal.Cast<byte, uint>(bgra.AsSpan());
        var to = MemoryMarshal.Cast<byte, uint>(result.AsSpan());

        var columns = new int[targetWidth];
        for (int x = 0; x < targetWidth; x++) columns[x] = (int)((2L * x + 1) * width / (2L * targetWidth));

        for (int y = 0; y < targetHeight; y++)
        {
            int row = (int)((2L * y + 1) * height / (2L * targetHeight)) * width;
            for (int x = 0; x < targetWidth; x++) to[y * targetWidth + x] = from[row + columns[x]];
        }
        return result;
    }
}
