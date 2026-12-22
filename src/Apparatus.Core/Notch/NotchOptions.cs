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

    /// <summary>The edge the user asked for; the taskbar may force another one (see <see cref="NotchDock.Effective"/>).</summary>
    public static NotchEdge Position(AppSettings s) => NotchDock.Parse(s.NotchPosition);

    /// <summary>
    /// The pages to show on a grid. The sides have a layout of their own once the user has edited it there; until then it is the wide one
    /// laid out again, so that it follows the changes made on the top.
    /// </summary>
    public static List<NotchPage> Pages(AppSettings s, NotchGrid grid) =>
        grid == NotchGrid.Wide ? NotchLayout.Normalize(s.NotchPages)
        : s.NotchSidePages is { } side ? NotchLayout.Normalize(side, grid)
        : NotchLayout.Reflow(NotchLayout.Normalize(s.NotchPages), grid);

    public static void SetPages(AppSettings s, NotchGrid grid, List<NotchPage> pages)
    {
        if (grid == NotchGrid.Wide) s.NotchPages = pages;
        else s.NotchSidePages = pages;
    }
}

/// <summary>A window on the desktop, as far as telling whether it has a whole screen to itself goes.</summary>
/// <param name="Bounds">Its visible frame, in device pixels.</param>
/// <param name="Caption">It has a title bar.</param>
/// <param name="Floating">It sits over others without taking their place: always on top, a tool window or owned by another window.</param>
public sealed record DesktopWindow(Apparatus.Core.Capture.RectD Bounds, bool Caption = true, bool Maximized = false, bool Floating = false);

/// <summary>When the notch keeps out of the way.</summary>
public static class NotchScreens
{
    /// <summary>
    /// Whether Windows says something is full screen (a game, a presentation, a full-screen video). It does not say on which screen, so
    /// the windows are only worth listing when this is true.
    /// </summary>
    public static bool SomethingFullScreen(Apparatus.Core.Start.UserNotificationState state) =>
        Apparatus.Core.Start.StartInterceptPolicy.StepAside(state) || state == Apparatus.Core.Start.UserNotificationState.Busy;

    /// <summary>
    /// Whether the notch stays away from <paramref name="screen"/>: a program has that screen to itself. The other screens keep theirs.
    /// </summary>
    /// <param name="windows">The windows on the desktop, front to back.</param>
    public static bool StepAside(Apparatus.Core.Start.UserNotificationState state, Apparatus.Core.Capture.RectD screen,
        IEnumerable<Apparatus.Core.Capture.RectD> screens, IReadOnlyList<DesktopWindow> windows)
    {
        if (!SomethingFullScreen(state)) return false;
        // Presentation settings are about the person, not about one screen.
        if (state == Apparatus.Core.Start.UserNotificationState.PresentationMode) return true;
        var taken = screens.Where(s => IsTaken(s, windows)).ToList();
        // Windows says so and no window shows where: stay away everywhere rather than come down over a game.
        return taken.Count == 0 || taken.Contains(screen);
    }

    /// <summary>The front window of the screen covers all of it, and is not just a maximized window under an auto-hidden taskbar.</summary>
    private static bool IsTaken(Apparatus.Core.Capture.RectD screen, IReadOnlyList<DesktopWindow> windows)
    {
        foreach (var w in windows)
        {
            var b = w.Bounds;
            bool covers = b.X <= screen.X && b.Y <= screen.Y && b.Right >= screen.Right && b.Bottom >= screen.Bottom;
            if (covers && !(w.Maximized && w.Caption)) return true;
            // An ordinary window of this screen in front of it: whatever is full screen behind is not what is being looked at.
            double x = b.X + b.Width / 2, y = b.Y + b.Height / 2;
            if (!w.Floating && x >= screen.X && x < screen.Right && y >= screen.Y && y < screen.Bottom) return false;
        }
        return false;
    }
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
