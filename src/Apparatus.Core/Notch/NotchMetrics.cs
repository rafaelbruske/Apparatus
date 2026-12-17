namespace Apparatus.Core.Notch;

/// <summary>The arithmetic behind the performance card. Windows gives running totals: what is shown comes from the difference between two readings.</summary>
public static class NotchMetrics
{
    /// <summary>
    /// A reading older than this is not compared with: the card is only read while on show, and an average over the minutes it was closed
    /// would pass for what is happening now.
    /// </summary>
    public const long StaleAfterMs = 5000;

    /// <summary>The share of something in percent, kept inside 0–100; 0 when there is no total.</summary>
    public static double Percent(double part, double total) => total > 0 ? Math.Clamp(part * 100 / total, 0, 100) : 0;

    /// <summary>
    /// The load of the graphics card as the Task Manager shows it: Windows reports each program's use of each engine (3D, video, copy…);
    /// the programs add up within an engine, and the busiest engine is the figure.
    /// </summary>
    public static double GpuLoad(IEnumerable<(string Instance, double Value)> engines)
    {
        var busy = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (instance, value) in engines)
        {
            // "pid_1234_luid_0x0_0xD5A1_phys_0_eng_0_engtype_3D": everything from "luid" on names the engine.
            int at = instance.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            if (at < 0 || value <= 0 || double.IsNaN(value)) continue;
            string engine = instance[at..];
            busy[engine] = busy.GetValueOrDefault(engine) + value;
        }
        return busy.Count == 0 ? 0 : Math.Clamp(busy.Values.Max(), 0, 100);
    }
}

/// <summary>Processor use between two readings of the system's running times.</summary>
public sealed class CpuSampler
{
    private long _idle, _total, _at;
    private bool _has;

    /// <summary>
    /// Takes the running idle, kernel and user times (kernel includes idle, as Windows gives them) and returns the use since the reading
    /// before, in percent; null when there is nothing recent to compare with.
    /// </summary>
    public double? Next(long idle, long kernel, long user, long nowMs)
    {
        long total = kernel + user;
        bool usable = _has && nowMs - _at <= NotchMetrics.StaleAfterMs && total > _total;
        double? use = usable ? NotchMetrics.Percent((total - _total) - (idle - _idle), total - _total) : null;
        (_idle, _total, _at, _has) = (idle, total, nowMs, true);
        return use;
    }
}

/// <summary>Network speed between two readings of the bytes received and sent.</summary>
public sealed class NetworkSampler
{
    private long _down, _up, _at;
    private bool _has;

    /// <summary>Bytes per second since the reading before; null when there is nothing recent to compare with.</summary>
    public (double Down, double Up)? Next(long received, long sent, long nowMs)
    {
        long elapsed = nowMs - _at;
        (double, double)? speed = _has && elapsed > 0 && elapsed <= NotchMetrics.StaleAfterMs
            // A total goes down when an adapter leaves: that is not traffic.
            ? (Math.Max(0, received - _down) * 1000.0 / elapsed, Math.Max(0, sent - _up) * 1000.0 / elapsed)
            : null;
        (_down, _up, _at, _has) = (received, sent, nowMs, true);
        return speed;
    }
}
