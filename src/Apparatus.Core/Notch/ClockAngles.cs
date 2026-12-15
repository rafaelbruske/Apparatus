namespace Apparatus.Core.Notch;

/// <summary>The angles of the hands of the analog clock card, in degrees clockwise from 12 o'clock.</summary>
public readonly record struct ClockAngles(double Hour, double Minute, double Second)
{
    /// <summary>The hands move smoothly: the hour hand also follows the minutes and the minute hand the seconds.</summary>
    public static ClockAngles At(DateTime time)
    {
        double second = time.Second + time.Millisecond / 1000.0;
        double minute = time.Minute + second / 60.0;
        double hour = time.Hour % 12 + minute / 60.0;
        return new ClockAngles(hour * 30.0, minute * 6.0, second * 6.0);
    }
}
