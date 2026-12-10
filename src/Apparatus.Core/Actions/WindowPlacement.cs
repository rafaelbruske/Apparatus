namespace Apparatus.Core.Actions;

/// <summary>Where the "open application" step puts the window of what it opens.</summary>
/// <param name="Monitor">1 is the primary monitor, then the others from left to right; 0 leaves it where it opens.</param>
/// <param name="Position">A window command ("maximize", "left-half"…); empty leaves the window as it opens.</param>
public sealed record WindowPlacement(int Monitor, string Position)
{
    public const string MonitorKey = "monitor";
    public const string PositionKey = "position";

    public bool IsNone => Monitor <= 0 && Position.Length == 0;

    public static WindowPlacement Of(ActionStep step) => new(step.GetInt(MonitorKey, 0), step.Get(PositionKey));

    /// <summary>The monitors in the order they are numbered: the primary one first, then from left to right, top to bottom.</summary>
    public static IReadOnlyList<T> NumberMonitors<T>(IEnumerable<T> monitors, Func<T, bool> isPrimary, Func<T, int> left, Func<T, int> top) =>
        monitors.OrderByDescending(isPrimary).ThenBy(left).ThenBy(top).ToList();
}

/// <summary>A window on the screen: as much of it as it takes to tell which one an application has just opened.</summary>
/// <param name="Resizable">The user can resize it. Splash screens and "loading" windows usually cannot be.</param>
public sealed record WindowCandidate(nint Handle, int ProcessId, string ProcessName, bool Resizable);

/// <summary>
/// Finds the window of an application that was just launched. Windows does not say which one it is: the program started may hand
/// over to another one (an updater, a Store application) or to a copy of itself that was already running.
/// </summary>
public static class LaunchedWindow
{
    /// <summary>With no new window after this long, the application was most likely open already: its window is used.</summary>
    public static readonly TimeSpan AlreadyOpenAfter = TimeSpan.FromSeconds(2.5);

    /// <summary>After this long a new window is taken even if it cannot be tied to the application or cannot be resized.</summary>
    public static readonly TimeSpan SettleForLessAfter = TimeSpan.FromSeconds(5);

    /// <summary>The name of the process a target starts ("notepad++" for a path to notepad++.exe), or null when it cannot be told.</summary>
    public static string? ProcessNameOf(string target)
    {
        string text = target.Trim().Trim('"');
        if (!text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        string file = text[(text.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
        return file.Length > 4 ? file[..^4] : null;
    }

    /// <summary>The window to arrange, or null while it has not shown up.</summary>
    /// <param name="now">The windows on the screen now.</param>
    /// <param name="before">The windows that were there before the launch.</param>
    /// <param name="elapsed">Time since the launch.</param>
    public static nint? Pick(IReadOnlyList<WindowCandidate> now, IReadOnlySet<nint> before, nint foreground, nint foregroundBefore,
        int? launchedProcessId, string? processName, TimeSpan elapsed)
    {
        bool Belongs(WindowCandidate w) =>
            w.ProcessId == launchedProcessId || (processName is not null && w.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase));

        var fresh = now.Where(w => !before.Contains(w.Handle)).ToList();

        // A new window of the application itself; failing that, a new one that took the focus (an updater or a Store application).
        var best = fresh.Where(w => w.Resizable && Belongs(w)).OrderByDescending(w => w.Handle == foreground).FirstOrDefault()
                   ?? fresh.FirstOrDefault(w => w.Resizable && w.Handle == foreground);
        if (best is not null) return best.Handle;

        if (elapsed >= SettleForLessAfter)
        {
            var late = fresh.FirstOrDefault(Belongs) ?? fresh.FirstOrDefault(w => w.Resizable);
            if (late is not null) return late.Handle;
        }

        if (fresh.Count == 0 && elapsed >= AlreadyOpenAfter)
        {
            var open = now.Where(w => w.Resizable && Belongs(w)).OrderByDescending(w => w.Handle == foreground).FirstOrDefault()
                       ?? now.FirstOrDefault(w => w.Resizable && w.Handle == foreground && foreground != foregroundBefore);
            if (open is not null) return open.Handle;
        }
        return null;
    }
}
