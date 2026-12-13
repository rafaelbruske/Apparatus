using System.Security.Cryptography;
using Apparatus.Core;
using Apparatus.Core.Backup;
using Apparatus.Core.Sync;
using Microsoft.UI.Dispatching;

namespace Apparatus.App;

/// <summary>
/// Sync between computers through the sync folder (carried by Google Drive, OneDrive, Dropbox or similar). The rules of the
/// merge are <see cref="SyncEngine"/>'s; here are the timers, the folder watcher, the safety copies and the notices.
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
    private readonly SyncEngine _engine;
    private readonly DispatcherQueue _ui;
    private readonly SemaphoreSlim _running = new(1, 1);
    private readonly Timer _timer;
    private Timer? _periodicTimer;
    private FileSystemWatcher? _watcher;
    private string? _watched;
    private string _notified = "";

    public SyncService(AppServices services, BackupService backup)
    {
        _services = services;
        _ui = DispatcherQueue.GetForCurrentThread();
        var local = new SyncLocalData(services.Settings, services.Snippets, services.Actions, services.StartLayout);
        _engine = new SyncEngine(local, SyncPasswordStore.CreateDefault(AppPaths.SyncPasswordFile),
            () => services.Settings.Current.SyncFolder, AppPaths.SyncStateFile, () => SaveSafetyCopy(backup));
        _timer = new Timer(_ => _ui.TryEnqueue(() => _ = SyncNowAsync()), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Human-readable result of the last thing the service did (shown in the settings).</summary>
    public string Status { get; private set; } = "";

    /// <summary>What the last run found: conflicts, actions to approve, notices.</summary>
    public SyncReport Report { get; private set; } = new(SyncOutcome.Off);

    /// <summary>Raised on the UI thread when <see cref="Status"/> or <see cref="Report"/> change.</summary>
    public event Action? Changed;

    public string? Folder => _services.Settings.Current.SyncFolder is { Length: > 0 } f ? f : null;

    public bool EncryptionEnabled => _engine.EncryptionEnabled;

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
        if (Folder is null) return;
        _timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    // ----------------------------------------------------------------- running

    /// <summary>
    /// Reads the folder, merges and writes this computer's file. Call on the UI thread.
    /// <paramref name="join"/>: the user agreed to combine this computer's data with the folder's.
    /// </summary>
    public async Task SyncNowAsync(bool join = false)
    {
        await _running.WaitAsync();
        try
        {
            Watch(Folder);
            if (Folder is null)
            {
                Show(new SyncReport(SyncOutcome.Off), "");
                return;
            }
            var snapshot = await Task.Run(_engine.Read);
            var report = _engine.Run(snapshot, join);
            bool wrote = await Task.Run(_engine.Publish);
            Watch(Folder);   // the first write creates the directory
            Show(report, Describe(report, wrote));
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
        SyncOutcome.NeedsJoin => $"A pasta tem dados de {string.Join(", ", report.Devices)}. Combine para começar.",
        SyncOutcome.NeedsPassword => "Parada: falta a senha da pasta de sincronização neste computador.",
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
            report.Outcome == SyncOutcome.NeedsJoin ? ("join", "Sincronização", "A pasta tem dados de outro computador. Clique para combinar.")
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

    // -------------------------------------------------------------- encryption

    /// <summary>May take a moment (deriving a key is slow on purpose): call off the UI thread, then <see cref="SyncNowAsync"/>.</summary>
    public SyncPasswordResult SetPassword(string password) => _engine.SetPassword(password);

    public SyncPasswordResult RemovePassword() => _engine.RemovePassword();

    public void Dispose()
    {
        _timer.Dispose();
        _periodicTimer?.Dispose();
        _watcher?.Dispose();
    }
}
