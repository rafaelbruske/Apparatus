namespace Apparatus.Core.Capture;

/// <summary>A rectangle of whole pixels of a picture.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>
    /// The pixels touched by an area given in DIPs, kept inside the picture. It rounds outwards: a blur that stopped half a pixel
    /// short would leave a readable line of what it hides.
    /// </summary>
    public static PixelRect Covering(RectD area, double scale, int pictureWidth, int pictureHeight)
    {
        if (area.IsEmpty) return default;
        // The tiny tolerance keeps an area that is exact in pixels from growing by one because of the division and multiplication.
        int left = Math.Clamp((int)Math.Floor(area.X * scale + 1e-6), 0, pictureWidth);
        int top = Math.Clamp((int)Math.Floor(area.Y * scale + 1e-6), 0, pictureHeight);
        int right = Math.Clamp((int)Math.Ceiling(area.Right * scale - 1e-6), 0, pictureWidth);
        int bottom = Math.Clamp((int)Math.Ceiling(area.Bottom * scale - 1e-6), 0, pictureHeight);
        return new PixelRect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    public RectD ToDips(double scale) => new(X / scale, Y / scale, Width / scale, Height / scale);
}

/// <summary>
/// Hides a part of a captured picture (passwords, keys, personal data). Pictures are top-down BGRA, 4 bytes per pixel.
/// </summary>
public static class Redaction
{
    public const int MinStrength = 1, MaxStrength = 100, DefaultStrength = 60;

    public static int ClampStrength(int strength) => Math.Clamp(strength, MinStrength, MaxStrength);

    /// <summary>The side, in physical pixels, of the squares the picture is reduced to: 3 at 1 %, 20 at 60 %, 32 at 100 % (on a 100 % screen).</summary>
    public static int CellSize(int strength, double scale) => Math.Max(2, (int)Math.Round((3 + ClampStrength(strength) * 0.29) * scale));

    /// <summary>The side of the squares of <see cref="Conceal"/>.</summary>
    public static int ConcealBlockSize(double scale) => Math.Max(4, (int)Math.Round(8 * scale));

    /// <summary>
    /// A blurred copy of the area. Each square of <paramref name="cell"/> pixels is first reduced to its average colour, and the
    /// picture is rebuilt from those averages alone: the detail is thrown away, not merely smeared, so it cannot be sharpened back.
    /// </summary>
    public static byte[] Blur(byte[] bgra, int pictureWidth, PixelRect area, int cell)
    {
        if (area.IsEmpty) return Array.Empty<byte>();
        cell = Math.Max(1, cell);
        int cols = (area.Width + cell - 1) / cell, rows = (area.Height + cell - 1) / cell;
        var averages = new double[cols * rows * 3];
        for (int row = 0; row < rows; row++)
        {
            for (int col = 0; col < cols; col++)
            {
                long b = 0, g = 0, r = 0;
                int count = 0;
                for (int y = row * cell; y < Math.Min(area.Height, (row + 1) * cell); y++)
                {
                    int i = ((area.Y + y) * pictureWidth + area.X + col * cell) * 4;
                    for (int x = col * cell; x < Math.Min(area.Width, (col + 1) * cell); x++, i += 4, count++)
                    {
                        b += bgra[i];
                        g += bgra[i + 1];
                        r += bgra[i + 2];
                    }
                }
                int at = (row * cols + col) * 3;
                averages[at] = (double)b / count;
                averages[at + 1] = (double)g / count;
                averages[at + 2] = (double)r / count;
            }
        }

        var result = new byte[area.Width * area.Height * 4];
        for (int y = 0; y < area.Height; y++)
        {
            // Between the centres of the squares the colour goes smoothly from one to the next.
            double fy = Math.Clamp((y + 0.5) / cell - 0.5, 0, rows - 1);
            int y0 = (int)fy, y1 = Math.Min(y0 + 1, rows - 1);
            double ty = fy - y0;
            for (int x = 0; x < area.Width; x++)
            {
                double fx = Math.Clamp((x + 0.5) / cell - 0.5, 0, cols - 1);
                int x0 = (int)fx, x1 = Math.Min(x0 + 1, cols - 1);
                double tx = fx - x0;
                int to = (y * area.Width + x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    double top = averages[(y0 * cols + x0) * 3 + c] * (1 - tx) + averages[(y0 * cols + x1) * 3 + c] * tx;
                    double bottom = averages[(y1 * cols + x0) * 3 + c] * (1 - tx) + averages[(y1 * cols + x1) * 3 + c] * tx;
                    result[to + c] = (byte)Math.Round(top * (1 - ty) + bottom * ty);
                }
                result[to + 3] = 0xFF;
            }
        }
        return result;
    }

    /// <summary>
    /// The "protect password" cover: it looks like a mosaic, but nothing in it comes from what is hidden. The shades are made up
    /// from the position of each square; only the background colour is taken, from the edge of the area. Not even the length of
    /// a password can be guessed from it.
    /// </summary>
    public static byte[] Conceal(byte[] bgra, int pictureWidth, PixelRect area, int block)
    {
        if (area.IsEmpty) return Array.Empty<byte>();
        block = Math.Max(1, block);
        var (b, g, r) = EdgeColor(bgra, pictureWidth, area);
        // Shades go away from the background: darker on a light one, lighter on a dark one.
        int direction = 0.114 * b + 0.587 * g + 0.299 * r > 127 ? -1 : 1;

        var result = new byte[area.Width * area.Height * 4];
        for (int y = 0; y < area.Height; y++)
        {
            for (int x = 0; x < area.Width; x++)
            {
                int shade = direction * (int)(Scramble(x / block, y / block) % 72);
                int to = (y * area.Width + x) * 4;
                result[to] = (byte)Math.Clamp(b + shade, 0, 255);
                result[to + 1] = (byte)Math.Clamp(g + shade, 0, 255);
                result[to + 2] = (byte)Math.Clamp(r + shade, 0, 255);
                result[to + 3] = 0xFF;
            }
        }
        return result;
    }

    /// <summary>Paints the area flat, in place. Used before reading text from the picture, so nothing hidden can be read.</summary>
    public static void Erase(byte[] bgra, int pictureWidth, PixelRect area)
    {
        if (area.IsEmpty) return;
        var (b, g, r) = EdgeColor(bgra, pictureWidth, area);
        for (int y = area.Y; y < area.Y + area.Height; y++)
        {
            int i = (y * pictureWidth + area.X) * 4;
            for (int x = 0; x < area.Width; x++, i += 4)
            {
                bgra[i] = b;
                bgra[i + 1] = g;
                bgra[i + 2] = r;
                bgra[i + 3] = 0xFF;
            }
        }
    }

    /// <summary>The middle value of each channel along the outline of the area: the background, when the area is drawn around some text.</summary>
    private static (byte B, byte G, byte R) EdgeColor(byte[] bgra, int pictureWidth, PixelRect area)
    {
        var histogram = new int[3, 256];
        int count = 0;
        void Take(int x, int y)
        {
            int i = (y * pictureWidth + x) * 4;
            for (int c = 0; c < 3; c++) histogram[c, bgra[i + c]]++;
            count++;
        }
        for (int x = area.X; x < area.X + area.Width; x++)
        {
            Take(x, area.Y);
            Take(x, area.Y + area.Height - 1);
        }
        for (int y = area.Y; y < area.Y + area.Height; y++)
        {
            Take(area.X, y);
            Take(area.X + area.Width - 1, y);
        }

        byte Middle(int c)
        {
            int seen = 0;
            for (int v = 0; v < 256; v++)
            {
                seen += histogram[c, v];
                if (seen * 2 >= count) return (byte)v;
            }
            return 255;
        }
        return (Middle(0), Middle(1), Middle(2));
    }

    /// <summary>A fixed pseudo-random number for a square, so the cover does not flicker while it is being dragged.</summary>
    private static uint Scramble(int x, int y)
    {
        uint h = unchecked((uint)x * 374761393u + (uint)y * 668265263u + 2246822519u);
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        return h ^ (h >> 16);
    }
}
