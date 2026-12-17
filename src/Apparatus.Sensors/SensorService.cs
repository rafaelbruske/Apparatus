using System.ServiceProcess;
using Apparatus.Core.Sensors;

namespace Apparatus.Sensors;

/// <summary>The Windows service around <see cref="SensorServer"/>: started by the app when it wants temperatures, stops itself when unused.</summary>
internal sealed class SensorService : ServiceBase
{
    private readonly string _userSid;
    private readonly CancellationTokenSource _stop = new();
    private Task? _serving;

    public SensorService(string userSid)
    {
        _userSid = userSid;
        ServiceName = SensorProtocol.ServiceName;
    }

    protected override void OnStart(string[] args) => _serving = Task.Run(async () =>
    {
        try { await new SensorServer(_userSid).RunAsync(_stop.Token); }
        catch (Exception ex) { EventLog.WriteEntry(ex.ToString(), System.Diagnostics.EventLogEntryType.Error); }
        if (!_stop.IsCancellationRequested) Stop();   // idle: nothing left to do
    });

    protected override void OnStop()
    {
        _stop.Cancel();
        // Stop() from inside the serving task must not wait for itself.
        if (_serving is { } serving && Task.CurrentId != serving.Id) serving.Wait(TimeSpan.FromSeconds(5));
    }
}
