using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Apparatus.Core;

namespace Apparatus.App;

/// <summary>Asks Windows itself to shut the computer down later (shutdown.exe), so that it goes on counting if Apparatus is closed.</summary>
internal static class NotchShutdownRunner
{
    private const int AlreadyScheduled = 1190, NothingScheduled = 1116;
    private const string Comment = "Desligamento agendado pelo Apparatus";

    public static async Task<bool> ScheduleAsync(int seconds)
    {
        string[] arguments = { "/s", "/t", seconds.ToString(CultureInfo.InvariantCulture), "/c", Comment };
        int code = await RunAsync(arguments);
        if (code == AlreadyScheduled)
        {
            // Another shutdown is counting (ours from before, or one of Windows): the user just asked for this one.
            await RunAsync("/a");
            code = await RunAsync(arguments);
        }
        return code == 0;
    }

    /// <summary>True when nothing is scheduled any more, whether it was cancelled now or there was nothing to cancel.</summary>
    public static async Task<bool> CancelAsync() => await RunAsync("/a") is 0 or NothingScheduled;

    private static async Task<int> RunAsync(params string[] arguments)
    {
        try
        {
            // The full path: nothing found along the PATH may stand in for it.
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe")) { UseShellExecute = false, CreateNoWindow = true };
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("shutdown.exe did not start");
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            AppLog.Warn($"Notch: shutdown.exe failed: {ex.Message}");
            return -1;
        }
    }
}
