using Apparatus.Core;
using Apparatus.Core.Actions;
using Apparatus.Core.Capture;
using Apparatus.Core.Notch;
using Apparatus.Core.Settings;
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
    private List<NotchPage> _editBase = new();   // the saved pages the edit started from
    private bool _enabledWhileEditing;
    private bool _typing;   // the panel has the focus and stays
    private NotchNotebook? _notebook;
    private DispatcherQueueTimer? _noteSaver;
    private NotchPerformance? _performance;
    private WeatherCache? _weather;
    private NotchShutdownStore? _shutdown;
    private DispatcherQueueTimer? _shutdownWarning;
    private IconCache? _icons;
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
        // A shutdown scheduled before Apparatus was closed still has its notice to give.
        ArmShutdownWarning();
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
        if (_editing)
        {
            FollowWhileEditing(s);
            return;
        }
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

    private void FollowWhileEditing(AppSettings s)
    {
        // Switched off in the settings: give up the edit, or the panel would stay on screen with the feature off. An edit that was
        // started with the notch already off (from the preview button) goes on.
        if (_enabledWhileEditing && !s.NotchEnabled)
        {
            FinishEdit(save: false);
            return;
        }
        _enabledWhileEditing = s.NotchEnabled;

        // The cards were changed somewhere else: saving this edit would undo that, so it starts over from them.
        var saved = NotchLayout.Normalize(s.NotchPages);
        if (_window is null || NotchLayout.Same(saved, _editBase)) return;
        _editBase = saved;
        _window.BeginEdit(saved);
        _window.ShowHint("Cartões alterados", "Mudaram nas configurações; a edição recomeçou deles.");
    }

    // ------------------------------------------------------------------------ the trigger

    private void Poll()
    {
        // A timer that ran out must be heard even while the panel is closed.
        if (Timer.TakeFinished(DateTime.UtcNow)) Services.Host.ShowBalloon("Timer", "O tempo acabou.");
        if (_pinned || _typing) return;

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
        After(TimeSpan.FromSeconds(6), () =>
        {
            if (!_pinned || _editing) return;
            if (_typing) _pinned = false;   // it closes by the usual rules when the typing is over
            else Close();
        });
    }

    // ------------------------------------------------------------------------ notes, tasks and typing

    public WeatherCache Weather => _weather ??= new WeatherCache(place => NotchWeatherWeb.Client.ForecastAsync(place), () => DateTime.UtcNow);

    // The city picked on the panel while editing: like the cards, it is kept only when the edit is finished with "Concluir".
    private WeatherPlace? _editedPlace;
    private bool _placeEdited;

    /// <summary>The city the weather card shows: the one picked in the edit under way, or else the saved one.</summary>
    public WeatherPlace? PlaceInUse => _placeEdited ? _editedPlace : Services.Settings.Current.NotchWeatherPlace;

    public void ChoosePlace(WeatherPlace place) => (_editedPlace, _placeEdited) = (place, true);

    public NotchShutdownStore Shutdown => _shutdown ??= new NotchShutdownStore(AppPaths.NotchShutdownFile);

    /// <summary>
    /// Sets (or clears) the notice before a scheduled shutdown. It is here and not in the card because the card only lives while the
    /// panel is open, and the notice has to come when the panel is closed. Called after every scheduling and cancelling, and at start.
    /// </summary>
    public void ArmShutdownWarning()
    {
        _shutdownWarning?.Stop();
        _shutdownWarning = null;
        var now = DateTime.UtcNow;
        if (Shutdown.WarnAt(now) is not { } due) return;

        var timer = _ui.CreateTimer();
        timer.Interval = due - now;
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (ReferenceEquals(_shutdownWarning, timer)) _shutdownWarning = null;
            GiveShutdownWarning();
        };
        _shutdownWarning = timer;
        timer.Start();
    }

    private void GiveShutdownWarning()
    {
        var now = DateTime.UtcNow;
        // Cancelled meanwhile, or the computer slept through it: a notice after the shutdown time says nothing useful.
        if (Shutdown.Pending(now) is not { } at || Shutdown.Warn <= 0) return;
        var left = at - now;
        // A tray notification has no buttons, but it can be clicked: the click cancels, which is what the person would be there to do.
        Services.Host.ShowBalloon("O PC vai desligar",
            $"Desliga {ShutdownPlan.At(at.ToLocalTime(), DateTime.Now)} (faltam {ShutdownPlan.Remaining(left)}). Os programas abertos serão fechados sem salvar. Clique aqui para cancelar.",
            onClick: () => _ = CancelShutdownFromNoticeAsync());
    }

    private async Task CancelShutdownFromNoticeAsync()
    {
        // The notification can be clicked long after it came: if the shutdown has gone or been cancelled meanwhile there is nothing to do.
        if (Shutdown.Pending(DateTime.UtcNow) is null) return;
        // Windows itself announces a cancelled shutdown ("Logoff cancelado"), so only a failure is worth a notice of ours.
        if (await CancelShutdownAsync()) return;
        Services.Host.ShowBalloon("Não foi possível cancelar o desligamento", "Abra o notch e use o cartão Desligar o PC, ou rode “shutdown /a”.");
    }

    /// <summary>Asks Windows to drop the scheduled shutdown and forgets it (and its notice). True when nothing is scheduled any more.</summary>
    public async Task<bool> CancelShutdownAsync()
    {
        if (!await NotchShutdownRunner.CancelAsync()) return false;
        Shutdown.Clear();
        ArmShutdownWarning();
        return true;
    }

    /// <summary>The icons of the applications that the cards open.</summary>
    public IconCache Icons => _icons ??= new IconCache(_ui, () => _window?.Scale ?? 1);

    public NotchPerformance Performance => _performance ??= new NotchPerformance(() => Services.Settings.Current.NotchTemperatures);

    public NotchNotebook Notebook => _notebook ??= new NotchNotebook(AppPaths.NotchNotesFile);

    public void BeginTyping(Microsoft.UI.Xaml.Controls.TextBox box) => _window?.BeginTyping(box);

    public void EndTyping() => _window?.EndTyping(giveFocusBack: true);

    public bool IsTypingIn(Microsoft.UI.Xaml.Controls.TextBox box) => _window?.IsTypingIn(box) == true;

    public void TypingStarted() => _typing = true;

    public void TypingEnded()
    {
        _typing = false;
        _noteSaver?.Stop();
        _notebook?.Save();
        if (!_editing && !_pinned && IsOpen) _trigger.MarkOpen();
    }

    /// <summary>The note changed: written once the typing pauses, not at every key.</summary>
    public void NoteChanged()
    {
        if (_noteSaver is null)
        {
            _noteSaver = _ui.CreateTimer();
            _noteSaver.Interval = TimeSpan.FromMilliseconds(800);
            _noteSaver.IsRepeating = false;
            _noteSaver.Tick += (_, _) => _notebook?.Save();
        }
        _noteSaver.Stop();
        _noteSaver.Start();
    }

    // ------------------------------------------------------------------------ what the cards ask for

    public NotchCardView? CreateView(NotchCard card) => card.Kind switch
    {
        NotchCatalog.Clock => new ClockCardView(this, card),
        NotchCatalog.Date => new DateCardView(this, card),
        NotchCatalog.Timer => new TimerCardView(this, card),
        NotchCatalog.Counter => new CounterCardView(this, card),
        NotchCatalog.Notes => new NotesCardView(this, card),
        NotchCatalog.Tasks => new TasksCardView(this, card),
        NotchCatalog.Metrics => new MetricsCardView(this, card),
        NotchCatalog.Weather => new WeatherCardView(this, card),
        NotchCatalog.Shutdown => new ShutdownCardView(this, card),
        NotchCatalog.App => new AppCardView(this, card),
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

    public void RunApp(NotchCard card)
    {
        string target = card.Arg.Trim();
        if (target.Length == 0)
        {
            OpenSettings();
            return;
        }
        Close();
        try { Native.ShellLauncher.Open(target); }
        catch (Exception ex)
        {
            AppLog.Warn($"Notch: opening {target} failed: {ex.Message}");
            Services.Host.ShowBalloon("Não foi possível abrir", Apparatus.Core.Actions.AppSuggestions.NameOf(Services.Apps.All, target) ?? NotchApps.NameOfFile(target));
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
        _enabledWhileEditing = Services.Settings.Current.NotchEnabled;
        _editBase = NotchLayout.Normalize(Services.Settings.Current.NotchPages);
        (_editedPlace, _placeEdited) = (null, false);
        _window.BeginEdit(_editBase);
    }

    public void FinishEdit(bool save)
    {
        if (!_editing || _window is null) return;
        var pages = save ? _window.EditedPages : NotchLayout.Normalize(Services.Settings.Current.NotchPages);
        _editing = false;
        _pinned = false;
        var (place, placeEdited) = (_editedPlace, _placeEdited);
        (_editedPlace, _placeEdited) = (null, false);
        if (save) Services.ApplySettings(s =>
        {
            s.NotchPages = pages;
            if (placeEdited) s.NotchWeatherPlace = place;
        });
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
        _shutdownWarning?.Stop();
        _poll.Stop();
        _window?.HideNow();
        _notebook?.Save();
        _performance?.Dispose();
        _window?.Close();
    }
}
