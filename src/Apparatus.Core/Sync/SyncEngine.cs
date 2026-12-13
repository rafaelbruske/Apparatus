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
    internal string Storage = "";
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
/// Sync through a shared storage (<see cref="ISyncStorage"/>): a folder that a cloud program already carries between computers,
/// or a cloud service. Each computer writes only its own file with everything it knows, and reads the others'. Nothing is lost
/// by computers writing at once, and dates are never used to decide.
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
    private readonly Func<ISyncStorage?> _storage;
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

    /// <param name="storage">Where the files are now; null while sync is off.</param>
    /// <param name="beforeChange">Called before received changes alter or delete local data: the moment for a safety copy.</param>
    public SyncEngine(SyncLocalData local, SyncPasswordStore password, Func<ISyncStorage?> storage, string stateFile,
        Action? beforeChange = null, string? machineName = null, int iterations = BackupCipher.DefaultIterations)
    {
        _local = local;
        _password = password;
        _storage = storage;
        _stateFile = stateFile;
        _beforeChange = beforeChange;
        _machine = machineName ?? Environment.MachineName;
        _iterations = iterations;
        _state = SyncState.Load(stateFile, _machine);
        _merge = new SyncMerge(local, _state, _machine);
    }

    /// <summary>Sync through a folder.</summary>
    public SyncEngine(SyncLocalData local, SyncPasswordStore password, Func<string?> folder, string stateFile,
        Action? beforeChange = null, string? machineName = null, int iterations = BackupCipher.DefaultIterations)
        : this(local, password, () => folder() is { Length: > 0 } f ? new FolderSyncStorage(f) : null, stateFile,
            beforeChange, machineName, iterations)
    {
    }

    private string StorageId() => _storage()?.Id ?? "";

    public bool EncryptionEnabled => _password.IsEnabled;

    /// <summary>Read, merge and publish in one go.</summary>
    public SyncReport Sync(bool join = false, bool shareLocal = true)
    {
        var report = Run(Read(), join, shareLocal);
        Publish();
        return report;
    }

    // ----------------------------------------------------------------- reading

    public SyncSnapshot Read()
    {
        var storage = _storage();
        var snapshot = new SyncSnapshot { Storage = storage?.Id ?? "" };
        if (storage is null) return snapshot;
        BackupCipher? cipher;
        string own;
        lock (_gate)
        {
            cipher = Cipher();
            own = _state.DeviceId;
        }
        snapshot.PasswordUnreadable = _password.IsEnabled && cipher is null;

        var files = storage.List();
        snapshot.OldFormatFile = storage.HasOldFile;
        foreach (var stored in files)
        {
            if (stored.DeviceId == own) continue;
            try
            {
                byte[] data = storage.Read(stored);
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
                    snapshot.Unprotected++;   // anyone with access to the storage could have written it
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
    /// <param name="shareLocal">When joining: false keeps to this computer what only it has.</param>
    public SyncReport Run(SyncSnapshot snapshot, bool join = false, bool shareLocal = true)
    {
        lock (_gate)
        {
            _last = snapshot;
            _mayPublish = false;
            if (snapshot.Storage.Length == 0 || snapshot.Storage != StorageId()) return new(SyncOutcome.Off);
            if (!_state.Folder.Equals(snapshot.Storage, StringComparison.OrdinalIgnoreCase))
            {
                _state.Folder = snapshot.Storage;
                _state.Joined = false;
                _state.Published = "";
            }
            if (snapshot.PasswordUnreadable || (!_password.IsEnabled && snapshot.Locked > 0)) return Report(SyncOutcome.NeedsPassword);
            foreach (var other in snapshot.Others) _state.Devices[other.DeviceId] = other.DeviceName;
            // With the memory lost, what was private is unknown: even an empty storage is joined only when the user says so.
            if (!_state.Joined && !join && (_state.Lost || snapshot.Others.Count + snapshot.Locked > 0))
                return Report(snapshot.Others.Count == 0 && snapshot.Locked > 0 ? SyncOutcome.NeedsPassword : SyncOutcome.NeedsJoin);
            // Files that are there but cannot be read yet must not pass for an empty storage, which would be joined without asking.
            if (!_state.Joined && !join && snapshot.Unreadable + snapshot.Newer > 0) return Report(SyncOutcome.Failed);
            bool joining = !_state.Joined;
            _state.Joined = true;
            _state.Lost = false;

            if (HeldDeletion() is { } held) return held;
            _deletionConfirmed = false;

            int changes = _merge.Scan();
            _merge.Merge(snapshot.Others, sharing: !joining || shareLocal);
            if (joining && !shareLocal) _merge.KeepPrivate(snapshot.Others);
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
        if (_last.Unreadable > 0) notices.Add($"{_last.Unreadable} arquivo(s) da sincronização ainda não puderam ser lidos.");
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
            Profiles = _last.Others.Where(f => f.Profile is not null).Select(f => new SyncDevice(f.DeviceId, f.DeviceName))
                .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
        };
    }

    private SyncConflictInfo Info(SyncConflict c)
    {
        var record = _state.Records[(c.Kind, c.Uid)];
        var payload = SyncPayload.Parse(record.Payload ?? c.Payload);
        string name = SyncPayload.Text(payload, "name");
        string title = c.Kind == SyncKind.Snippet ? $"Snippet “{name}”" : $"Ação “{name}”";
        // Where it exists is only worth saying when that is part of the disagreement.
        bool differ = !SyncPayload.SameDevices(record.Devices, c.Devices);
        string Where(SyncEntry e) => differ && !e.Deleted ? $" · disponível em: {Names(e.Devices)}" : "";
        return new SyncConflictInfo(SyncMerge.Id(c), c.Kind, title, c.DeviceName, record.Deleted, c.Deleted,
            SyncLocalData.Describe(c.Kind, record.Payload) + Where(record), SyncLocalData.Describe(c.Kind, c.Payload) + Where(c),
            !record.Deleted && !c.Deleted);
    }

    private string Names(IReadOnlyList<string>? devices) => devices is null
        ? "todos os computadores"
        : string.Join(", ", devices.Select(d => d == _state.DeviceId ? _machine : _state.Devices.GetValueOrDefault(d, "outro computador")));

    // ------------------------------------------------------ where items exist

    /// <summary>This computer, as the others know it.</summary>
    public SyncDevice ThisDevice
    {
        get { lock (_gate) return new(_state.DeviceId, _machine); }
    }

    /// <summary>The other computers seen so far.</summary>
    public IReadOnlyList<SyncDevice> OtherDevices
    {
        get
        {
            lock (_gate)
            {
                return _state.Devices.Where(d => d.Key != _state.DeviceId).Select(d => new SyncDevice(d.Key, d.Value))
                    .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }
    }

    public SyncAvailability Availability(SyncKind kind, string uid)
    {
        lock (_gate) return _merge.Availability(kind, uid);
    }

    /// <summary>Says on which computers an item exists, and applies here what follows from it.</summary>
    public void SetAvailability(SyncKind kind, string uid, SyncAvailability availability)
    {
        lock (_gate)
        {
            _merge.SetAvailability(kind, uid, availability);
            Apply(retry: false);
        }
    }

    /// <summary>Shared items this computer does not have because they are for others.</summary>
    public IReadOnlyList<SyncElsewhere> Elsewhere()
    {
        lock (_gate)
        {
            return _state.Records.Values
                .Where(r => !r.Deleted && !r.OnlyHere && !_merge.IsForHere(r) && r.Payload is not null)
                .Select(r => new SyncElsewhere(r.Kind, r.Uid, SyncPayload.Text(SyncPayload.Parse(r.Payload), "name"),
                    r.Devices!.Select(d => _state.Devices.GetValueOrDefault(d, "outro computador")).ToList()))
                .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
    }

    /// <summary>Adds this computer to the ones an item is for.</summary>
    public void BringHere(SyncKind kind, string uid)
    {
        lock (_gate)
        {
            var availability = _merge.Availability(kind, uid);
            if (availability.Devices is { } devices) SetAvailability(kind, uid, SyncAvailability.On(devices.Append(_state.DeviceId)));
        }
    }

    // --------------------------------------------------------------- profiles

    /// <summary>Whether this computer's settings and Start menu are offered to the others.</summary>
    public bool ShareProfile
    {
        get { lock (_gate) return _state.ShareProfile; }
        set
        {
            lock (_gate)
            {
                _state.ShareProfile = value;
                _state.Save(_stateFile);
            }
        }
    }

    /// <summary>What another computer offered the last time the storage was read; null when it offers nothing.</summary>
    public SyncProfile? ProfileOf(string deviceId)
    {
        lock (_gate) return _last.Others.FirstOrDefault(f => f.DeviceId == deviceId)?.Profile;
    }

    /// <summary>What copying the profile would change here.</summary>
    public IReadOnlyList<ProfileDifference> Differences(SyncProfile profile)
    {
        lock (_gate) return _local.Differences(profile);
    }

    /// <summary>Replaces this computer's Start menu with the profile's; returns what had to be left out, or null.</summary>
    public string? CopyStartMenu(SyncProfile profile)
    {
        lock (_gate) return profile.StartMenu is { } menu ? _local.ApplyStartMenu(menu) : null;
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
            var storage = _storage();
            byte[] json;
            BackupCipher? cipher;
            string device, hash;
            lock (_gate)
            {
                if (storage is null || !_mayPublish || _state.Folder != storage.Id) return false;
                cipher = Cipher();
                if (_password.IsEnabled && cipher is null) return false;   // never in clear text by accident
                (json, device) = OwnFile();
                hash = Hash(json, cipher);
                if (hash == _state.Published && storage.Contains(device)) return false;
            }
            storage.Write(device, cipher is null ? json : cipher.Encrypt(json));
            lock (_gate)
            {
                _state.Published = hash;
                _state.Save(_stateFile);
            }
            return true;
        }
    }

    private (byte[] Json, string Device) OwnFile()
    {
        var privateActions = _state.Records.Values.Where(r => r.Kind == SyncKind.Action && r.OnlyHere).Select(r => r.Uid).ToHashSet();
        var file = new SyncDeviceFile
        {
            DeviceId = _state.DeviceId,
            DeviceName = _machine,
            Aliases = new(_state.Aliases.OrderBy(a => a.Key, StringComparer.Ordinal)),
            Profile = _state.ShareProfile ? _local.Profile(privateActions) : null,
            Items = _state.Records.Values
                .Where(r => r.Version.Count > 0)
                .OrderBy(r => r.Kind).ThenBy(r => r.Uid, StringComparer.Ordinal)
                .Select(r => new SyncEntry
                {
                    // A private item that was shared before is only said to be gone; its content never leaves again.
                    Kind = r.Kind, Uid = r.Uid, ChangedBy = r.ChangedBy,
                    Deleted = r.Deleted || r.OnlyHere,
                    Payload = r.Deleted || r.OnlyHere ? null : r.Payload,
                    Devices = r.Devices?.ToList(),
                    Version = new(r.Version.OrderBy(v => v.Key, StringComparer.Ordinal)),
                })
                .ToList(),
        };
        return (JsonSerializer.SerializeToUtf8Bytes(file, FileJson), _state.DeviceId);
    }

    private static string Hash(byte[] json, BackupCipher? cipher) => Convert.ToHexString(SHA256.HashData(json)) + (cipher is null ? "" : "+");

    // -------------------------------------------------------------- encryption

    /// <summary>Turns encryption on, changes the password, or gives this computer the password the others use.</summary>
    public SyncPasswordResult SetPassword(string password)
    {
        if (password.Length < BackupCipher.MinPasswordLength)
            return new(false, $"A senha precisa ter ao menos {BackupCipher.MinPasswordLength} caracteres.");

        lock (_writing)
        {
            var cipher = new BackupCipher(password, _iterations);
            var others = EncryptedFiles();
            BackupCipher? current;
            lock (_gate) current = Cipher();
            bool opensOthers = others.Any(data => Open(cipher, data) is not null);
            if (others.Count > 0 && !opensOthers && !(current is not null && others.Any(data => Open(current, data) is not null)))
                return new(false, "Essa senha não abre os arquivos da sincronização. Use a mesma senha dos outros computadores.");

            // The file first, the saved password after: if the storage cannot be written, nothing changes.
            RewriteOwnFile(cipher);
            lock (_gate)
            {
                _password.Set(password);
                _cipher = null;
            }
            return new(true, opensOthers ? "Senha aceita: ela abre os arquivos da sincronização."
                : "Senha guardada. Digite a mesma senha nos outros computadores.");
        }
    }

    /// <summary>Turns encryption off on this computer.</summary>
    public SyncPasswordResult RemovePassword()
    {
        lock (_writing)
        {
            if (!_password.IsEnabled) return new(true, "A criptografia já está desligada.");
            RewriteOwnFile(null);
            lock (_gate)
            {
                _password.Clear();
                _cipher = null;
            }
            return new(true, "Criptografia desligada neste computador. Desligue nos outros também: os que têm senha passam a ignorar o arquivo dele.");
        }
    }

    private List<byte[]> EncryptedFiles()
    {
        var files = new List<byte[]>();
        if (_storage() is not { } storage) return files;
        string own;
        lock (_gate) own = _state.DeviceId;
        foreach (var stored in storage.List())
        {
            if (stored.DeviceId == own) continue;
            try
            {
                var data = storage.Read(stored);
                if (BackupCipher.IsEncrypted(data)) files.Add(data);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn($"A sync file could not be read: {ex.Message}");
            }
        }
        return files;
    }

    /// <summary>Rewrites this computer's file with another protection. The caller holds <c>_writing</c>.</summary>
    private void RewriteOwnFile(BackupCipher? cipher)
    {
        if (_storage() is not { } storage) return;
        byte[] json;
        string device;
        lock (_gate)
        {
            if (!_state.Folder.Equals(storage.Id, StringComparison.OrdinalIgnoreCase) || !_state.Joined) return;
            (json, device) = OwnFile();
        }
        storage.Write(device, cipher is null ? json : cipher.Encrypt(json));
        lock (_gate)
        {
            _state.Published = Hash(json, cipher);
            _state.Save(_stateFile);
        }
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
