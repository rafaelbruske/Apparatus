using Apparatus.Core;
using Apparatus.Core.Actions;
using Apparatus.Core.Capture;
using Apparatus.Core.Notch;
using Apparatus.Native;
using Microsoft.UI.Dispatching;

namespace Apparatus.App;

/// <summary>
/// Watches for the pointer resting at the top edge of the screen and then shows the notch. Does nothing at all (no timer, no window)
/// while the feature is off, which is how it ships.
/// </summary>
public sealed class NotchService : IDisposable
{
    private static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(60);

    private readonly DispatcherQueue _ui;
    private readonly NotchTrigger _trigger = new();
    private readonly DispatcherQueueTimer _poll;
    private NotchWindow? _window;
    private bool _dirty = true;
    private bool _pinned;
    private bool _editing;   // the panel stays, and the saved pages are not reloaded under the edit
    private RectD _screen;
    private double _scale = 1;

    public NotchService(AppServices services, DispatcherQueue ui)
    {
        Services = services;
        _ui = ui;
        _poll = ui.CreateTimer();
        _poll.Interval = PollEvery;
        _poll.Tick += (_, _) =>
        {
            // A fault here repeats every 60 ms: log it once and switch the notch off rather than take the whole program down.
            try { Poll(); }
            catch (Exception ex)
            {
                AppLog.Error("Notch: the pointer check failed; the notch is switched off until the next start", ex);
                _poll.Stop();
            }
        };
        services.Settings.Changed += (_, _) => _ui.TryEnqueue(ApplySettings);
        ApplySettings();
    }

    public AppServices Services { get; }

    public CountdownTimer Timer { get; } = new(25);

    public NotchMedia Media { get; } = new();

    /// <summary>The counter card's value. Shared by every counter card and kept only while the program runs.</summary>
    public int Counter { get; set; }

    public bool IsOpen => _window?.IsShown == true;

    public void ApplySettings()
    {
        var s = Services.Settings.Current;
        _dirty = true;
        if (_editing) return;
        if (_window is { IsShown: true } && _pinned) _window.Rebuild(NotchLayout.Normalize(s.NotchPages));
        if (s.NotchEnabled || _pinned)
        {
            if (!_poll.IsRunning) _poll.Start();
        }
        else
        {
            _poll.Stop();
            _trigger.Reset(pointerInZone: false);
            _window?.HideNow();
        }
    }

    // ------------------------------------------------------------------------ the trigger

    private void Poll()
    {
        // A timer that ran out must be heard even while the panel is closed.
        if (Timer.TakeFinished(DateTime.UtcNow)) Services.Host.ShowBalloon("Timer", "O tempo acabou.");
        if (_pinned) return;

        var s = Services.Settings.Current;
        var (px, py) = WindowHelpers.CursorPosition();
        var monitors = Monitors();
        var screens = monitors.Select(m => m.Bounds).ToList();
        var primary = monitors.FirstOrDefault(m => m.IsPrimary)?.Bounds ?? monitors[0].Bounds;

        RectD zone = default, panel = default;
        var underMonitor = monitors.FirstOrDefault(m => m.Bounds.Contains(px, py));
        RectD? under = underMonitor?.Bounds;
        if (under is { } over)
        {
            double scale = underMonitor!.Scale;
            if (NotchOptions.AllScreens(s) || over == primary)
            {
                var candidate = NotchTrigger.ZoneFor(over, NotchOptions.ZoneWidthDip(s) * scale, NotchOptions.ZoneHeightPx);
                if (NotchScreens.HasTopEdge(over, screens, candidate.X, candidate.Right)) zone = candidate;
            }
        }
        if (_trigger.IsOpen)
        {
            var (w, h) = (_window ?? throw new InvalidOperationException()).SizePx(_scale);
            panel = NotchTrigger.PanelFor(_screen, w, h, NotchOptions.CloseMarginDip * _scale);
        }

        bool needsState = _trigger.IsOpen || (!zone.IsEmpty && zone.Contains(px, py));
        bool away = needsState && NotchScreens.StepAside(ScreenState.Current());

        _trigger.OpenDelayMs = NotchOptions.OpenDelayMs(s);
        switch (_trigger.Tick(px, py, NotchNative.IsPrimaryButtonDown(), away, zone, panel, Environment.TickCount64))
        {
            case NotchAction.Open when under is { } here:
                Open(here, underMonitor!.Scale);
                break;
            case NotchAction.Close:
                _window?.Dismiss();
                break;
        }
    }

    /// <summary>The screens, asked again every couple of seconds: they change rarely and listing them is not free.</summary>
    private IReadOnlyList<MonitorInfoData> Monitors()
    {
        if (_monitors is null || Environment.TickCount64 - _monitorsAt > 2000)
        {
            var found = _screens.Monitors();
            if (found.Count > 0) { _monitors = found; _monitorsAt = Environment.TickCount64; }
        }
        return _monitors ?? throw new InvalidOperationException("No screen was found");
    }

    private readonly GdiFrameSource _screens = new();
    private IReadOnlyList<MonitorInfoData>? _monitors;
    private long _monitorsAt;

    private void Open(RectD screen, double scale)
    {
        _screen = screen;
        _scale = scale;
        EnsureWindow().Present(screen, scale);
    }

    private NotchWindow EnsureWindow()
    {
        if (_window is null)
        {
            AppLog.Info("Notch: creating the window");
            _window = new NotchWindow(this);
        }
        if (_dirty)
        {
            _dirty = false;
            AppLog.Info("Notch: building the pages");
            _window.Rebuild(NotchLayout.Normalize(Services.Settings.Current.NotchPages));
            AppLog.Info("Notch: pages built");
        }
        return _window;
    }

    /// <summary>Test aid (<c>--notch</c>): shows the panel on the primary screen and keeps it there, without the pointer.</summary>
    public void ShowPinned()
    {
        if (_editing) return;
        _pinned = true;
        _poll.Start();
        var main = Monitors().FirstOrDefault(m => m.IsPrimary) ?? Monitors()[0];
        var primary = main.Bounds;
        double scale = main.Scale;
        _screen = primary;
        _scale = scale;
        _trigger.MarkOpen();
        EnsureWindow().Present(primary, scale);
    }

    /// <summary>The "show for a few seconds" button of the settings page: works even with the notch switched off.</summary>
    public void Preview()
    {
        ShowPinned();
        After(TimeSpan.FromSeconds(6), () => { if (_pinned && !_editing) Close(); });
    }

    // ------------------------------------------------------------------------ what the cards ask for

    public NotchCardView? CreateView(NotchCard card) => card.Kind switch
    {
        NotchCatalog.Clock => new ClockCardView(this, card),
        NotchCatalog.Date => new DateCardView(this, card),
        NotchCatalog.Timer => new TimerCardView(this, card),
        NotchCatalog.Counter => new CounterCardView(this, card),
        NotchCatalog.Media => new MediaCardView(this, card),
        NotchCatalog.Clipboard => new ClipboardCardView(this, card),
        NotchCatalog.Disk => new DiskCardView(this, card),
        NotchCatalog.Launcher or NotchCatalog.Capture or NotchCatalog.Settings or NotchCatalog.Action => new ShortcutCardView(this, card),
        _ => null,
    };

    public ActionDefinition? FindAction(string uid) =>
        string.IsNullOrWhiteSpace(uid) ? null : Services.Actions.All.FirstOrDefault(a => string.Equals(a.Uid, uid, StringComparison.OrdinalIgnoreCase));

    public void RunShortcut(NotchCard card)
    {
        Close();
        switch (card.Kind)
        {
            case NotchCatalog.Launcher:
                Services.ShowLauncher?.Invoke(null);
                break;
            case NotchCatalog.Settings:
                Services.ShowSettings?.Invoke("general");
                break;
            case NotchCatalog.Capture:
                // Wait for the panel to slide away: it must not be in the picture.
                After(TimeSpan.FromMilliseconds(400), () => Services.CaptureHost?.StartCapture());
                break;
            case NotchCatalog.Action:
                if (FindAction(card.Arg) is { } action) Services.ActionHost?.Run(action.Id);
                break;
        }
    }

    /// <summary>Shows or clears the line at the bottom of the panel that names what the pointer is over.</summary>
    public void ShowHint(string? title, string? summary) => _window?.ShowHint(title, summary);

    public void OpenSettings()
    {
        Close();
        Services.ShowSettings?.Invoke("notch");
    }

    /// <summary>The pencil: the open panel turns into its own editor and stays put until the user finishes.</summary>
    public void BeginEdit()
    {
        if (_editing || _window is not { IsShown: true }) return;
        _editing = true;
        _pinned = true;
        _window.BeginEdit(NotchLayout.Normalize(Services.Settings.Current.NotchPages));
    }

    public void FinishEdit(bool save)
    {
        if (!_editing || _window is null) return;
        var pages = save ? _window.EditedPages : NotchLayout.Normalize(Services.Settings.Current.NotchPages);
        _editing = false;
        _pinned = false;
        if (save) Services.ApplySettings(s => s.NotchPages = pages);
        _window.EndEdit(pages);
        // Back to normal: it closes when the pointer leaves, or right away when the notch is off (opened by the settings page).
        if (Services.Settings.Current.NotchEnabled) _trigger.MarkOpen();
        else Close();
    }

    /// <summary>Closes the panel and makes the pointer leave the strip before it can open again.</summary>
    public void Close()
    {
        _pinned = false;
        _trigger.Reset(pointerInZone: true);
        _window?.Dismiss();
        if (!Services.Settings.Current.NotchEnabled) _poll.Stop();
    }

    private void After(TimeSpan delay, Action action)
    {
        var timer = _ui.CreateTimer();
        timer.Interval = delay;
        timer.IsRepeating = false;
        timer.Tick += (_, _) => action();
        timer.Start();
    }

    public void Dispose()
    {
        _poll.Stop();
        _window?.HideNow();
        _window?.Close();
    }
}
