using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Apparatus.Native;

/// <summary>
/// Reads what the performance card shows: processor, memory, network and graphics card, the same figures the Task Manager uses, with no
/// administrator rights and no driver. Temperatures are not here: Windows does not give them.
/// </summary>
public sealed class SystemSensors : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem   // PDH_FMT_COUNTERVALUE_ITEM_W on a 64-bit system
    {
        public nint Name;
        public uint Status;
        public double Value;
    }

    private const uint PdhFormatDouble = 0x00000200, PdhMoreData = 0x800007D2;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? source, nint userData, out nint query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(nint query, string path, nint userData, out nint counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(nint query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint items);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(nint query);

    private nint _query, _gpu;
    private bool _gpuUnavailable;

    /// <summary>Running times of all processors since the computer started; kernel includes idle.</summary>
    public (long Idle, long Kernel, long User)? ProcessorTimes() =>
        GetSystemTimes(out long idle, out long kernel, out long user) ? (idle, kernel, user) : null;

    /// <summary>Physical memory, in bytes.</summary>
    public (long Total, long Available)? Memory()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status) ? ((long)status.TotalPhysical, (long)status.AvailablePhysical) : null;
    }

    /// <summary>
    /// Bytes received and sent since the adapters came up, over those that lead somewhere (they have a gateway): virtual adapters between
    /// virtual machines would count the same traffic twice.
    /// </summary>
    public (long Received, long Sent) Network()
    {
        long received = 0, sent = 0;
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback) continue;
            try
            {
                if (adapter.GetIPProperties().GatewayAddresses.Count == 0) continue;
                var statistics = adapter.GetIPStatistics();
                received += statistics.BytesReceived;
                sent += statistics.BytesSent;
            }
            catch (NetworkInformationException) { }   // the adapter left while being read
        }
        return (received, sent);
    }

    /// <summary>
    /// Use of each graphics engine by each program since the reading before (the first call gives none). Null when this computer has no
    /// such counters.
    /// </summary>
    public IReadOnlyList<(string Instance, double Value)>? GpuEngines()
    {
        if (_gpuUnavailable) return null;
        if (_query == 0)
        {
            if (PdhOpenQueryW(null, 0, out _query) != 0 || PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _gpu) != 0)
            {
                _gpuUnavailable = true;
                return null;
            }
        }
        if (PdhCollectQueryData(_query) != 0) return Array.Empty<(string, double)>();

        uint size = 0;
        if (PdhGetFormattedCounterArrayW(_gpu, PdhFormatDouble, ref size, out _, 0) != PdhMoreData || size == 0)
            return Array.Empty<(string, double)>();
        nint buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(_gpu, PdhFormatDouble, ref size, out uint count, buffer) != 0) return Array.Empty<(string, double)>();
            var engines = new List<(string, double)>((int)count);
            int stride = Marshal.SizeOf<CounterItem>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + i * stride);
                // 0 and 1 are a valid value and new data; anything else is a program that just came or went.
                if (item.Status <= 1 && Marshal.PtrToStringUni(item.Name) is { } name) engines.Add((name, item.Value));
            }
            return engines;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose()
    {
        if (_query != 0) PdhCloseQuery(_query);
        _query = 0;
    }
}
