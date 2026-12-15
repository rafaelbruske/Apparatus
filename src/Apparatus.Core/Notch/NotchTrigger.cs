using Apparatus.Core.Capture;

namespace Apparatus.Core.Notch;

public enum NotchAction { None, Open, Close }

/// <summary>
/// Decides when the notch opens and closes from the pointer alone. The app feeds it the pointer a few times a second; it answers with
/// <see cref="NotchAction.Open"/> or <see cref="NotchAction.Close"/> and never touches a window, so every rule can be tested.
/// <para>
/// To open, the pointer has to stay in the hot zone (a narrow strip at the middle of a screen's top edge) for the whole open delay,
/// with no button pressed and nothing full screen in front. Leaving the zone, a click, or something going full screen starts over.
/// To close, the pointer has to stay out of the panel for the close delay. After a close (or a click in the zone) the pointer has
/// to leave the zone before it can open again, otherwise it would open again at once.
/// </para>
/// </summary>
public sealed class NotchTrigger
{
    private long? _enteredAt;
    private long? _leftAt;
    private bool _mustLeaveZone;

    public NotchTrigger(int openDelayMs = 500, int closeDelayMs = 350)
    {
        OpenDelayMs = openDelayMs;
        CloseDelayMs = closeDelayMs;
    }

    public int OpenDelayMs { get; set; }

    public int CloseDelayMs { get; set; }

    public bool IsOpen { get; private set; }

    /// <summary>Gives the state back to "closed", for when the window was closed by something else (the setting was switched off, a pin ended).</summary>
    public void Reset(bool pointerInZone = true)
    {
        IsOpen = false;
        _enteredAt = null;
        _leftAt = null;
        _mustLeaveZone = pointerInZone;
    }

    /// <summary>Tells the trigger the panel is open although it did not ask for it (a test aid or a command opened it).</summary>
    public void MarkOpen()
    {
        IsOpen = true;
        _enteredAt = null;
        _leftAt = null;
    }

    /// <param name="x">Pointer, in screen pixels.</param>
    /// <param name="y">Pointer, in screen pixels.</param>
    /// <param name="buttonDown">The left (primary) button is held, which is a drag or a click in progress.</param>
    /// <param name="stepAside">A game, a presentation or a full-screen program has the screen: the notch stays away.</param>
    /// <param name="zone">The hot zone, in screen pixels.</param>
    /// <param name="panel">The panel as it is on screen when open, in screen pixels (already including any margin to forgive).</param>
    /// <param name="nowMs">A clock that only goes forward, in milliseconds.</param>
    public NotchAction Tick(double x, double y, bool buttonDown, bool stepAside, RectD zone, RectD panel, long nowMs)
    {
        if (IsOpen) return TickOpen(x, y, stepAside, panel, nowMs);

        bool inZone = Contains(zone, x, y);
        if (!inZone)
        {
            _enteredAt = null;
            _mustLeaveZone = false;
            return NotchAction.None;
        }

        // A click in the zone (a browser tab at the very top, say) is not a request: wait for the pointer to go away.
        if (buttonDown) _mustLeaveZone = true;
        if (_mustLeaveZone || stepAside)
        {
            _enteredAt = null;
            return NotchAction.None;
        }

        _enteredAt ??= nowMs;
        if (nowMs - _enteredAt < OpenDelayMs) return NotchAction.None;

        IsOpen = true;
        _enteredAt = null;
        _leftAt = null;
        return NotchAction.Open;
    }

    private NotchAction TickOpen(double x, double y, bool stepAside, RectD panel, long nowMs)
    {
        if (stepAside) return CloseNow();

        if (Contains(panel, x, y))
        {
            _leftAt = null;
            return NotchAction.None;
        }

        _leftAt ??= nowMs;
        return nowMs - _leftAt >= CloseDelayMs ? CloseNow() : NotchAction.None;
    }

    private NotchAction CloseNow()
    {
        IsOpen = false;
        _leftAt = null;
        _enteredAt = null;
        _mustLeaveZone = true;
        return NotchAction.Close;
    }

    private static bool Contains(RectD r, double x, double y) => x >= r.X && x < r.X + r.Width && y >= r.Y && y < r.Y + r.Height;

    /// <summary>
    /// The hot zone on a screen: a strip centered on the top edge, as wide as asked (kept inside the screen) and a few pixels tall. The
    /// pointer cannot go above the screen, so it has to be on the very first rows.
    /// </summary>
    public static RectD ZoneFor(RectD screen, double widthPx, double heightPx)
    {
        double width = Math.Min(Math.Max(widthPx, 1), screen.Width);
        return new RectD(screen.X + (screen.Width - width) / 2, screen.Y, width, Math.Max(heightPx, 1));
    }

    /// <summary>The panel's rectangle on a screen, centered on the top edge; <paramref name="forgivePx"/> widens it on the sides and the bottom.</summary>
    public static RectD PanelFor(RectD screen, double widthPx, double heightPx, double forgivePx = 0)
    {
        double width = Math.Min(widthPx, screen.Width);
        return new RectD(screen.X + (screen.Width - width) / 2 - forgivePx, screen.Y, width + 2 * forgivePx, heightPx + forgivePx);
    }
}
