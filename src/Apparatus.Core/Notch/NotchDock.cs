using Apparatus.Core.Capture;

namespace Apparatus.Core.Notch;

/// <summary>The edge of the screen the notch is attached to.</summary>
public enum NotchEdge { Top, Bottom, Left, Right }

/// <summary>The grid a page of cards is laid on: wide along the top and the bottom, tall on the sides. Cards stay upright on both.</summary>
public sealed record NotchGrid(int Columns, int Rows)
{
    public static NotchGrid Wide { get; } = new(NotchLayout.Columns, NotchLayout.MaxRows);

    public static NotchGrid Tall { get; } = new(NotchLayout.MaxRows, NotchLayout.Columns);

    public static NotchGrid For(NotchEdge edge) => edge is NotchEdge.Left or NotchEdge.Right ? Tall : Wide;

    public bool Takes(NotchSize size) => size.Cols >= 1 && size.Rows >= 1 && size.Cols <= Columns && size.Rows <= Rows;

    /// <summary>
    /// The size of a kind that goes on this grid closest to the one asked: that one when it fits; or else the biggest of the kind's sizes
    /// that is not bigger than it; or else its smallest.
    /// </summary>
    public NotchSize Fit(NotchCardKind kind, int cols, int rows)
    {
        var asked = new NotchSize(cols, rows);
        if (kind.AllowsSize(cols, rows) && Takes(asked)) return asked;
        if (!kind.AllowsSize(cols, rows) && Takes(kind.DefaultSize)) return kind.DefaultSize;
        var fitting = kind.Sizes.Where(Takes).ToList();
        var smaller = fitting.Where(s => s.Cols * s.Rows <= cols * rows).OrderByDescending(s => s.Cols * s.Rows).ToList();
        return smaller.Count > 0 ? smaller[0] : fitting.OrderBy(s => s.Cols * s.Rows).First();
    }
}

/// <summary>Where the notch goes on a screen, for each edge. Everything is in screen pixels, and nothing here touches a window.</summary>
public static class NotchDock
{
    public static NotchEdge Parse(string? value) => Enum.TryParse(value, ignoreCase: true, out NotchEdge edge) && Enum.IsDefined(edge) ? edge : NotchEdge.Top;

    public static string Name(NotchEdge edge) => edge.ToString().ToLowerInvariant();

    /// <summary>The edge to use: the one asked for, unless the taskbar is on it; then the first free of top, bottom, left and right.</summary>
    public static NotchEdge Effective(NotchEdge wanted, NotchEdge? taskbar) =>
        wanted != taskbar ? wanted : new[] { NotchEdge.Top, NotchEdge.Bottom, NotchEdge.Left, NotchEdge.Right }.First(e => e != taskbar);

    /// <summary>The hot strip: centered on the edge, <paramref name="length"/> long (kept inside the screen) and a few pixels thick.</summary>
    public static RectD Zone(RectD screen, NotchEdge edge, double length, double thickness)
    {
        double thick = Math.Max(thickness, 1);
        if (edge is NotchEdge.Top or NotchEdge.Bottom)
        {
            double width = Math.Min(Math.Max(length, 1), screen.Width);
            return new RectD(screen.X + (screen.Width - width) / 2, edge == NotchEdge.Top ? screen.Y : screen.Y + screen.Height - thick, width, thick);
        }
        double height = Math.Min(Math.Max(length, 1), screen.Height);
        return new RectD(edge == NotchEdge.Left ? screen.X : screen.X + screen.Width - thick, screen.Y + (screen.Height - height) / 2, thick, height);
    }

    /// <summary>
    /// The open panel: against the edge of the screen, and centered along it in the work area, so that a side panel does not run under the
    /// taskbar. <paramref name="forgive"/> widens the rectangle on the sides that are not the edge.
    /// </summary>
    public static RectD Panel(RectD screen, RectD work, NotchEdge edge, double width, double height, double forgive = 0)
    {
        double x = edge switch
        {
            NotchEdge.Left => screen.X,
            NotchEdge.Right => screen.X + screen.Width - width,
            _ => work.X + (work.Width - width) / 2,
        };
        double y = edge switch
        {
            NotchEdge.Top => screen.Y,
            NotchEdge.Bottom => screen.Y + screen.Height - height,
            _ => work.Y + (work.Height - height) / 2,
        };
        double left = edge == NotchEdge.Left ? 0 : forgive, right = edge == NotchEdge.Right ? 0 : forgive;
        double top = edge == NotchEdge.Top ? 0 : forgive, bottom = edge == NotchEdge.Bottom ? 0 : forgive;
        return new RectD(x - left, y - top, width + left + right, height + top + bottom);
    }

    /// <summary>Where the panel waits, just past its edge, before it slides in.</summary>
    public static RectD Hidden(RectD shown, NotchEdge edge) => edge switch
    {
        NotchEdge.Top => shown with { Y = shown.Y - shown.Height },
        NotchEdge.Bottom => shown with { Y = shown.Y + shown.Height },
        NotchEdge.Left => shown with { X = shown.X - shown.Width },
        _ => shown with { X = shown.X + shown.Width },
    };

    /// <summary>
    /// An edge of a screen is only an edge of the desktop when no other screen touches it, at least along the strip that triggers the notch:
    /// otherwise the pointer crosses to the other screen instead of stopping there.
    /// </summary>
    public static bool HasEdge(RectD screen, IEnumerable<RectD> others, NotchEdge edge, RectD zone)
    {
        foreach (var o in others)
        {
            if (o == screen) continue;
            bool touches = edge switch   // a pixel of slack
            {
                NotchEdge.Top => Math.Abs(o.Y + o.Height - screen.Y) <= 1,
                NotchEdge.Bottom => Math.Abs(o.Y - (screen.Y + screen.Height)) <= 1,
                NotchEdge.Left => Math.Abs(o.X + o.Width - screen.X) <= 1,
                _ => Math.Abs(o.X - (screen.X + screen.Width)) <= 1,
            };
            bool along = edge is NotchEdge.Top or NotchEdge.Bottom
                ? o.X < zone.X + zone.Width && o.X + o.Width > zone.X
                : o.Y < zone.Y + zone.Height && o.Y + o.Height > zone.Y;
            if (touches && along) return false;
        }
        return true;
    }

    /// <summary>How much the panel has to shrink to fit the work area of a screen (1 when it fits as it is).</summary>
    public static double Fit(RectD work, double width, double height) =>
        width <= 0 || height <= 0 ? 1 : Math.Min(1, Math.Min(work.Width / width, work.Height / height));
}

/// <summary>Whether the desktop shows where the panel goes: no window of a program covers any of it.</summary>
public static class NotchDesktop
{
    private const double Slack = 2;   // windows that only touch the area, borders a pixel off

    public static bool IsClear(RectD area, IEnumerable<RectD> windows) => !windows.Any(w =>
        Math.Min(area.X + area.Width, w.X + w.Width) - Math.Max(area.X, w.X) > Slack
        && Math.Min(area.Y + area.Height, w.Y + w.Height) - Math.Max(area.Y, w.Y) > Slack);
}

/// <summary>
/// Turns "the desktop is clear there" into "keep the panel on screen", with a moment before showing it, so that switching between windows
/// does not make it blink, and a pause after it was closed on purpose (a card that opens a program closes it before the program's window
/// is up).
/// </summary>
public sealed class NotchPinRule
{
    public const int ShowAfterMs = 400, HideAfterMs = 100, HoldMs = 2000;

    private long? _since;
    private long _holdUntil = long.MinValue;

    public bool Shown { get; private set; }

    public bool Tick(bool clear, long nowMs)
    {
        if (nowMs < _holdUntil) return false;
        if (clear == Shown) { _since = null; return Shown; }
        _since ??= nowMs;
        if (nowMs - _since < (clear ? ShowAfterMs : HideAfterMs)) return Shown;
        _since = null;
        return Shown = clear;
    }

    /// <summary>The panel was closed by something the user did: it does not come back right away.</summary>
    public void Hold(long nowMs)
    {
        Reset();
        _holdUntil = nowMs + HoldMs;
    }

    public void Reset() => (Shown, _since, _holdUntil) = (false, null, long.MinValue);
}
