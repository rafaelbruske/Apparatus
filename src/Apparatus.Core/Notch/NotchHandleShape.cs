using Apparatus.Core.Capture;

namespace Apparatus.Core.Notch;

/// <summary>
/// The small tab that comes up first, when the user asked for one, at the middle of the notch's edge: the panel opens only when the pointer
/// goes onto it. Where it is, where it has to be touched and how it looks; nothing here touches a window.
/// </summary>
public static class NotchHandleShape
{
    public const int LengthDip = 120, DepthDip = 18;

    // A pointer pushed against the edge rests on the first pixels: those do not count, so that opening takes a move onto the tab.
    private const int EdgeGapDip = 6;
    private const int SlackDip = 6;     // a little more than what is drawn, so it is not a chore to hit
    private const int KeepDip = 40;     // how far the pointer may wander before the tab goes away

    /// <summary>The tab as drawn, against the edge and centered on it, in whole screen pixels.</summary>
    public static RectD Bounds(RectD screen, NotchEdge edge, double scale)
    {
        var r = NotchDock.Zone(screen, edge, Math.Round(LengthDip * scale), Math.Round(DepthDip * scale));
        return new RectD(Math.Round(r.X), Math.Round(r.Y), r.Width, r.Height);
    }

    /// <summary>Where the pointer has to be to open the panel: the tab without the rows at the very edge.</summary>
    public static RectD Grab(RectD screen, NotchEdge edge, double scale)
    {
        double gap = EdgeGapDip * scale;
        var r = NotchDock.Zone(screen, edge, (LengthDip + 2 * SlackDip) * scale, (DepthDip + SlackDip) * scale);
        return edge switch
        {
            NotchEdge.Top => r with { Y = r.Y + gap, Height = r.Height - gap },
            NotchEdge.Bottom => r with { Height = r.Height - gap },
            NotchEdge.Left => r with { X = r.X + gap, Width = r.Width - gap },
            _ => r with { Width = r.Width - gap },
        };
    }

    /// <summary>While the pointer is in here the tab stays: the strip that brought it up and the tab, with room around.</summary>
    public static RectD Keep(RectD screen, NotchEdge edge, RectD zone, double scale)
    {
        double strip = edge is NotchEdge.Top or NotchEdge.Bottom ? zone.Width : zone.Height;
        double length = Math.Max(strip, LengthDip * scale) + 2 * KeepDip * scale;
        return NotchDock.Zone(screen, edge, length, (DepthDip + KeepDip) * scale);
    }

    /// <summary>
    /// The picture of the tab, one value per pixel as 0xAARRGGBB with the color already multiplied by the alpha (what a see-through window
    /// takes): dark, with a light outline so that it shows on a dark program too, a grip in the middle and the inner corners rounded.
    /// </summary>
    public static uint[] Render(int width, int height, NotchEdge edge, double scale)
    {
        var pixels = new uint[Math.Max(width, 0) * Math.Max(height, 0)];
        bool across = edge is NotchEdge.Top or NotchEdge.Bottom;
        double length = across ? width : height, depth = across ? height : width;
        double radius = Math.Min(depth * 0.6, length / 2);

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                // u runs along the edge and v away from it, so that the four edges share one drawing.
                double u = (across ? x : y) + 0.5;
                double v = edge switch { NotchEdge.Top => y, NotchEdge.Bottom => height - 1 - y, NotchEdge.Left => x, _ => width - 1 - x } + 0.5;

                // The shape reaches past the edge, so only the two corners away from it are ever rounded.
                double body = Rounded(u - length / 2, v - (depth - radius) / 2, length / 2, (depth + radius) / 2, radius);
                double cover = Math.Clamp(0.5 - body, 0, 1);
                if (cover <= 0) continue;

                double alpha = 0.92, shade = 32;
                double outline = Math.Clamp(body + Math.Max(1, scale) + 0.5, 0, 1);
                shade += (150 - shade) * outline;
                double grip = Math.Clamp(0.5 - Rounded(u - length / 2, v - depth / 2, 18 * scale, 2 * scale, 2 * scale), 0, 1);
                shade += (225 - shade) * grip;
                alpha += (1 - alpha) * grip;

                double a = alpha * cover;
                uint c = (uint)Math.Round(shade * a);
                pixels[y * width + x] = ((uint)Math.Round(255 * a) << 24) | (c << 16) | (c << 8) | c;
            }
        return pixels;
    }

    // Distance from a point (relative to the center) to a rounded rectangle: negative inside.
    private static double Rounded(double x, double y, double halfWidth, double halfHeight, double radius)
    {
        double dx = Math.Abs(x) - (halfWidth - radius), dy = Math.Abs(y) - (halfHeight - radius);
        double outside = Math.Sqrt(Math.Pow(Math.Max(dx, 0), 2) + Math.Pow(Math.Max(dy, 0), 2));
        return outside + Math.Min(Math.Max(dx, dy), 0) - radius;
    }
}
