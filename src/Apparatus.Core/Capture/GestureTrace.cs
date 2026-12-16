namespace Apparatus.Core.Capture;

/// <summary>How a press on the capture overlay came to an end.</summary>
public enum GestureEnd
{
    /// <summary>The normal way.</summary>
    Released,
    /// <summary>Windows took the pointer away before the release.</summary>
    CaptureLost,
    /// <summary>Windows cancelled the pointer.</summary>
    Canceled,
    /// <summary>A movement arrived with the button already up: the release was never reported.</summary>
    ReleaseNotReported,
    /// <summary>A new press arrived with the previous one still open.</summary>
    Interrupted,
}

/// <summary>
/// What the pointer did between a press on the capture overlay and the end of that gesture, summed up in one line for the log. It is what
/// tells apart, after the fact, a press that never arrived, one that ended the wrong way and a pointer that jumped about.
/// </summary>
public sealed class GestureTrace
{
    /// <summary>A hand resting on the starting point wobbles: only past this does a side of it count.</summary>
    private const double SideSlack = 8;

    private readonly double _startX, _startY;
    private double _lastX, _lastY;
    private long _lastMs;
    private int _sideX, _sideY;

    public GestureTrace(double x, double y, long nowMs)
    {
        _startX = _lastX = x;
        _startY = _lastY = y;
        StartMs = _lastMs = nowMs;
    }

    public long StartMs { get; }
    public int Moves { get; private set; }
    public double LargestStep { get; private set; }

    /// <summary>How long after the movement before it the largest step came: a long wait means a stall, a short one a jump.</summary>
    public long LargestStepMs { get; private set; }

    /// <summary>Times the pointer went from one side of the starting point to the other, horizontally or vertically.</summary>
    public int SideChanges { get; private set; }

    /// <summary>Movements that came from a pointer other than the one that pressed.</summary>
    public int OtherPointerMoves { get; private set; }

    public void Move(double x, double y, long nowMs, bool otherPointer = false)
    {
        Moves++;
        if (otherPointer) OtherPointerMoves++;
        double step = Math.Sqrt((x - _lastX) * (x - _lastX) + (y - _lastY) * (y - _lastY));
        if (step > LargestStep)
        {
            LargestStep = step;
            LargestStepMs = nowMs - _lastMs;
        }
        _lastX = x;
        _lastY = y;
        _lastMs = nowMs;
        Cross(x - _startX, ref _sideX);
        Cross(y - _startY, ref _sideY);
    }

    private void Cross(double offset, ref int side)
    {
        if (Math.Abs(offset) <= SideSlack) return;
        int now = Math.Sign(offset);
        if (side != 0 && now != side) SideChanges++;
        side = now;
    }

    public string Describe(GestureEnd end, long nowMs) =>
        $"ended by {end} after {nowMs - StartMs} ms, {Moves} moves, largest step {LargestStep:0} px in {LargestStepMs} ms, side changes {SideChanges}"
        + (OtherPointerMoves > 0 ? $", {OtherPointerMoves} moves from another pointer" : "");
}
