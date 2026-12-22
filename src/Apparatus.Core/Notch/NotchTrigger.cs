using Apparatus.Core.Capture;

namespace Apparatus.Core.Notch;

public enum NotchAction { None, Open, Close, ShowHandle, HideHandle }

/// <summary>
/// Decides when the notch opens and closes from the pointer alone. The app feeds it the pointer a few times a second; it answers with
/// <see cref="NotchAction.Open"/> or <see cref="NotchAction.Close"/> and never touches a window, so every rule can be tested.
/// <para>
/// To open, the pointer has to stay in the hot zone (a narrow strip at the middle of a screen's top edge) for the whole open delay,
/// with no button pressed and nothing full screen in front. Leaving the zone, a click, or something going full screen starts over.
/// To close, the pointer has to stay out of the panel for the close delay. After a close (or a click in the zone) the pointer has
/// to leave the zone before it can open again, otherwise it would open again at once.
/// </para>
/// <para>
/// With <see cref="UseHandle"/> the rest in the zone only brings up a small handle (<see cref="NotchAction.ShowHandle"/>); the panel opens
/// when the pointer then goes onto it, and the handle goes away when the pointer wanders off, clicks or something goes full screen.
/// </para>
/// </summary>
public sealed class NotchTrigger
{
    /// <summary>How long the pointer stays on the handle before the panel opens: enough that only crossing it does nothing.</summary>
    public const int HandleDwellMs = 120;

    /// <summary>How long the handle waits for a pointer that wandered off before it goes away.</summary>
    public const int HandleLingerMs = 600;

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

    /// <summary>Ask for a move onto a handle before opening, instead of opening after the rest at the edge.</summary>
    public bool UseHandle { get; set; }

    public bool IsOpen { get; private set; }

    public bool HandleShown { get; private set; }

    /// <summary>Gives the state back to "closed", for when the window was closed by something else (the setting was switched off, a pin ended).</summary>
    public void Reset(bool pointerInZone = true)
    {
        IsOpen = false;
        HandleShown = false;
        _enteredAt = null;
        _leftAt = null;
        _mustLeaveZone = pointerInZone;
    }

    /// <summary>Tells the trigger the panel is open although it did not ask for it (a test aid or a command opened it).</summary>
    public void MarkOpen()
    {
        IsOpen = true;
        HandleShown = false;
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
    /// <param name="grab">Where the pointer has to be on the handle to open (only with <see cref="UseHandle"/>).</param>
    /// <param name="keep">While the pointer is in here the handle stays (only with <see cref="UseHandle"/>).</param>
    public NotchAction Tick(double x, double y, bool buttonDown, bool stepAside, RectD zone, RectD panel, long nowMs,
        RectD grab = default, RectD keep = default)
    {
        if (IsOpen) return TickOpen(x, y, stepAside, panel, nowMs);
        if (HandleShown) return TickHandle(x, y, buttonDown, stepAside, zone, grab, keep, nowMs);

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

        _enteredAt = null;
        _leftAt = null;
        if (UseHandle)
        {
            HandleShown = true;
            return NotchAction.ShowHandle;
        }
        IsOpen = true;
        return NotchAction.Open;
    }

    private NotchAction TickHandle(double x, double y, bool buttonDown, bool stepAside, RectD zone, RectD grab, RectD keep, long nowMs)
    {
        if (!UseHandle) return HideHandle(mustLeaveZone: Contains(zone, x, y));   // switched off with the handle up

        // Clicks pass through the handle to the program below: a click there was meant for that program.
        bool near = Contains(keep, x, y);
        if (stepAside || (buttonDown && near)) return HideHandle(mustLeaveZone: true);

        if (Contains(grab, x, y))
        {
            _leftAt = null;
            _enteredAt ??= nowMs;
            if (nowMs - _enteredAt < HandleDwellMs) return NotchAction.None;
            HandleShown = false;
            IsOpen = true;
            _enteredAt = null;
            return NotchAction.Open;
        }

        _enteredAt = null;
        if (near)
        {
            _leftAt = null;
            return NotchAction.None;
        }
        _leftAt ??= nowMs;
        return nowMs - _leftAt >= HandleLingerMs ? HideHandle(mustLeaveZone: false) : NotchAction.None;
    }

    private NotchAction HideHandle(bool mustLeaveZone)
    {
        HandleShown = false;
        _enteredAt = null;
        _leftAt = null;
        _mustLeaveZone = mustLeaveZone;
        return NotchAction.HideHandle;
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
}
