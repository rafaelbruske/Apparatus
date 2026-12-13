using System.Security.Cryptography;
using Apparatus.Core;
using Apparatus.Core.Backup;

namespace Apparatus.App;

/// <summary>
/// Keeps a backup file in the sync folder up to date (the folder is synchronised by Google Drive, OneDrive, Dropbox or similar, so
/// the same file reaches the other computers). The rules (never overwrite what was not seen or cannot be read, optional
/// encryption) are <see cref="SyncFolder"/>'s; here are the timers and the notices. It never imports by itself: a newer file from
/// elsewhere only produces a notice, and the import is the user's decision.
/// </summary>
public sealed class SyncService : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StartupCheckDelay = TimeSpan.FromSeconds(20);

    private readonly AppServices _services;
    private readonly SyncFolder _sync;
    private readonly Timer _writeTimer;
    private Timer? _startupTimer;
    private SyncDecision? _notified;

    public SyncService(AppServices services, BackupService backup)
    {
        _services = services;
        _sync = new SyncFolder(backup, SyncPasswordStore.CreateDefault(AppPaths.SyncPasswordFile),
            () => services.Settings.Current.SyncFolder, AppPaths.SyncStateFile);
        _writeTimer = new Timer(_ => WriteNow(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Human-readable result of the last thing the service did (shown in the settings).</summary>
    public string Status { get; private set; } = "";

    public event Action? StatusChanged;

    public string? Folder => _services.Settings.Current.SyncFolder is { Length: > 0 } f ? f : null;

    public string? FilePath => _sync.FilePath;

    public bool EncryptionEnabled => _sync.EncryptionEnabled;

    public void Start()
    {
        _services.Snippets.Changed += (_, _) => Schedule();
        _services.Actions.Changed += (_, _) => Schedule();
        _services.StartLayout.Changed += (_, _) => Schedule();
        _services.Settings.Changed += (_, _) => Schedule();
        _startupTimer = new Timer(_ => CheckIncoming(), null, StartupCheckDelay, Timeout.InfiniteTimeSpan);
        Schedule();   // makes sure a backup exists (or is brought up to date) after starting
    }

    private void Schedule()
    {
        if (Folder is null) return;
        _writeTimer.Change(Debounce, Timeout.InfiniteTimeSpan);
    }

    // ------------------------------------------------------------- writing

    /// <summary>
    /// Writes the backup if there is something to write and the rules allow it. <paramref name="requested"/> is the "Gravar agora"
    /// button; <paramref name="replaceSkipped"/>, the user's confirmation that parts left out of an import may be replaced.
    /// Null when there is no folder or it could not be written.
    /// </summary>
    public SyncWriteResult? WriteNow(bool requested = false, bool replaceSkipped = false)
    {
        if (Folder is null) return null;
        try
        {
            var result = _sync.Write(requested, replaceSkipped);
            if (result.Written)
            {
                _notified = null;
                SetStatus($"Gravado em {DateTime.Now:HH:mm:ss}{(EncryptionEnabled ? ", criptografado" : "")}.");
            }
            else if (result.Decision == SyncDecision.UpToDate) UpToDate(result, requested);
            else HoldBack(result);
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            AppLog.Warn($"Writing the sync file failed: {ex.Message}");
            SetStatus($"Não foi possível gravar na pasta de sincronização: {ex.Message}");
            return null;
        }
    }

    /// <summary>Nothing to write. Said only when it matters: the user asked, or the folder has something to import.</summary>
    private void UpToDate(SyncWriteResult result, bool requested)
    {
        if (_sync.HasUnseenChanges() && result.File.Manifest is { } m)
            SetStatus($"Nada novo daqui para gravar. Há alterações de {m.Machine} na pasta para importar.");
        else if (requested) SetStatus("Nada a gravar: o arquivo da pasta já está em dia com este computador.");
    }

    private void HoldBack(SyncWriteResult result)
    {
        switch (result.Decision)
        {
            case SyncDecision.HoldBackConflict:
                string machine = result.File.Manifest!.Machine;
                SetStatus($"Não gravei: a pasta tem alterações mais novas feitas em {machine}. Importe-as primeiro.");
                Notify(result.Decision, "Sincronização em espera",
                    $"Há alterações mais novas de {machine} na pasta de sincronização. Importe-as em Configurações → Backup antes de continuar.");
                break;
            case SyncDecision.HoldBackSkipped:
                SetStatus("Não gravei: você alterou aqui algo que não importou da pasta. Importe, ou use “Gravar agora” para substituir.");
                Notify(result.Decision, "Sincronização em espera",
                    "Você alterou algo que não importou da pasta de sincronização. Veja em Configurações → Backup.");
                break;
            case SyncDecision.HoldBackPassword:
                SetStatus("Não gravei: falta a senha da pasta de sincronização neste computador.");
                Notify(result.Decision, "A sincronização precisa da senha",
                    "O arquivo da pasta é criptografado. Digite a senha em Configurações → Backup.");
                break;
            case SyncDecision.HoldBackUnreadable:
                // Often just the cloud program still bringing the file: the status is enough, and it is tried again at the next change.
                SetStatus($"Não gravei: o arquivo que está na pasta não pôde ser lido ({result.File.Problem}) e não será substituído.");
                break;
        }
    }

    private void Notify(SyncDecision reason, string title, string message)
    {
        if (_notified == reason) return;
        _notified = reason;
        _services.Host.ShowBalloon(title, message);
    }

    // ------------------------------------------------------------- reading

    /// <summary>What is in the sync folder. May take a moment when the file is encrypted: call it off the UI thread.</summary>
    public FolderFile PeekFolderFile() => _sync.Peek();

    public bool HasUnseenChanges() => _sync.HasUnseenChanges();

    private void CheckIncoming()
    {
        try
        {
            if (Folder is null) return;
            var file = _sync.Peek();
            if (file.State is FolderFileState.NeedsPassword or FolderFileState.WrongPassword)
            {
                HoldBack(new SyncWriteResult(false, SyncDecision.HoldBackPassword, file));
                return;
            }
            if (!_sync.HasUnseenChanges() || file.Manifest is not { } m) return;
            _services.Host.ShowBalloon("Há uma versão mais nova na pasta de sincronização",
                $"Feita em {m.Machine}, {m.CreatedUtc.ToLocalTime():dd/MM HH:mm}. Para usá-la: Configurações → Backup → Importar da pasta.");
            SetStatus($"Há alterações mais novas de {m.Machine} na pasta (ainda não importadas).");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Checking the sync folder failed: {ex.Message}");
        }
    }

    /// <summary>Imports the parts of the folder's file that the user chose. Marks that file as seen.</summary>
    public BackupImportResult? ImportFromFolder(BackupParts parts)
    {
        var result = _sync.Import(parts);
        if (result is null) return null;
        _notified = null;
        SetStatus($"Importado da pasta em {DateTime.Now:HH:mm:ss}.");
        return result;
    }

    // ---------------------------------------------------------- encryption

    public SyncPasswordResult SetPassword(string password) => Changed(_sync.SetPassword(password));

    public SyncPasswordResult RemovePassword() => Changed(_sync.RemovePassword());

    private SyncPasswordResult Changed(SyncPasswordResult result)
    {
        if (!result.Accepted) return result;
        _notified = null;
        SetStatus(result.Message);
        Schedule();
        return result;
    }

    private void SetStatus(string text)
    {
        Status = text;
        AppLog.Info("Sync: " + text);
        StatusChanged?.Invoke();
    }

    public void Dispose()
    {
        _writeTimer.Dispose();
        _startupTimer?.Dispose();
    }
}
