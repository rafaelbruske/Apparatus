using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;
using Apparatus.Core.Sensors;

namespace Apparatus.Sensors;

/// <summary>
/// Puts the service in place and takes it away, with the administrator rights the user granted. The program is copied into Program
/// Files, which only administrators can change: a service running from the user's own folder would let any program of theirs become
/// the system by replacing the file.
/// </summary>
internal static class Setup
{
    private const int Done = 0, Failed = 1, NotAdministrator = 5;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), SensorProtocol.FolderName);

    public static int Install(string userSid)
    {
        if (!IsAdministrator()) return NotAdministrator;
        if (!SensorProtocol.IsUserSid(userSid) || Environment.ProcessPath is not { } self) return Failed;
        try
        {
            bool exists = Exists();
            if (exists) StopService();
            Directory.CreateDirectory(Folder);
            string target = Path.Combine(Folder, SensorProtocol.ExecutableName);
            // Only the program itself (it is published as one file): copying the folder would carry along anything planted in it.
            File.Copy(self, target, overwrite: true);

            string command = $"\"{target}\" --service {userSid}";
            if (!Sc(exists ? "config" : "create", SensorProtocol.ServiceName, "binPath=", command, "start=", "demand",
                    "DisplayName=", "Apparatus: temperaturas")) return Failed;
            Sc("description", SensorProtocol.ServiceName, "Lê a temperatura do processador e da placa de vídeo para o notch do Apparatus. Só responde; não recebe comandos.");
            return Sc("sdset", SensorProtocol.ServiceName, SensorProtocol.ServiceSecurity(userSid)) ? Done : Failed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return Failed;
        }
    }

    public static int Uninstall()
    {
        if (!IsAdministrator()) return NotAdministrator;
        try
        {
            if (Exists())
            {
                StopService();
                if (!Sc("delete", SensorProtocol.ServiceName)) return Failed;
            }
            string installed = Path.Combine(Folder, SensorProtocol.ExecutableName);
            // Run from the installed copy (the app no longer had its own), Windows does not let go of the file: the service is gone,
            // which is what matters, and the file stays behind.
            if (Directory.Exists(Folder) && !string.Equals(Environment.ProcessPath, installed, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(installed);
                if (!Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
            }
            ClearAwayOwnFolder();
            return Done;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return Failed;
        }
    }

    /// <summary>
    /// When the uninstaller ran this from a copy of its own in the temporary folder, that copy is left over once it ends: a program cannot
    /// delete the file it runs from, so a short-lived shell does it a few seconds later. Only a folder named as the uninstaller names it.
    /// </summary>
    private static void ClearAwayOwnFolder()
    {
        string? folder = Path.GetDirectoryName(Environment.ProcessPath);
        if (!SensorProtocol.IsRemovalFolder(folder)) return;
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true,
                Arguments = $"/c ping -n 4 127.0.0.1 >nul & rd /s /q \"{folder}\"",
            };
            Process.Start(start)?.Dispose();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // A leftover file in the temporary folder is not worth failing the removal for.
        }
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool Exists() =>
        ServiceController.GetServices().Any(s => s.ServiceName == SensorProtocol.ServiceName);

    private static void StopService()
    {
        using var service = new ServiceController(SensorProtocol.ServiceName);
        if (service.Status != ServiceControllerStatus.Stopped)
        {
            if (service.Status != ServiceControllerStatus.StopPending) service.Stop();
            service.WaitForStatus(ServiceControllerStatus.Stopped, Patience);
        }
    }

    private static bool Sc(params string[] arguments)
    {
        // The full path: an elevated program must not look for "sc" wherever the PATH points.
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe")) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("sc.exe did not start");
        process.WaitForExit();
        return process.ExitCode == 0;
    }
}
