using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Apparatus.Core.Sensors;
using LibreHardwareMonitor.Hardware;

namespace Apparatus.Sensors;

/// <summary>
/// Answers each connection to the pipe with one line of temperatures, and ends after a while with nobody asking. The pipe only goes
/// out: whatever a client writes is never read.
/// </summary>
internal sealed class SensorServer
{
    private static readonly TimeSpan IdleFor = TimeSpan.FromMinutes(2), ClientPatience = TimeSpan.FromSeconds(2);

    private readonly string _userSid;
    private Computer? _computer;
    private long _openedAt;
    private bool _noProcessorFigure;

    public SensorServer(string userSid) => _userSid = userSid;

    public async Task RunAsync(CancellationToken stop)
    {
        try
        {
            // One pipe for the whole run, disconnected after each answer: the name stays taken, and a client that has not closed yet
            // cannot make the next one fail to be created.
            using var pipe = Create();
            while (!stop.IsCancellationRequested)
            {
                using var idle = CancellationTokenSource.CreateLinkedTokenSource(stop);
                idle.CancelAfter(IdleFor);
                try
                {
                    await pipe.WaitForConnectionAsync(idle.Token);
                    var line = Encoding.ASCII.GetBytes(SensorProtocol.Write(Read()));
                    await pipe.WriteAsync(line, stop);
                    // Closing now would throw away what was not read yet; a client that never reads is not waited for.
                    await Task.WhenAny(Task.Run(pipe.WaitForPipeDrain, stop), Task.Delay(ClientPatience, stop));
                }
                catch (OperationCanceledException) { return; }   // asked to stop, or nobody wants temperatures any more
                catch (IOException) { }   // the client went away
                try { pipe.Disconnect(); }
                catch (InvalidOperationException) { }   // it never got as far as connecting
            }
        }
        finally { _computer?.Close(); }
    }

    private NamedPipeServerStream Create()
    {
        var security = new PipeSecurity();
        void Rule(SecurityIdentifier who, PipeAccessRights rights, AccessControlType type) => security.AddAccessRule(new PipeAccessRule(who, rights, type));
        // Not over the network, whoever it is.
        Rule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny);
        Rule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow);
        Rule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow);
        using var self = WindowsIdentity.GetCurrent();
        // In the console mode the person is also the one creating the pipe, and needs more than reading.
        Rule(new SecurityIdentifier(_userSid), self.User!.Value == _userSid ? PipeAccessRights.FullControl : PipeAccessRights.Read | PipeAccessRights.Synchronize,
            AccessControlType.Allow);
        return NamedPipeServerStreamAcl.Create(SensorProtocol.PipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous,
            0, SensorProtocol.MaxBytes, security);
    }

    /// <summary>Only the processor and the graphics cards are opened: the other sensors are not shown, so they are not touched.</summary>
    private TemperatureReading Read()
    {
        try
        {
            // The driver may have been installed after the hardware was looked up: without a processor figure, look again now and then.
            if (_computer is not null && _noProcessorFigure && Environment.TickCount64 - _openedAt > 60_000)
            {
                _computer.Close();
                _computer = null;
            }
            if (_computer is null)
            {
                var computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
                computer.Open();
                _computer = computer;
                _openedAt = Environment.TickCount64;
            }
            var cpu = new List<(string, float?)>();
            var gpu = new List<(string, float?)>();
            foreach (var hardware in _computer.Hardware)
            {
                var into = hardware.HardwareType switch
                {
                    HardwareType.Cpu => cpu,
                    HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => gpu,
                    _ => null,
                };
                if (into is null) continue;
                Collect(hardware, into);
            }
            var processor = TemperaturePick.Cpu(cpu);
            _noProcessorFigure = processor is null;
            return new TemperatureReading(processor, TemperaturePick.Gpu(gpu));
        }
        catch (Exception)
        {
            // A chip or a driver the library does not get along with: say nothing rather than fall over.
            return new TemperatureReading(null, null);
        }
    }

    private static void Collect(IHardware hardware, List<(string, float?)> into)
    {
        hardware.Update();
        foreach (var sensor in hardware.Sensors)
            if (sensor.SensorType == SensorType.Temperature) into.Add((sensor.Name, sensor.Value));
        foreach (var sub in hardware.SubHardware) Collect(sub, into);
    }
}
