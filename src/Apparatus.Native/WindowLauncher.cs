using System.ComponentModel;
using System.Diagnostics;
using Apparatus.Core;
using Apparatus.Core.Actions;

namespace Apparatus.Native;

/// <summary>Opens an application and, once its window shows up, puts it on the chosen monitor and position.</summary>
internal static class WindowLauncher
{
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(20);
    private const int PollMs = 150;
    private const int ShownPauseMs = 300;     // a window just shown is often still sizing itself
    private const int SecondPassMs = 700;     // some applications restore their last position after showing the window

    public static async Task OpenAsync(ProcessStartInfo psi, string target, WindowPlacement placement, CancellationToken ct)
    {
        var before = Windows().Select(w => w.Handle).ToHashSet();
        nint foregroundBefore = Interop.GetForegroundWindow();
        bool asAdministrator = psi.Verb == "runas";

        int? processId = ProcessRunner.StartDetached(psi);
        // Windows does not let a program move the windows of one running with more rights than its own.
        if (asAdministrator && !Environment.IsPrivilegedProcess)
            throw new InvalidOperationException("O aplicativo foi aberto como administrador, e o Windows não deixa o Apparatus mover a janela dele.");

        string? processName = LaunchedWindow.ProcessNameOf(target);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < GiveUpAfter)
        {
            await Task.Delay(PollMs, ct).ConfigureAwait(false);
            if (LaunchedWindow.Pick(Windows(), before, Interop.GetForegroundWindow(), foregroundBefore, processId, processName, clock.Elapsed) is not { } window)
                continue;

            await Task.Delay(ShownPauseMs, ct).ConfigureAwait(false);
            if (!StillThere(window)) { before.Add(window); continue; }   // a splash screen that has already gone: wait for the real one
            WindowManager.Arrange(window, placement);

            await Task.Delay(SecondPassMs, ct).ConfigureAwait(false);
            if (!StillThere(window)) { before.Add(window); continue; }
            WindowManager.Arrange(window, placement);
            AppLog.Info($"Window of {processName ?? "the application"} placed after {clock.ElapsedMilliseconds} ms");
            return;
        }
        throw new TimeoutException("O aplicativo foi aberto, mas a janela dele não apareceu para ser posicionada.");
    }

    private static bool StillThere(nint window) => Interop.IsWindow(window) && Interop.IsWindowVisible(window);

    /// <summary>The windows a user would call open: visible, with a title, not tool windows or parts of another one.</summary>
    private static unsafe List<WindowCandidate> Windows()
    {
        var found = new List<WindowCandidate>();
        var names = new Dictionary<uint, string>();
        Interop.EnumWindows((hwnd, _) =>
        {
            if (!Interop.IsWindowVisible(hwnd) || Interop.GetWindow(hwnd, Interop.GW_OWNER) != 0) return true;
            if ((Interop.GetWindowLongPtr(hwnd, Interop.GWL_EXSTYLE) & Interop.WS_EX_TOOLWINDOW) != 0) return true;
            // "Cloaked" windows count as visible but are not on screen (suspended Store applications, other virtual desktops).
            if (Interop.DwmGetWindowInt(hwnd, Interop.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            char* title = stackalloc char[4];
            if (Interop.GetWindowTextW(hwnd, title, 4) == 0) return true;

            Interop.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == Environment.ProcessId) return true;
            if (!names.TryGetValue(pid, out string? name)) names[pid] = name = NameOf(pid);
            bool resizable = (Interop.GetWindowLongPtr(hwnd, Interop.GWL_STYLE) & Interop.WS_THICKFRAME) != 0;
            found.Add(new WindowCandidate(hwnd, (int)pid, name, resizable));
            return true;
        }, 0);
        return found;
    }

    private static string NameOf(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return "";
        }
    }
}
