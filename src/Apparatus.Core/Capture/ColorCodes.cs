using System.Globalization;

namespace Apparatus.Core.Capture;

/// <summary>An opaque colour.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>Light enough that what is written on it should be black rather than white.</summary>
    public bool IsLight => 0.299 * R + 0.587 * G + 0.114 * B > 150;

    /// <summary>"#RRGGBB", with or without the "#".</summary>
    public static bool TryParse(string? text, out Rgb color)
    {
        string hex = (text ?? "").Trim().TrimStart('#');
        if (hex.Length == 6 && int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v))
        {
            color = new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }
        color = default;
        return false;
    }
}

/// <summary>One way of writing a colour: "RGB" and "rgb(255, 0, 0)".</summary>
public sealed record ColorCode(string Name, string Value);

/// <summary>The codes shown for a picked colour, in the form CSS and design programs use.</summary>
public static class ColorCodes
{
    public static IReadOnlyList<ColorCode> All(Rgb color)
    {
        var (h, s, l) = ToHsl(color);
        var (hv, sv, v) = ToHsv(color);
        var (c, m, y, k) = ToCmyk(color);
        return new ColorCode[]
        {
            new("HEX", color.Hex),
            new("RGB", $"rgb({color.R}, {color.G}, {color.B})"),
            new("HSL", $"hsl({h}, {s}%, {l}%)"),
            new("HSV", $"hsv({hv}, {sv}%, {v}%)"),
            new("CMYK", $"cmyk({c}%, {m}%, {y}%, {k}%)"),
        };
    }

    public static (int H, int S, int L) ToHsl(Rgb color)
    {
        var (max, min, hue) = Analyze(color);
        double lightness = (max + min) / 2, delta = max - min;
        double saturation = delta == 0 ? 0 : delta / (1 - Math.Abs(2 * lightness - 1));
        return (Degrees(hue), Percent(saturation), Percent(lightness));
    }

    public static (int H, int S, int V) ToHsv(Rgb color)
    {
        var (max, min, hue) = Analyze(color);
        return (Degrees(hue), Percent(max == 0 ? 0 : (max - min) / max), Percent(max));
    }

    public static (int C, int M, int Y, int K) ToCmyk(Rgb color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        double white = Math.Max(r, Math.Max(g, b));
        if (white == 0) return (0, 0, 0, 100);
        return (Percent((white - r) / white), Percent((white - g) / white), Percent((white - b) / white), Percent(1 - white));
    }

    private static (double Max, double Min, double Hue) Analyze(Rgb color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), delta = max - min;
        double hue = delta == 0 ? 0
            : max == r ? 60 * ((g - b) / delta)
            : max == g ? 60 * ((b - r) / delta + 2)
            : 60 * ((r - g) / delta + 4);
        return (max, min, hue < 0 ? hue + 360 : hue);
    }

    private static int Degrees(double hue) => (int)Math.Round(hue, MidpointRounding.AwayFromZero) % 360;

    private static int Percent(double part) => (int)Math.Round(part * 100, MidpointRounding.AwayFromZero);
}

/// <summary>Reading colours from a grabbed picture (top-down BGRA), for the eyedropper.</summary>
public static class ScreenColor
{
    /// <summary>The colour of a pixel; a point outside the picture takes the nearest one inside.</summary>
    public static Rgb At(byte[] bgra, int width, int height, int x, int y)
    {
        int i = (Math.Clamp(y, 0, height - 1) * width + Math.Clamp(x, 0, width - 1)) * 4;
        return new Rgb(bgra[i + 2], bgra[i + 1], bgra[i]);
    }

    /// <summary>
    /// The pixels around a point, each drawn as a square of <paramref name="zoom"/> pixels, for the magnifier: a picture of
    /// (2 * <paramref name="radius"/> + 1) * zoom pixels on each side, with the point's pixel in the middle. What falls outside
    /// the screen is black.
    /// </summary>
    public static byte[] Magnify(byte[] bgra, int width, int height, int x, int y, int radius, int zoom)
    {
        int side = (2 * radius + 1) * zoom;
        var result = new byte[side * side * 4];
        for (int row = 0; row < side; row++)
        {
            int sy = y - radius + row / zoom;
            for (int col = 0; col < side; col++)
            {
                int sx = x - radius + col / zoom;
                int to = (row * side + col) * 4;
                if (sx >= 0 && sx < width && sy >= 0 && sy < height) Buffer.BlockCopy(bgra, (sy * width + sx) * 4, result, to, 3);
                result[to + 3] = 0xFF;
            }
        }
        return result;
    }
}
