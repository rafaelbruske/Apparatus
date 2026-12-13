using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using Apparatus.Core;
using Apparatus.Core.Backup;
using Apparatus.Core.Input;
using Apparatus.Core.Settings;
using Apparatus.Core.Sync;
using Apparatus.Core.Sync.Google;
using Microsoft.UI.Dispatching;

namespace Apparatus.App;

/// <summary>
/// Sync between computers, through a folder (carried by Google Drive, OneDrive, Dropbox or similar) or straight through the
/// user's Google Drive. The rules of the merge are <see cref="SyncEngine"/>'s; here are the choice of storage, the timers, the
/// folder watcher, the safety copies and the notices.
/// Files are read and written off the UI thread; the local data changes on it, where its listeners expect to be.
/// </summary>
public sealed class SyncService : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(8);
    /// <summary>For what a folder watcher misses (a cloud program replacing the folder, a network share).</summary>
    private static readonly TimeSpan Periodic = TimeSpan.FromMinutes(2);
    private const int SafetyCopiesKept = 10;

    private readonly AppServices _services;
    private readonly BackupService _backup;
    private readonly SyncEngine _engine;
    private readonly DispatcherQueue _ui;
    private readonly SemaphoreSlim _running = new(1, 1);
    private readonly Timer _timer;
    private Timer? _periodicTimer;
    private FileSystemWatcher? _watcher;
    private string? _watched;
    private string _notified = "";
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly GoogleAccountStore _accounts = GoogleAccountStore.CreateDefault(AppPaths.GoogleAccountFile);
    private readonly object _storageGate = new();
    private GoogleAccount? _account;
    private GoogleDriveStorage? _drive;

    public SyncService(AppServices services, BackupService backup)
    {
        _services = services;
        _backup = backup;
        _ui = DispatcherQueue.GetForCurrentThread();
        var local = new SyncLocalData(services.Settings, services.Snippets, services.Actions, services.StartLayout);
        _engine = new SyncEngine(local, SyncPasswordStore.CreateDefault(AppPaths.SyncPasswordFile),
            Storage, AppPaths.SyncStateFile, () => SaveSafetyCopy(backup));
        _account = _accounts.Get();
        _timer = new Timer(_ => _ui.TryEnqueue(() => _ = SyncNowAsync()), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Human-readable result of the last thing the service did (shown in the settings).</summary>
    public string Status { get; private set; } = "";

    /// <summary>What the last run found: conflicts, actions to approve, notices.</summary>
    public SyncReport Report { get; private set; } = new(SyncOutcome.Off);

    /// <summary>Raised on the UI thread when <see cref="Status"/> or <see cref="Report"/> change.</summary>
    public event Action? Changed;

    public string? Folder => _services.Settings.Current.SyncFolder is { Length: > 0 } f ? f : null;

    /// <summary>Sync goes straight to the Google Drive (a chosen folder takes precedence).</summary>
    public bool UsesGoogle => Folder is null && _account is { IsConnected: true };

    public bool IsActive => Folder is not null || UsesGoogle;

    /// <summary>The connected account's address, when Google told it.</summary>
    public string GoogleEmail => _account?.Email ?? "";

    /// <summary>The application's identity kept from an earlier connection, if any.</summary>
    public GoogleClient? SavedGoogleClient => _account is { ClientId.Length: > 0 } a ? a.Client : null;

    /// <summary>"O Google Drive" or "A pasta", for the messages.</summary>
    public string Place => UsesGoogle ? "O Google Drive" : "A pasta";

    public bool EncryptionEnabled => _engine.EncryptionEnabled;

    private ISyncStorage? Storage()
    {
        if (Folder is { } folder) return new FolderSyncStorage(folder);
        lock (_storageGate)
        {
            if (_account is not { IsConnected: true } account) return null;
            return _drive ??= new GoogleDriveStorage(_http, account);
        }
    }

    public void Start()
    {
        _services.Snippets.Changed += (_, _) => Schedule();
        _services.Actions.Changed += (_, _) => Schedule();
        _services.StartLayout.Changed += (_, _) => Schedule();
        _services.Settings.Changed += (_, _) => Schedule();
        _periodicTimer = new Timer(_ => Schedule(), null, Periodic, Periodic);
        Schedule(StartupDelay);
    }

    private void Schedule() => Schedule(Debounce);

    private void Schedule(TimeSpan delay)
    {
        if (!IsActive) return;
        _timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    // ----------------------------------------------------------------- running

    /// <summary>
    /// Reads the folder, merges and writes this computer's file. Call on the UI thread.
    /// <paramref name="join"/>: the user agreed to combine this computer's data with the folder's.
    /// </summary>
    public async Task SyncNowAsync(bool join = false, bool shareLocal = true)
    {
        await _running.WaitAsync();
        try
        {
            Watch(Folder);
            if (!IsActive)
            {
                Show(new SyncReport(SyncOutcome.Off), "");
                return;
            }
            var snapshot = await Task.Run(_engine.Read);
            var report = _engine.Run(snapshot, join, shareLocal);
            bool wrote = await Task.Run(_engine.Publish);
            Watch(Folder);   // the first write creates the directory
            Show(report, Describe(report, wrote));
        }
        catch (GoogleSignInException ex)
        {
            AppLog.Warn($"Sync needs a new sign-in: {ex.Message}");
            Show(new SyncReport(SyncOutcome.NeedsSignIn), ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            AppLog.Warn($"Sync failed: {ex.Message}");
            Show(new SyncReport(SyncOutcome.Failed), $"Não foi possível sincronizar: {ex.Message}");
        }
        catch (Exception ex)
        {
            // A timer must never bring the program down; the log keeps the whole story.
            AppLog.Error("Sync failed", ex);
            Show(new SyncReport(SyncOutcome.Failed), $"Não foi possível sincronizar: {ex.Message}");
        }
        finally
        {
            _running.Release();
        }
    }

    /// <summary>Empty when there is nothing new to say (the previous line stays).</summary>
    private string Describe(SyncReport report, bool wrote) => report.Outcome switch
    {
        SyncOutcome.NeedsJoin => $"{Place} tem dados de {string.Join(", ", report.Devices)}. Combine para começar.",
        SyncOutcome.NeedsPassword => "Parada: falta a senha da sincronização neste computador.",
        SyncOutcome.Failed => "Ainda não foi possível ler os arquivos dos outros computadores. Tentando de novo.",
        SyncOutcome.MassDeletion => $"Parada: {report.Vanished} itens sumiram deste computador. Diga o que fazer.",
        SyncOutcome.Synced when report.Received > 0 => $"Sincronizado às {DateTime.Now:HH:mm:ss}: {report.Received} item(ns) atualizado(s) aqui.",
        SyncOutcome.Synced when wrote || Status.Length == 0 || Report.Outcome != SyncOutcome.Synced =>
            $"Sincronizado às {DateTime.Now:HH:mm:ss}{(EncryptionEnabled ? ", criptografado" : "")}.",
        _ => "",
    };

    private void Show(SyncReport report, string status)
    {
        Report = report;
        if (status.Length > 0 || report.Outcome == SyncOutcome.Off)
        {
            if (status != Status && status.Length > 0) AppLog.Info("Sync: " + status);
            Status = status;
        }
        Notify(report);
        Changed?.Invoke();
    }

    /// <summary>One notice for each new thing that needs the user.</summary>
    private void Notify(SyncReport report)
    {
        (string Key, string Title, string Text)? notice =
            report.Outcome == SyncOutcome.NeedsJoin ? ("join", "Sincronização", $"{Place} tem dados de outro computador. Clique para combinar.")
            : report.Outcome == SyncOutcome.NeedsSignIn ? ("signin", "Sincronização parada", "É preciso conectar ao Google Drive de novo. Clique para ver.")
            : report.Outcome == SyncOutcome.NeedsPassword ? ("password", "A sincronização precisa da senha", "Clique para digitá-la.")
            : report.Outcome == SyncOutcome.MassDeletion ? ("vanished", "Sincronização parada", "Muitos itens sumiram deste computador. Clique para ver.")
            : report.Conflicts.Count > 0 ? ($"conflict:{string.Join(";", report.Conflicts.Select(c => c.Id))}",
                "Sincronização: há um conflito", "O mesmo item foi alterado em dois computadores. Clique para escolher.")
            : report.Approvals.Count > 0 ? ($"approval:{string.Join(";", report.Approvals.Select(a => a.Uid))}",
                "Ações recebidas de outro computador", "Elas ficam desligadas até você aprovar. Clique para ver.")
            : null;

        if (notice is not { } n)
        {
            _notified = "";
            return;
        }
        if (n.Key == _notified) return;
        _notified = n.Key;
        _services.Host.ShowBalloon(n.Title, n.Text, () => _services.ShowSettings?.Invoke("backup"));
    }

    private void Watch(string? folder)
    {
        string? directory = folder is null ? null : Path.Combine(folder, SyncEngine.FolderName);
        if (directory == _watched && _watcher is not null) return;
        _watcher?.Dispose();
        _watcher = null;
        _watched = directory;
        if (directory is null || !Directory.Exists(directory)) return;
        try
        {
            _watcher = new FileSystemWatcher(directory, "*" + SyncEngine.Extension);
            _watcher.Changed += (_, _) => Schedule();
            _watcher.Created += (_, _) => Schedule();
            _watcher.Renamed += (_, _) => Schedule();
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            AppLog.Warn($"Watching the sync folder failed: {ex.Message}");
        }
    }

    private static void SaveSafetyCopy(BackupService backup)
    {
        try
        {
            string directory = AppPaths.SyncBackupsDirectory;
            Directory.CreateDirectory(directory);
            using (var file = File.Create(Path.Combine(directory, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}{BackupBundle.Extension}")))
                backup.Export(file);
            foreach (var old in Directory.GetFiles(directory, "*" + BackupBundle.Extension).OrderDescending().Skip(SafetyCopiesKept))
                File.Delete(old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without the copy, nothing received may touch what is here.
            throw new IOException($"não foi possível gravar a cópia de segurança antes de aplicar alterações ({ex.Message})", ex);
        }
    }

    // ----------------------------------------------------------------- choices

    public Task ResolveAsync(string conflictId, SyncChoice choice) => ActAsync(() => _engine.Resolve(conflictId, choice));

    public Task ApproveAsync(string uid) => ActAsync(() => _engine.Approve(uid));

    public Task ConfirmDeletionAsync() => ActAsync(_engine.ConfirmDeletion);

    public Task RestoreVanishedAsync() => ActAsync(_engine.RestoreVanished);

    private async Task ActAsync(Action action)
    {
        await _running.WaitAsync();
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Sync choice failed: {ex.Message}");
            Show(Report, $"Não foi possível concluir: {ex.Message}");
            return;
        }
        finally
        {
            _running.Release();
        }
        await SyncNowAsync();
    }

    // ------------------------------------------------------ where items exist

    public SyncDevice ThisDevice => _engine.ThisDevice;

    public IReadOnlyList<SyncDevice> OtherDevices => _engine.OtherDevices;

    public SyncAvailability Availability(SyncKind kind, string uid) => _engine.Availability(kind, uid);

    /// <summary>Applies the "Disponível em" of an item just saved. Returns why it could not, or null.</summary>
    public string? SetAvailability(SyncKind kind, string uid, SyncAvailability availability)
    {
        var current = _engine.Availability(kind, uid);
        if (current.OnlyHere == availability.OnlyHere && (current.Devices is null) == (availability.Devices is null)
            && (current.Devices is null || current.Devices.Order().SequenceEqual(availability.Devices!.Order()))) return null;
        try
        {
            _engine.SetAvailability(kind, uid, availability);
            Schedule();
            Changed?.Invoke();
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Changing where an item exists failed: {ex.Message}");
            return ex.Message;
        }
    }

    public IReadOnlyList<SyncElsewhere> Elsewhere() => _engine.Elsewhere();

    public Task BringHereAsync(SyncKind kind, string uid) => ActAsync(() => _engine.BringHere(kind, uid));

    // --------------------------------------------------------------- profiles

    public bool ShareProfile
    {
        get => _engine.ShareProfile;
        set
        {
            _engine.ShareProfile = value;
            Schedule();
        }
    }

    public SyncProfile? ProfileOf(string deviceId) => _engine.ProfileOf(deviceId);

    public IReadOnlyList<ProfileDifference> Differences(SyncProfile profile) => _engine.Differences(profile);

    /// <summary>
    /// Copies the chosen groups of another computer's settings here, once. What needs the program to act (the capture hotkeys)
    /// goes through the same steps as the screen. Returns what could not be done.
    /// </summary>
    /// <exception cref="IOException">The safety copy could not be written; nothing was changed.</exception>
    public IReadOnlyList<string> CopyProfile(SyncProfile profile, IReadOnlySet<string> groups)
    {
        SaveSafetyCopy(_backup);
        var problems = new List<string>();
        _services.ApplySettings(s => SyncProfiles.CopyInto(s, profile, groups));
        if (groups.Contains(SyncProfiles.CaptureGroup) && _services.CaptureHost is { } capture)
        {
            void Hotkey(string setting, CaptureKind kind)
            {
                if (SyncProfiles.TryGet<string>(profile, setting, out var text) && HotkeySpec.TryParse(text, out var spec)
                    && capture.ChangeHotkey(spec, kind) is { Success: false } refused) problems.Add(refused.Message);
            }
            var s = _services.Settings.Current;
            if (SyncProfiles.TryGet<string>(profile, nameof(AppSettings.CaptureHotkey), out var main) && main != s.CaptureHotkey)
                Hotkey(nameof(AppSettings.CaptureHotkey), CaptureKind.Normal);
            if (SyncProfiles.TryGet<string>(profile, nameof(AppSettings.CaptureQuickHotkey), out var quick) && quick != s.CaptureQuickHotkey)
                Hotkey(nameof(AppSettings.CaptureQuickHotkey), CaptureKind.Automatic);
            if (SyncProfiles.TryGet<bool>(profile, nameof(AppSettings.CaptureEnabled), out var on) && on != capture.IsEnabled)
            {
                if (!on) capture.Disable();
                else if (capture.Enable() is { Success: false } refused) problems.Add(refused.Message);
            }
        }
        if (groups.Contains(SyncProfiles.StartMenuGroup) && _engine.CopyStartMenu(profile) is { } left) problems.Add(left);
        return problems;
    }

    // ------------------------------------------------------------------ where

    public void UseFolder(string folder)
    {
        DisconnectGoogle();
        _services.ApplySettings(s => s.SyncFolder = folder);
    }

    /// <summary>Stops syncing. Nothing is deleted, neither here nor there.</summary>
    public void TurnOff()
    {
        DisconnectGoogle();
        _services.ApplySettings(s => s.SyncFolder = "");
        Show(new SyncReport(SyncOutcome.Off), "");
    }

    /// <summary>Opens the browser for the user to allow the access. Nothing is saved until <see cref="UseGoogle"/>.</summary>
    public async Task<GoogleAccount> SignInGoogleAsync(GoogleClient client, CancellationToken cancel)
    {
        var account = await new GoogleAuth(_http).SignInAsync(client, OpenBrowser, cancel);
        string email = await Task.Run(() => new GoogleDriveStorage(_http, account).ReadEmail(), cancel);
        return account with { Email = email };
    }

    /// <summary>Whether another computer has already left something in that account.</summary>
    public Task<bool> GoogleHasDataAsync(GoogleAccount account) => Task.Run(() => new GoogleDriveStorage(_http, account).List().Count > 0);

    public void UseGoogle(GoogleAccount account)
    {
        _services.ApplySettings(s => s.SyncFolder = "");
        _accounts.Set(account);
        lock (_storageGate)
        {
            _account = account;
            _drive = null;
        }
        Schedule();
    }

    /// <summary>
    /// Forgets the tokens here. They are not revoked at Google on purpose: that would disconnect every computer using the same
    /// application.
    /// </summary>
    private void DisconnectGoogle()
    {
        if (_account is not { IsConnected: true }) return;
        _accounts.Disconnect();
        lock (_storageGate)
        {
            _account = _accounts.Get();
            _drive = null;
        }
    }

    private static void OpenBrowser(Uri address)
    {
        try
        {
            Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new IOException("Não foi possível abrir o navegador.", ex);
        }
    }

    // -------------------------------------------------------------- encryption

    /// <summary>May take a moment (deriving a key is slow on purpose): call off the UI thread, then <see cref="SyncNowAsync"/>.</summary>
    public SyncPasswordResult SetPassword(string password) => _engine.SetPassword(password);

    public SyncPasswordResult RemovePassword() => _engine.RemovePassword();

    public void Dispose()
    {
        _timer.Dispose();
        _periodicTimer?.Dispose();
        _watcher?.Dispose();
        _http.Dispose();
    }
}
