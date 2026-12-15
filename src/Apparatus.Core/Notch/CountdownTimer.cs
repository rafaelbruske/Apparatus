namespace Apparatus.Core.Notch;

/// <summary>
/// The timer card: a countdown that keeps running while the notch is closed. It holds no clock of its own; the caller passes the
/// current time, so the rules can be tested and a timer survives the panel being hidden.
/// </summary>
public sealed class CountdownTimer
{
    public const int MaxMinutes = 999;

    private TimeSpan _duration;
    private TimeSpan _remainingWhenStopped;
    private DateTime? _runningSinceUtc;
    private bool _finished;

    public CountdownTimer(int minutes = 25) => _duration = _remainingWhenStopped = TimeSpan.FromMinutes(Math.Clamp(minutes, 1, MaxMinutes));

    public TimeSpan Duration => _duration;

    public bool IsRunning => _runningSinceUtc is not null;

    /// <summary>True from the moment it reaches zero until it is started again or reset; the notification fires once.</summary>
    public bool IsFinished => _finished;

    public TimeSpan Remaining(DateTime nowUtc)
    {
        if (_runningSinceUtc is not { } since) return _remainingWhenStopped;
        var left = _remainingWhenStopped - (nowUtc - since);
        return left < TimeSpan.Zero ? TimeSpan.Zero : left;
    }

    /// <summary>"25:00" (or "1:05:00" from an hour on).</summary>
    public string Text(DateTime nowUtc)
    {
        // Round up: "0:00" must mean it is over, not that less than a second is left.
        var left = TimeSpan.FromSeconds(Math.Ceiling(Remaining(nowUtc).TotalSeconds));
        return left.TotalHours >= 1 ? $"{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00}" : $"{(int)left.TotalMinutes:00}:{left.Seconds:00}";
    }

    public void Start(DateTime nowUtc)
    {
        if (IsRunning) return;
        if (_finished || _remainingWhenStopped <= TimeSpan.Zero) _remainingWhenStopped = _duration;
        _finished = false;
        _runningSinceUtc = nowUtc;
    }

    public void Pause(DateTime nowUtc)
    {
        if (!IsRunning) return;
        _remainingWhenStopped = Remaining(nowUtc);
        _runningSinceUtc = null;
    }

    public void Toggle(DateTime nowUtc)
    {
        if (IsRunning) Pause(nowUtc);
        else Start(nowUtc);
    }

    /// <summary>Back to the full duration, stopped.</summary>
    public void Reset()
    {
        _runningSinceUtc = null;
        _remainingWhenStopped = _duration;
        _finished = false;
    }

    /// <summary>
    /// Changes the duration by some minutes (1 to <see cref="MaxMinutes"/>). While stopped the remaining time follows; while running it
    /// moves by the same amount, so "+1" adds a minute to what is counting.
    /// </summary>
    public void AdjustMinutes(int deltaMinutes, DateTime nowUtc)
    {
        var newDuration = TimeSpan.FromMinutes(Math.Clamp(_duration.TotalMinutes + deltaMinutes, 1, MaxMinutes));
        var change = newDuration - _duration;
        if (change == TimeSpan.Zero) return;

        var left = Remaining(nowUtc) + change;
        _duration = newDuration;
        _remainingWhenStopped = left < TimeSpan.Zero ? TimeSpan.Zero : left;
        if (IsRunning) _runningSinceUtc = nowUtc;
        _finished = false;
    }

    /// <summary>
    /// Call now and then: true exactly once, when the countdown has just reached zero. The timer then stops and shows 00:00.
    /// </summary>
    public bool TakeFinished(DateTime nowUtc)
    {
        if (!IsRunning || Remaining(nowUtc) > TimeSpan.Zero) return false;
        _runningSinceUtc = null;
        _remainingWhenStopped = TimeSpan.Zero;
        _finished = true;
        return true;
    }
}
