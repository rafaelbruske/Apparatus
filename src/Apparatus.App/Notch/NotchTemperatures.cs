using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using Apparatus.Core;
using Apparatus.Core.Sensors;
using Apparatus.Native;

namespace Apparatus.App;

public enum SensorSetupResult { Done, Cancelled, Failed }

/// <summary>
/// The app's side of the temperature service: what state it is in, installing and removing it (Windows asks for permission each time)
/// and reading from it.
/// </summary>
public static class NotchTemperatures
{
    private const int RefusedByUser = 1223;   // ERROR_CANCELLED: "No" on the prompt of Windows
    private static long _startedAt;

    private static string ShippedExecutable => Path.Combine(AppContext.BaseDirectory, "sensors", SensorProtocol.ExecutableName);

    private static string InstalledExecutable => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), SensorProtocol.FolderName, SensorProtocol.ExecutableName);

    public static SensorState State() => SensorSetup.StateOf(
        SensorServiceControl.Exists(SensorProtocol.ServiceName), VersionOf(InstalledExecutable),
        File.Exists(ShippedExecutable) ? Version.Parse(SensorProtocol.Revision) : null);

    public static bool ProcessorDriverInstalled => SensorServiceControl.ProcessorDriverInstalled();

    public static Task<SensorSetupResult> InstallAsync()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return RunElevatedAsync(ShippedExecutable, "--install", identity.User!.Value);
    }

    // Removed by the copy that came with the app: the installed one cannot delete its own file while it runs.
    public static Task<SensorSetupResult> RemoveAsync() =>
        RunElevatedAsync(File.Exists(ShippedExecutable) ? ShippedExecutable : InstalledExecutable, "--uninstall");

    /// <summary>
    /// Called by the uninstaller, so that uninstalling Apparatus does not leave the service behind. Taking a service away needs
    /// administrator rights: Windows asks for them, as for installing. It runs a copy of the shipped program from its own temporary
    /// folder and does not wait (the app's folder is deleted right after this returns, and the installed copy is the one to be removed).
    /// If the person says no, or does not answer in time, the service stays and can be removed with <c>sc delete ApparatusSensors</c>.
    /// </summary>
    public static void RemoveForUninstall()
    {
        try
        {
            if (!SensorServiceControl.Exists(SensorProtocol.ServiceName) && !File.Exists(InstalledExecutable)) return;
            if (!File.Exists(ShippedExecutable)) return;
            string folder = Path.Combine(Path.GetTempPath(), SensorProtocol.NewRemovalFolderName());
            Directory.CreateDirectory(folder);
            string copy = Path.Combine(folder, SensorProtocol.ExecutableName);
            File.Copy(ShippedExecutable, copy);
            var start = new ProcessStartInfo(copy) { UseShellExecute = true, Verb = "runas" };
            start.ArgumentList.Add("--uninstall");
            Process.Start(start)?.Dispose();
        }
        catch (Exception)
        {
            // Nothing more to do while uninstalling (the prompt was refused, or the temporary folder is not writable).
        }
    }

    /// <summary>Null when there is no answer yet; the service is started if it was not running, and answers a little later.</summary>
    public static async Task<TemperatureReading?> ReadAsync()
    {
        if (await SensorClient.ReadAsync() is { } reading) return reading;
        long now = Environment.TickCount64;
        if (now - _startedAt > 5000)
        {
            _startedAt = now;
            SensorServiceControl.TryStart(SensorProtocol.ServiceName);
        }
        return null;
    }

    private static Version? VersionOf(string path)
    {
        try
        {
            return File.Exists(path) && Version.TryParse(FileVersionInfo.GetVersionInfo(path).FileVersion, out var version) ? version : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static async Task<SensorSetupResult> RunElevatedAsync(string executable, params string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo(executable) { UseShellExecute = true, Verb = "runas" };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            // Starting waits for the answer to the prompt: not on the window's thread.
            using var process = await Task.Run(() => Process.Start(start));
            if (process is null) return SensorSetupResult.Failed;
            await process.WaitForExitAsync();
            if (process.ExitCode == 0) return SensorSetupResult.Done;
            AppLog.Warn($"Notch: the temperature service setup ({arguments[0]}) ended with code {process.ExitCode}.");
            return SensorSetupResult.Failed;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == RefusedByUser)
        {
            return SensorSetupResult.Cancelled;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            AppLog.Warn($"Notch: the temperature service setup ({arguments[0]}) failed: {ex.Message}");
            return SensorSetupResult.Failed;
        }
    }
}
