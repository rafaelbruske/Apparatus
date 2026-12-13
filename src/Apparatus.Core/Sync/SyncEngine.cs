using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Apparatus.Core.Backup;

namespace Apparatus.Core.Sync;

public enum SyncChoice
{
    KeepMine,
    KeepTheirs,
    KeepBoth,
}

/// <summary>What was in the folder at one moment, already read and opened.</summary>
public sealed class SyncSnapshot
{
    internal string Folder = "";
    internal readonly List<SyncDeviceFile> Others = new();
    /// <summary>Encrypted files this computer cannot open.</summary>
    internal int Locked;
    /// <summary>Clear files ignored because encryption is on here.</summary>
    internal int Unprotected;
    internal int Unreadable;
    internal int Newer;
    internal bool PasswordUnreadable;
    internal bool OldFormatFile;
}

/// <summary>
/// Sync through a folder that a cloud program already carries between computers. Each computer writes only its own file
/// (<c>ApparatusSync/&lt;device&gt;.apsync</c>) with everything it knows, and reads the others'. Nothing is lost by computers
/// writing at once, and dates are never used to decide.
/// </summary>
/// <remarks>
/// Thread-safe. <see cref="Read"/> and <see cref="Publish"/> touch files and derive keys, so they belong off the UI thread;
/// <see cref="Run"/> and the choices change the local data, whose listeners expect the UI thread.
/// </remarks>
public sealed class SyncEngine
{
    public const string FolderName = "ApparatusSync";
    public const string Extension = ".apsync";

    /// <summary>The single file of the previous format: no longer written.</summary>
    public const string OldFileName = "Apparatus.apparatus";

    private static readonly JsonSerializerOptions FileJson = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly SyncLocalData _local;
    private readonly SyncPasswordStore _password;
    private readonly Func<string?> _folder;
    private readonly string _stateFile;
    private readonly string _machine;
    private readonly int _iterations;
    private readonly Action? _beforeChange;
    private readonly SyncState _state;
    private readonly SyncMerge _merge;
    private readonly object _gate = new();
    private readonly object _writing = new();
    private readonly Dictionary<string, byte[]> _opened = new();
    private (string Password, BackupCipher Cipher)? _cipher;
    private SyncSnapshot _last = new();
    private bool _mayPublish;
    private bool _deletionConfirmed;

    /// <param name="beforeChange">Called before received changes alter or delete local data: the moment for a safety copy.</param>
    public SyncEngine(SyncLocalData local, SyncPasswordStore password, Func<string?> folder, string stateFile,
        Action? beforeChange = null, string? machineName = null, int iterations = BackupCipher.DefaultIterations)
    {
        _local = local;
        _password = password;
        _folder = folder;
        _stateFile = stateFile;
        _beforeChange = beforeChange;
        _machine = machineName ?? Environment.MachineName;
        _iterations = iterations;
        _state = SyncState.Load(stateFile, _machine);
        _merge = new SyncMerge(local, _state, _machine);
    }

    public bool EncryptionEnabled => _password.IsEnabled;

    /// <summary>Read, merge and publish in one go.</summary>
    public SyncReport Sync(bool join = false)
    {
        var report = Run(Read(), join);
        Publish();
        return report;
    }

    // ----------------------------------------------------------------- reading

    public SyncSnapshot Read()
    {
        var snapshot = new SyncSnapshot { Folder = _folder() ?? "" };
        if (snapshot.Folder.Length == 0) return snapshot;
        BackupCipher? cipher;
        string own;
        lock (_gate)
        {
            cipher = Cipher();
            own = _state.DeviceId;
        }
        snapshot.PasswordUnreadable = _password.IsEnabled && cipher is null;
        snapshot.OldFormatFile = File.Exists(Path.Combine(snapshot.Folder, OldFileName));

        foreach (var (name, path) in DeviceFiles(snapshot.Folder))
        {
            if (name == own) continue;
            try
            {
                byte[] data = ReadShared(path);
                if (BackupCipher.IsEncrypted(data))
                {
                    if (cipher is null || Open(cipher, data) is not { } plain)
                    {
                        snapshot.Locked++;
                        continue;
                    }
                    data = plain;
                }
                else if (_password.IsEnabled)
                {
                    snapshot.Unprotected++;   // anyone with access to the folder could have written it
                    continue;
                }

                var file = JsonSerializer.Deserialize<SyncDeviceFile>(data, FileJson);
                if (file is null || file.DeviceId.Length == 0) snapshot.Unreadable++;
                else if (file.Format > SyncDeviceFile.CurrentFormat) snapshot.Newer++;
                else if (file.DeviceId != own) snapshot.Others.Add(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or BackupFormatException)
            {
                AppLog.Warn($"A sync file could not be read: {ex.Message}");
                snapshot.Unreadable++;
            }
        }
        return snapshot;
    }

    private static IEnumerable<(string Name, string Path)> DeviceFiles(string folder)
    {
        var directory = Path.Combine(folder, FolderName);
        if (!Directory.Exists(directory)) return Array.Empty<(string, string)>();
        return Directory.GetFiles(directory, "*" + Extension).Select(p => (Path.GetFileNameWithoutExtension(p), p)).ToList();
    }

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>The clear bytes, or null when the password does not open the file. Kept, because deriving a key is slow on purpose.</summary>
    private byte[]? Open(BackupCipher cipher, byte[] data)
    {
        string key = Convert.ToHexString(SHA256.HashData(data));
        lock (_opened)
        {
            if (_opened.TryGetValue(key, out var known)) return known;
        }
        try
        {
            var plain = cipher.Decrypt(data);
            lock (_opened) _opened[key] = plain;
            return plain;
        }
        catch (BackupPasswordException) { return null; }
    }

    // ----------------------------------------------------------------- merging

    /// <summary>Takes in the snapshot: notes what changed here, applies what came from others.</summary>
    /// <param name="join">The user agreed to combine this computer's data with the folder's.</param>
    public SyncReport Run(SyncSnapshot snapshot, bool join = false)
    {
        lock (_gate)
        {
            _last = snapshot;
            _mayPublish = false;
            if (snapshot.Folder.Length == 0 || snapshot.Folder != _folder()) return new(SyncOutcome.Off);
            if (!_state.Folder.Equals(snapshot.Folder, StringComparison.OrdinalIgnoreCase))
            {
                _state.Folder = snapshot.Folder;
                _state.Joined = false;
                _state.Published = "";
            }
            if (snapshot.PasswordUnreadable || (!_password.IsEnabled && snapshot.Locked > 0)) return Report(SyncOutcome.NeedsPassword);
            if (!_state.Joined && !join && snapshot.Others.Count + snapshot.Locked > 0)
                return Report(snapshot.Others.Count == 0 ? SyncOutcome.NeedsPassword : SyncOutcome.NeedsJoin);
            _state.Joined = true;

            if (HeldDeletion() is { } held) return held;
            _deletionConfirmed = false;

            int changes = _merge.Scan();
            _merge.Merge(snapshot.Others);
            int received = Apply(retry: changes > 0);
            _mayPublish = true;
            return Report(SyncOutcome.Synced) with { Received = received };
        }
    }

    /// <summary>The report that stops everything while many items are missing here and nobody said what to do; null otherwise.</summary>
    private SyncReport? HeldDeletion()
    {
        var vanished = _merge.Vanished(_local.Export());
        return !_deletionConfirmed && _merge.IsMassDeletion(vanished)
            ? Report(SyncOutcome.MassDeletion) with { Vanished = vanished.Count }
            : null;
    }

    private int Apply(bool retry, ISet<string>? trusted = null)
    {
        if (_merge.WouldChangeSomething) _beforeChange?.Invoke();
        int received = _merge.ApplyPending(retry, trusted);
        _state.Save(_stateFile);
        return received;
    }

    private SyncReport Report(SyncOutcome outcome)
    {
        var notices = new List<string>();
        if (_last.Locked > 0 && _password.IsEnabled)
            notices.Add($"{_last.Locked} computador(es) usam outra senha. Digite a mesma senha em todos.");
        if (_last.Unprotected > 0)
            notices.Add($"{_last.Unprotected} arquivo(s) sem criptografia foram ignorados. Digite a senha nesse(s) computador(es).");
        if (_last.Unreadable > 0) notices.Add($"{_last.Unreadable} arquivo(s) da pasta ainda não puderam ser lidos.");
        if (_last.Newer > 0) notices.Add("Há um computador com uma versão mais nova do Apparatus. Atualize este.");
        if (_last.OldFormatFile && _last.Others.Count == 0)
            notices.Add($"A pasta tem um arquivo do formato antigo ({OldFileName}), que não é mais atualizado. Para trazer o que está nele, use “Importar backup…”.");
        notices.AddRange(_state.Records.Values.Select(r => r.Note).OfType<string>().Distinct());

        var approvals = _state.Records.Values
            .Where(r => r.Kind == SyncKind.Action && !r.Deleted && r.Held.ContainsKey("enabled"))
            .Select(r => (Record: r, Action: _local.Action(r.Uid)))
            .Where(p => p.Action is { Enabled: false })
            .Select(p => new SyncApproval(p.Record.Uid, p.Action!.Id, p.Action.Name, p.Record.ChangedBy, SyncLocalData.Steps(p.Action.Steps)))
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new SyncReport(outcome)
        {
            Conflicts = _state.Conflicts.Select(Info).ToList(),
            Approvals = approvals,
            Notices = notices,
            Devices = _last.Others.Select(f => f.DeviceName).ToList(),
        };
    }

    private SyncConflictInfo Info(SyncConflict c)
    {
        var record = _state.Records[(c.Kind, c.Uid)];
        var payload = SyncPayload.Parse(record.Payload ?? c.Payload);
        string title = c.Kind switch
        {
            SyncKind.Setting => $"Ajuste “{c.Uid}”",
            SyncKind.StartMenu => "Menu Iniciar",
            SyncKind.Snippet => $"Snippet “{SyncPayload.Text(payload, "name")}”",
            _ => $"Ação “{SyncPayload.Text(payload, "name")}”",
        };
        return new SyncConflictInfo(SyncMerge.Id(c), c.Kind, title, c.DeviceName, record.Deleted, c.Deleted,
            SyncLocalData.Describe(c.Kind, record.Payload), SyncLocalData.Describe(c.Kind, c.Payload),
            c.Kind is SyncKind.Snippet or SyncKind.Action && !record.Deleted && !c.Deleted);
    }

    // ----------------------------------------------------------------- choices

    public SyncReport Resolve(string conflictId, SyncChoice choice)
    {
        lock (_gate)
        {
            if (HeldDeletion() is { } held) return held;
            _merge.Scan();
            if (_state.Conflicts.FirstOrDefault(c => SyncMerge.Id(c) == conflictId) is not { } conflict) return Report(SyncOutcome.Synced);
            if (choice == SyncChoice.KeepMine) _merge.KeepMine(conflict);
            else if (choice == SyncChoice.KeepTheirs) _merge.KeepTheirs(conflict);
            else _merge.KeepBoth(conflict);
            int received = Apply(retry: true);
            return Report(SyncOutcome.Synced) with { Received = received };
        }
    }

    /// <summary>Switches on an action received from another computer.</summary>
    public SyncReport Approve(string uid)
    {
        lock (_gate)
        {
            if (_local.Action(uid) is { } action) _local.Enable(action.Id);
            if (HeldDeletion() is { } held) return held;
            _merge.Scan();
            _state.Save(_stateFile);
            return Report(SyncOutcome.Synced);
        }
    }

    /// <summary>The items that vanished were deleted on purpose: the next run deletes them everywhere.</summary>
    public void ConfirmDeletion()
    {
        lock (_gate) _deletionConfirmed = true;
    }

    /// <summary>The items that vanished were lost: brings them back from what the sync remembers.</summary>
    public void RestoreVanished()
    {
        lock (_gate)
        {
            var vanished = _merge.Vanished(_local.Export());
            foreach (var record in vanished)
            {
                record.Applied = null;
                record.Pending = true;
            }
            Apply(retry: false, vanished.Select(r => r.Uid).ToHashSet());
        }
    }

    // ----------------------------------------------------------------- writing

    /// <summary>Writes this computer's file, when there is something new to say. Returns whether it did.</summary>
    /// <exception cref="IOException">The folder cannot be written (also <see cref="UnauthorizedAccessException"/>).</exception>
    public bool Publish()
    {
        lock (_writing)
        {
            byte[] json;
            BackupCipher? cipher;
            string path, hash;
            lock (_gate)
            {
                if (!_mayPublish || _state.Folder != _folder()) return false;
                cipher = Cipher();
                if (_password.IsEnabled && cipher is null) return false;   // never in clear text by accident
                (json, path) = OwnFile();
                hash = Hash(json, cipher);
                if (hash == _state.Published && File.Exists(path)) return false;
            }
            Write(path, json, cipher);
            lock (_gate)
            {
                _state.Published = hash;
                _state.Save(_stateFile);
            }
            return true;
        }
    }

    private (byte[] Json, string Path) OwnFile()
    {
        var file = new SyncDeviceFile
        {
            DeviceId = _state.DeviceId,
            DeviceName = _machine,
            Aliases = new(_state.Aliases.OrderBy(a => a.Key, StringComparer.Ordinal)),
            Items = _state.Records.Values
                .Where(r => r.Version.Count > 0)
                .OrderBy(r => r.Kind).ThenBy(r => r.Uid, StringComparer.Ordinal)
                .Select(r => new SyncEntry
                {
                    Kind = r.Kind, Uid = r.Uid, Deleted = r.Deleted, Payload = r.Payload, ChangedBy = r.ChangedBy,
                    Version = new(r.Version.OrderBy(v => v.Key, StringComparer.Ordinal)),
                })
                .ToList(),
        };
        return (JsonSerializer.SerializeToUtf8Bytes(file, FileJson), Path.Combine(_state.Folder, FolderName, _state.DeviceId + Extension));
    }

    private static string Hash(byte[] json, BackupCipher? cipher) => Convert.ToHexString(SHA256.HashData(json)) + (cipher is null ? "" : "+");

    private static void Write(string path, byte[] json, BackupCipher? cipher)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, cipher is null ? json : cipher.Encrypt(json));
        File.Move(temp, path, overwrite: true);
    }

    // -------------------------------------------------------------- encryption

    /// <summary>Turns encryption on, changes the password, or gives this computer the password the others use.</summary>
    public SyncPasswordResult SetPassword(string password)
    {
        if (password.Length < BackupCipher.MinPasswordLength)
            return new(false, $"A senha precisa ter ao menos {BackupCipher.MinPasswordLength} caracteres.");

        lock (_writing)
        lock (_gate)
        {
            var cipher = new BackupCipher(password, _iterations);
            var others = EncryptedFiles();
            bool opensOthers = others.Any(data => Open(cipher, data) is not null);
            if (others.Count > 0 && !opensOthers && !(Cipher() is { } current && others.Any(data => Open(current, data) is not null)))
                return new(false, "Essa senha não abre os arquivos da pasta. Use a mesma senha dos outros computadores.");

            // The file first, the saved password after: if the folder cannot be written, nothing changes.
            RewriteOwnFile(cipher);
            _password.Set(password);
            _cipher = null;
            return new(true, opensOthers ? "Senha aceita: ela abre os arquivos da pasta."
                : "Senha guardada. Digite a mesma senha nos outros computadores.");
        }
    }

    /// <summary>Turns encryption off on this computer.</summary>
    public SyncPasswordResult RemovePassword()
    {
        lock (_writing)
        lock (_gate)
        {
            if (!_password.IsEnabled) return new(true, "A criptografia já está desligada.");
            RewriteOwnFile(null);
            _password.Clear();
            _cipher = null;
            return new(true, "Criptografia desligada neste computador. Desligue nos outros também: os que têm senha passam a ignorar o arquivo dele.");
        }
    }

    private List<byte[]> EncryptedFiles()
    {
        var files = new List<byte[]>();
        if (_folder() is not { Length: > 0 } folder) return files;
        foreach (var (name, path) in DeviceFiles(folder))
        {
            if (name == _state.DeviceId) continue;
            try
            {
                var data = ReadShared(path);
                if (BackupCipher.IsEncrypted(data)) files.Add(data);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn($"A sync file could not be read: {ex.Message}");
            }
        }
        return files;
    }

    private void RewriteOwnFile(BackupCipher? cipher)
    {
        if (_folder() is not { Length: > 0 } folder || !_state.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase) || !_state.Joined) return;
        var (json, path) = OwnFile();
        Write(path, json, cipher);
        _state.Published = Hash(json, cipher);
        _state.Save(_stateFile);
    }

    private BackupCipher? Cipher()
    {
        if (_password.Get() is not { } password) return null;
        if (_cipher is not { } kept || kept.Password != password) _cipher = (password, new BackupCipher(password, _iterations));
        return _cipher.Value.Cipher;
    }
}

/// <summary>Whether a password change was accepted, and what to tell the user.</summary>
public sealed record SyncPasswordResult(bool Accepted, string Message);
