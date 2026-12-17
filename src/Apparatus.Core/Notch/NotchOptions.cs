using Apparatus.Core.Settings;

namespace Apparatus.Core.Notch;

/// <summary>The notch settings as they are used: kept inside limits that make sense, so a hand-edited file cannot break the trigger.</summary>
public static class NotchOptions
{
    public const int MinDelayMs = 150, MaxDelayMs = 3000, MinZoneWidth = 120, MaxZoneWidth = 1200;

    /// <summary>The strip is only a few pixels tall: the pointer stops at the edge of the screen, so the first rows are all it needs.</summary>
    public const int ZoneHeightPx = 3;

    /// <summary>How far outside the panel the pointer may wander before the panel starts to close, in device-independent pixels.</summary>
    public const int CloseMarginDip = 12;

    public static int OpenDelayMs(AppSettings s) => Math.Clamp(s.NotchOpenDelayMs, MinDelayMs, MaxDelayMs);

    public static int ZoneWidthDip(AppSettings s) => Math.Clamp(s.NotchZoneWidth, MinZoneWidth, MaxZoneWidth);

    public static bool AllScreens(AppSettings s) => !string.Equals(s.NotchScreens, "primary", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Which screen edges can hold the notch.</summary>
public static class NotchScreens
{
    /// <summary>
    /// The top edge of a screen is only an edge of the desktop when no other screen sits right above it (at least over the strip that
    /// triggers the notch): otherwise the pointer crosses to the other screen instead of stopping there.
    /// </summary>
    public static bool HasTopEdge(Apparatus.Core.Capture.RectD screen, IEnumerable<Apparatus.Core.Capture.RectD> others, double zoneLeft, double zoneRight)
    {
        foreach (var o in others)
        {
            if (o == screen) continue;
            bool above = o.Y + o.Height <= screen.Y + 1 && o.Y + o.Height >= screen.Y - 1;   // touches the top edge (a pixel of slack)
            bool overlaps = o.X < zoneRight && o.X + o.Width > zoneLeft;
            if (above && overlaps) return false;
        }
        return true;
    }

    /// <summary>The notch also stays away while a program has the screen to itself (a game, a presentation, a full-screen video).</summary>
    public static bool StepAside(Apparatus.Core.Start.UserNotificationState state) =>
        Apparatus.Core.Start.StartInterceptPolicy.StepAside(state) || state == Apparatus.Core.Start.UserNotificationState.Busy;
}

/// <summary>Text for the cards.</summary>
public static class NotchFormat
{
    /// <summary>"512 GB", "1,4 TB": binary units written the way Windows shows them.</summary>
    public static string Bytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        double v = Math.Max(0, bytes);
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        string number = v >= 100 || u == 0 ? v.ToString("0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))
                                           : v.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        return $"{number} {units[u]}";
    }

    /// <summary>"1,4 MB/s" for a network speed.</summary>
    public static string Degrees(double celsius) => $"{Math.Round(celsius):0} °C";

    public static string Rate(double bytesPerSecond) => Bytes((long)Math.Round(Math.Max(0, bytesPerSecond))) + "/s";

    /// <summary>One line of a text copied earlier: line breaks and runs of blanks become one space, cut with an ellipsis.</summary>
    public static string OneLine(string text, int max)
    {
        var sb = new System.Text.StringBuilder(Math.Min(text.Length, max + 1));
        bool space = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(c);
            if (sb.Length > max) return sb.ToString(0, Math.Max(0, max - 1)) + "…";
        }
        return sb.ToString();
    }

    /// <summary>"3:07" for a position in a song.</summary>
    public static string Position(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
}
