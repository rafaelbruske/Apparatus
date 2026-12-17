using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Apparatus.Native;

/// <summary>
/// The little an ordinary program does with the temperature service: ask whether it exists and start it (which the installation allows
/// to the person who installed it). Everything else needs administrator rights and is done by the service's own program.
/// </summary>
public static class SensorServiceControl
{
    private const uint ManagerConnect = 0x0001, QueryStatus = 0x0004, Start = 0x0010;
    private const int AlreadyRunning = 1056;

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenSCManagerW(string? machine, string? database, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenServiceW(nint manager, string name, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool StartServiceW(nint service, int argumentCount, nint arguments);

    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(nint handle);

    public static bool Exists(string name) => WithService(name, QueryStatus, _ => true);

    /// <summary>True when the service is starting or already running.</summary>
    public static bool TryStart(string name) =>
        WithService(name, Start, service => StartServiceW(service, 0, 0) || Marshal.GetLastWin32Error() == AlreadyRunning);

    /// <summary>The PawnIO driver (by namazso), which reading the processor's temperature needs. Apparatus does not install it.</summary>
    public static bool ProcessorDriverInstalled()
    {
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var found = machine.OpenSubKey(key);
            if (found is not null) return true;
        }
        return false;
    }

    private static bool WithService(string name, uint access, Func<nint, bool> use)
    {
        nint manager = OpenSCManagerW(null, null, ManagerConnect);
        if (manager == 0) return false;
        try
        {
            nint service = OpenServiceW(manager, name, access);
            if (service == 0) return false;
            try { return use(service); }
            finally { CloseServiceHandle(service); }
        }
        finally { CloseServiceHandle(manager); }
    }
}
