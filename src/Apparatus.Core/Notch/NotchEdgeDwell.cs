namespace Apparatus.Core.Notch;

/// <summary>
/// Turns a card held beyond the top or the bottom of the cards, while being dragged, into page changes: one after a moment, so that
/// passing by does nothing, and then one every so often while it stays there.
/// </summary>
public sealed class NotchEdgeDwell
{
    public const int FirstMs = 500, RepeatMs = 900;

    private int _side;
    private long _since;
    private bool _flipped;

    /// <summary>-1 above <paramref name="top"/>, 1 from <paramref name="bottom"/> down, 0 in between.</summary>
    public static int Side(double y, double top, double bottom) => y < top ? -1 : y >= bottom ? 1 : 0;

    /// <summary>Returns the direction to turn the page now (-1 or 1), or 0.</summary>
    public int Tick(int side, long nowMs)
    {
        if (side != _side)
        {
            _side = side;
            _since = nowMs;
            _flipped = false;
            return 0;
        }
        if (side == 0 || nowMs - _since < (_flipped ? RepeatMs : FirstMs)) return 0;
        _since = nowMs;
        _flipped = true;
        return side;
    }

    public void Reset() => (_side, _flipped) = (0, false);
}
