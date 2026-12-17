using Apparatus.Core;
using Apparatus.Core.Notch;
using Apparatus.Core.Sensors;
using Apparatus.Native;

namespace Apparatus.App;

/// <summary>One reading of the computer's load. A null figure is one not known (yet, or on this computer).</summary>
public sealed record PerformanceReading(double? Cpu, long MemoryUsed, long MemoryTotal, double? Gpu, (double Down, double Up)? Network)
{
    /// <summary>Null unless temperatures are switched on and were read.</summary>
    public TemperatureReading? Temperatures { get; init; }
}

/// <summary>Takes the readings for the performance cards, only when one of them is on show and never more than once a second.</summary>
public sealed class NotchPerformance : IDisposable
{
    private readonly object _gate = new();
    private readonly SystemSensors _sensors = new();
    private readonly CpuSampler _cpu = new();
    private readonly NetworkSampler _network = new();
    private PerformanceReading? _last;
    private long _at;
    private bool _disposed, _gpuSeen;
    // Some old drivers list the engines and always say zero: no figure is shown until one says more than that.
    private bool _gpuReports;

    private readonly Func<bool> _wantsTemperatures;
    private Task<TemperatureReading?>? _asking;
    private TemperatureReading? _temperatures;
    private long _temperaturesAt;

    public NotchPerformance(Func<bool> wantsTemperatures) => _wantsTemperatures = wantsTemperatures;

    public Task<PerformanceReading?> ReadAsync() => Task.Run(() => Read() is { } reading ? reading with { Temperatures = Temperatures() } : null);

    /// <summary>The last temperatures; asking the service does not hold up the other figures, the answer is picked up next time.</summary>
    private TemperatureReading? Temperatures()
    {
        lock (_gate)
        {
            if (_disposed || !_wantsTemperatures()) return _temperatures = null;
            long now = Environment.TickCount64;
            if (_asking is { IsCompleted: true })
            {
                if (_asking.IsCompletedSuccessfully && _asking.Result is { } answer) (_temperatures, _temperaturesAt) = (answer, now);
                else if (_asking.Exception is { } ex) AppLog.Warn($"Notch: reading the temperatures failed: {ex.GetBaseException().Message}");
                _asking = null;
            }
            _asking ??= NotchTemperatures.ReadAsync();
            if (now - _temperaturesAt > NotchMetrics.StaleAfterMs) _temperatures = null;
            return _temperatures;
        }
    }

    private PerformanceReading? Read()
    {
        lock (_gate)
        {
            if (_disposed) return null;
            long now = Environment.TickCount64;
            if (_last is not null && now - _at < 900) return _last;
            bool fresh = _last is null || now - _at > NotchMetrics.StaleAfterMs;
            _at = now;
            try
            {
                double? cpu = _sensors.ProcessorTimes() is { } t ? _cpu.Next(t.Idle, t.Kernel, t.User, now) : null;
                var memory = _sensors.Memory();
                var (received, sent) = _sensors.Network();
                var engines = _sensors.GpuEngines();
                // The first collection after a pause has no interval to measure.
                if (fresh) _gpuSeen = false;
                double? gpu = engines is null || !_gpuSeen ? null : NotchMetrics.GpuLoad(engines);
                _gpuSeen = true;
                _gpuReports |= gpu > 0;
                if (!_gpuReports) gpu = null;
                _last = new PerformanceReading(cpu, memory is { } m ? m.Total - m.Available : 0, memory?.Total ?? 0, gpu, _network.Next(received, sent, now));
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Notch: reading the computer's load failed: {ex.Message}");
            }
            return _last;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _sensors.Dispose();
        }
    }
}
