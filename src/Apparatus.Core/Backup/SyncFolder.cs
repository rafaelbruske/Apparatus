using System.Text.Json;

namespace Apparatus.Core.Backup;

public sealed record SyncWriteResult(bool Written, SyncDecision Decision, FolderFile File);

/// <summary>Whether a password change was accepted, and what to tell the user.</summary>
public sealed record SyncPasswordResult(bool Accepted, string Message);

/// <summary>
/// The sync folder: reads and writes its backup file, encrypted when the user set a password, following <see cref="SyncPolicy"/>.
/// It rewrites the file only when this computer has something new (otherwise each computer's writes would hold the others back
/// for ever). The parts left out of an import stay in the file as they were; replacing them takes the user's confirmation.
/// Thread-safe. Timers, notifications and screens belong to the application.
/// </summary>
public sealed class SyncFolder
{
    private readonly BackupService _backup;
    private readonly SyncPasswordStore _password;
    private readonly Func<string?> _folder;
    private readonly string _stateFile;
    private readonly string _machine;
    private readonly int _iterations;
    private readonly object _gate = new();
    private State _state;
    private (string Password, BackupCipher Cipher)? _cipher;

    public SyncFolder(BackupService backup, SyncPasswordStore password, Func<string?> folder, string stateFile,
        string? machineName = null, int iterations = BackupCipher.DefaultIterations)
    {
        _backup = backup;
        _password = password;
        _folder = folder;
        _stateFile = stateFile;
        _machine = machineName ?? Environment.MachineName;
        _iterations = iterations;
        _state = LoadState();
    }

    public string? FilePath => _folder() is { Length: > 0 } f ? Path.Combine(f, SyncPolicy.FileName) : null;

    public bool EncryptionEnabled => _password.IsEnabled;

    public FolderFile Peek()
    {
        lock (_gate) return Read(Cipher());
    }

    /// <summary>True when the folder holds data from another computer that this one has not seen.</summary>
    public bool HasUnseenChanges()
    {
        lock (_gate) return Read(Cipher()).Content is { } content && HasNews(content);
    }

    /// <summary>Writes this computer's backup to the folder, if it has something new and the rules allow it.</summary>
    /// <param name="requested">The user asked for it ("write now"): write whatever differs, not only what changed here.</param>
    /// <param name="replaceSkipped">The user confirmed that parts left out of an import, and changed here since, may be replaced.</param>
    /// <exception cref="IOException">The folder cannot be written (also <see cref="UnauthorizedAccessException"/>).</exception>
    public SyncWriteResult Write(bool requested = false, bool replaceSkipped = false)
    {
        lock (_gate)
        {
            if (FilePath is null) return new(false, SyncDecision.Write, new(FolderFileState.Absent));
            var cipher = Cipher();
            // Encryption is on but the password cannot be read: writing now would be writing in clear text.
            if (_password.IsEnabled && cipher is null) return new(false, SyncDecision.HoldBackPassword, new(FolderFileState.NeedsPassword, Encrypted: true));

            var file = Read(cipher);
            if (file.Content is { } there)
            {
                var here = _backup.Create();
                var local = SyncContent.Fingerprints(here);
                var folder = SyncContent.Fingerprints(there);
                var send = SyncContent.Fingerprints(Outgoing(there, here, local));
                bool same = SyncContent.Parts.All(p => send[p] == folder[p]);
                bool protectedAsWanted = file.Encrypted == (cipher is not null);

                if (same && protectedAsWanted)
                {
                    if (SyncContent.Parts.All(p => local[p] == folder[p])) Agree(there.Manifest, local);
                    return new(false, SyncDecision.UpToDate, file);
                }
                if (!same)
                {
                    // Something to send: asked for, our own file left behind, or a part changed here since we last agreed.
                    bool toSend = requested || IsOurs(there.Manifest)
                        || SyncContent.Parts.Any(p => send[p] != folder[p] && ChangedHere(p, local));
                    if (!toSend && protectedAsWanted) return new(false, SyncDecision.UpToDate, file);
                    if (Unseen(there.Manifest)) return new(false, SyncDecision.HoldBackConflict, file);
                }
                if (!replaceSkipped && WouldReplaceLeftOut(local, folder)) return new(false, SyncDecision.HoldBackSkipped, file);
                WriteFile(cipher, there, here);
            }
            else
            {
                var decision = SyncPolicy.BeforeWriteOver(file, _machine, _state.SeenUtc);
                if (decision != SyncDecision.Write) return new(false, decision, file);
                WriteFile(cipher);
            }
            return new(true, SyncDecision.Write, file);
        }
    }

    /// <summary>Imports the chosen parts of the folder's file and marks it as seen. Null when there is no readable file.</summary>
    public BackupImportResult? Import(BackupParts parts)
    {
        lock (_gate)
        {
            if (Read(Cipher()).Content is not { } content) return null;
            var result = _backup.Import(content, parts);

            var here = _backup.Create();
            var local = SyncContent.Fingerprints(here);
            var folder = SyncContent.Fingerprints(content);
            _state.SeenUtc = content.Manifest.CreatedUtc;
            // An imported part is measured against the file (what only this computer has still has to go); a part left out, against
            // what was here then (keeping it different is the user's choice, not news).
            // A Start menu imported without its actions lost the pins that point to them: it was left out in part.
            var left = SyncContent.Parts.Where(p => local[p] != folder[p]
                && (!parts.HasFlag(p) || (p == BackupParts.StartLayout && !parts.HasFlag(BackupParts.Actions)))).ToList();
            _state.Base = SyncContent.Parts.ToDictionary(p => p.ToString(), p => parts.HasFlag(p) && !left.Contains(p) ? folder[p] : local[p]);
            _state.Left = left.Select(p => p.ToString()).ToList();
            SaveState();
            return result;
        }
    }

    /// <summary>Turns encryption on, changes the password, or gives this computer the password the folder's file already has.</summary>
    public SyncPasswordResult SetPassword(string password)
    {
        if (password.Length < BackupCipher.MinPasswordLength)
            return new(false, $"A senha precisa ter ao menos {BackupCipher.MinPasswordLength} caracteres.");

        lock (_gate)
        {
            var cipher = new BackupCipher(password, _iterations);
            if (FilePath is null) return Accept(password, "Senha guardada. Ela vale quando você escolher uma pasta.");

            var withNew = Read(cipher);
            if (withNew is { State: FolderFileState.Readable, Encrypted: true })
                return Accept(password, "Senha aceita: ela abre o arquivo da pasta.");
            if (withNew.State == FolderFileState.Absent)
                return WriteWithNew(cipher, password, "Senha guardada. O arquivo da pasta é gravado criptografado.");
            if (withNew.State == FolderFileState.Unreadable) return new(false, withNew.Problem);

            var current = Read(Cipher());
            if (current.State != FolderFileState.Readable)
                return new(false, "O arquivo da pasta foi criptografado com outra senha. Use a mesma senha do outro computador (ou apague o arquivo da pasta para começar de novo).");
            if (WouldReplaceLeftOut(current.Content!))
            {
                return current.Encrypted
                    ? new(false, "Você alterou aqui algo que não importou da pasta. Importe, ou use “Gravar agora” para substituir, antes de trocar a senha.")
                    : Accept(password, "Senha guardada. O arquivo passa a ser criptografado depois que você importar da pasta ou usar “Gravar agora”.");
            }
            if (HasNews(current.Content!))
            {
                // A clear-text file stays readable after the password is saved, so nothing is lost by saving it now.
                return current.Encrypted
                    ? new(false, $"Há alterações de {current.Manifest!.Machine} que este computador ainda não importou. Importe-as antes de trocar a senha.")
                    : Accept(password, $"Senha guardada. Importe as alterações de {current.Manifest!.Machine}; depois o arquivo passa a ser gravado criptografado.");
            }
            return WriteWithNew(cipher, password, "Senha guardada. O arquivo da pasta foi regravado criptografado.", current.Content);
        }
    }

    /// <summary>Turns encryption off; the folder's file is rewritten in clear text when this computer can do it safely.</summary>
    public SyncPasswordResult RemovePassword()
    {
        lock (_gate)
        {
            if (!_password.IsEnabled) return new(true, "A criptografia já está desligada.");
            var file = FilePath is null ? new FolderFile(FolderFileState.Absent) : Read(Cipher());
            if (file is { State: FolderFileState.Readable, Encrypted: true } && HasNews(file.Content!))
                return new(false, $"Há alterações de {file.Manifest!.Machine} que este computador ainda não importou. Importe-as antes de desligar a criptografia.");
            if (file is { State: FolderFileState.Readable, Encrypted: true } && WouldReplaceLeftOut(file.Content!))
                return new(false, "Você alterou aqui algo que não importou da pasta. Importe, ou use “Gravar agora” para substituir, antes de desligar a criptografia.");

            // The file first, the saved password after: if the folder cannot be written, the password must still be there to open the file.
            if (file is { State: FolderFileState.Readable, Encrypted: true })
            {
                WriteFile(null, file.Content);
                ForgetPassword();
                return new(true, "Criptografia desligada. O arquivo da pasta foi regravado sem criptografia.");
            }
            ForgetPassword();
            return new(true, file.State is FolderFileState.NeedsPassword or FolderFileState.WrongPassword
                ? "Criptografia desligada neste computador. O arquivo da pasta continua criptografado e não será substituído."
                : "Criptografia desligada.");
        }
    }

    // ----------------------------------------------------------------- inside

    private SyncPasswordResult Accept(string password, string message)
    {
        _password.Set(password);
        return new(true, message);
    }

    /// <summary>
    /// Writes the folder's file with the new password and only then saves it on this computer. The other way round, a folder that
    /// cannot be written left this computer with a password the file does not have (and "wrong password" for the file it has).
    /// </summary>
    private SyncPasswordResult WriteWithNew(BackupCipher cipher, string password, string message, BackupContent? over = null)
    {
        WriteFile(cipher, over);
        _password.Set(password);
        _cipher = null;
        return new(true, message);
    }

    private void ForgetPassword()
    {
        _password.Clear();
        _cipher = null;
    }

    private bool Unseen(BackupManifest manifest) => SyncPolicy.IsUnseenFromElsewhere(manifest, _machine, _state.SeenUtc);

    private bool IsOurs(BackupManifest manifest) => string.Equals(manifest.Machine, _machine, StringComparison.OrdinalIgnoreCase);

    /// <summary>Unseen, and saying something this computer does not already have.</summary>
    private bool HasNews(BackupContent content)
    {
        if (!Unseen(content.Manifest)) return false;
        var local = SyncContent.Fingerprints(_backup.Create());
        var folder = SyncContent.Fingerprints(content);
        return SyncContent.Parts.Any(p => local[p] != folder[p]);
    }

    private bool ChangedHere(BackupParts part, Dictionary<BackupParts, string> local) =>
        local[part] != _state.Base.GetValueOrDefault(part.ToString());

    private bool LeftOut(BackupParts part) => _state.Left.Contains(part.ToString());

    /// <summary>This computer's backup, with the parts it left out (and has not touched since) as the file has them.</summary>
    private BackupContent Outgoing(BackupContent there, BackupContent here, Dictionary<BackupParts, string> local) =>
        SyncContent.Compose(there, here, p => LeftOut(p) && !ChangedHere(p, local));

    private bool WouldReplaceLeftOut(Dictionary<BackupParts, string> local, Dictionary<BackupParts, string> folder) =>
        SyncContent.Parts.Any(p => LeftOut(p) && ChangedHere(p, local) && local[p] != folder[p]);

    private bool WouldReplaceLeftOut(BackupContent file) =>
        _state.Left.Count > 0 && WouldReplaceLeftOut(SyncContent.Fingerprints(_backup.Create()), SyncContent.Fingerprints(file));

    /// <summary>The file and this computer say the same: nothing to import from it, nothing left out of it.</summary>
    private void Agree(BackupManifest manifest, Dictionary<BackupParts, string> local)
    {
        var agreed = SyncContent.Parts.ToDictionary(p => p.ToString(), p => local[p]);
        if (manifest.CreatedUtc <= _state.SeenUtc && _state.Left.Count == 0
            && agreed.All(p => _state.Base.GetValueOrDefault(p.Key) == p.Value)) return;
        if (manifest.CreatedUtc > _state.SeenUtc) _state.SeenUtc = manifest.CreatedUtc;
        _state.Base = agreed;
        _state.Left = new();
        SaveState();
    }

    private BackupCipher? Cipher()
    {
        if (_password.Get() is not { } password) return null;
        if (_cipher is not { } kept || kept.Password != password) _cipher = (password, new BackupCipher(password, _iterations));
        return _cipher.Value.Cipher;
    }

    private FolderFile Read(BackupCipher? cipher)
    {
        if (FilePath is not { } path) return new(FolderFileState.Absent);
        try
        {
            if (!File.Exists(path)) return new(FolderFileState.Absent);
            byte[] data;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                data = copy.ToArray();
            }

            bool encrypted = BackupCipher.IsEncrypted(data);
            if (encrypted)
            {
                if (cipher is null) return new(FolderFileState.NeedsPassword, Encrypted: true);
                try { data = cipher.Decrypt(data); }
                catch (BackupPasswordException) { return new(FolderFileState.WrongPassword, Encrypted: true); }
            }
            using var plain = new MemoryStream(data);
            return new(FolderFileState.Readable, BackupBundle.Read(plain), encrypted);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BackupFormatException or InvalidDataException)
        {
            return new(FolderFileState.Unreadable, Problem: ex.Message);
        }
    }

    /// <param name="over">The file being replaced, when there is one that can be read: parts left out of an import stay as it has them.</param>
    private void WriteFile(BackupCipher? cipher, BackupContent? over = null, BackupContent? here = null)
    {
        string path = FilePath!;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        here ??= _backup.Create();
        var local = SyncContent.Fingerprints(here);
        var content = over is null ? here : Outgoing(over, here, local);
        using var zip = new MemoryStream();
        BackupBundle.Write(zip, content);
        byte[] data = cipher is null ? zip.ToArray() : cipher.Encrypt(zip.ToArray());

        string temp = path + ".tmp";
        File.WriteAllBytes(temp, data);
        File.Move(temp, path, overwrite: true);

        _state.SeenUtc = content.Manifest.CreatedUtc;
        var written = SyncContent.Fingerprints(content);
        _state.Base = SyncContent.Parts.ToDictionary(p => p.ToString(), p => local[p]);
        _state.Left = SyncContent.Parts.Where(p => LeftOut(p) && written[p] != local[p]).Select(p => p.ToString()).ToList();
        SaveState();
    }

    /// <summary>What this computer remembers about the folder (in its local folder, never synced).</summary>
    private sealed class State
    {
        public DateTime SeenUtc { get; set; }

        /// <summary>Per part, a hash of what this computer had when it last agreed with the file (a change is measured from it).</summary>
        public Dictionary<string, string> Base { get; set; } = new();

        /// <summary>Parts of the folder's file that were not imported and are different here.</summary>
        public List<string> Left { get; set; } = new();
    }

    private State LoadState()
    {
        try
        {
            if (File.Exists(_stateFile) && JsonSerializer.Deserialize<State>(File.ReadAllText(_stateFile)) is { } state)
            {
                state.Base ??= new();
                state.Left ??= new();
                return state;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return new State();
    }

    private void SaveState()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_stateFile))!);
            File.WriteAllText(_stateFile, JsonSerializer.Serialize(_state));
        }
        catch (IOException ex)
        {
            AppLog.Warn($"Saving the sync state failed: {ex.Message}");
        }
    }
}
