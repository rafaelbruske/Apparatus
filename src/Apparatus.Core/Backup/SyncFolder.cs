using System.Text.Json;

namespace Apparatus.Core.Backup;

public sealed record SyncWriteResult(bool Written, SyncDecision Decision, FolderFile File);

/// <summary>Whether a password change was accepted, and what to tell the user.</summary>
public sealed record SyncPasswordResult(bool Accepted, string Message);

/// <summary>
/// The sync folder: reads and writes its backup file, encrypted when the user set a password, following <see cref="SyncPolicy"/>.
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
    private DateTime _seenUtc;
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
        _seenUtc = LoadSeen();
    }

    public string? FilePath => _folder() is { Length: > 0 } f ? Path.Combine(f, SyncPolicy.FileName) : null;

    public bool EncryptionEnabled => _password.IsEnabled;

    public FolderFile Peek()
    {
        lock (_gate) return Read(Cipher());
    }

    /// <summary>True when the folder holds a readable file from another computer that this one has not seen.</summary>
    public bool HasUnseenChanges()
    {
        lock (_gate) return Read(Cipher()).Manifest is { } m && Unseen(m);
    }

    /// <summary>Writes this computer's backup to the folder, if the rules allow it.</summary>
    /// <exception cref="IOException">The folder cannot be written (also <see cref="UnauthorizedAccessException"/>).</exception>
    public SyncWriteResult Write()
    {
        lock (_gate)
        {
            if (FilePath is null) return new(false, SyncDecision.Write, new(FolderFileState.Absent));
            var cipher = Cipher();
            // Encryption is on but the password cannot be read: writing now would be writing in clear text.
            if (_password.IsEnabled && cipher is null) return new(false, SyncDecision.HoldBackPassword, new(FolderFileState.NeedsPassword, Encrypted: true));

            var file = Read(cipher);
            var decision = SyncPolicy.BeforeWriteOver(file, _machine, _seenUtc);
            if (decision != SyncDecision.Write) return new(false, decision, file);
            WriteFile(cipher);
            return new(true, decision, file);
        }
    }

    /// <summary>Imports the chosen parts of the folder's file and marks it as seen. Null when there is no readable file.</summary>
    public BackupImportResult? Import(BackupParts parts)
    {
        lock (_gate)
        {
            if (Read(Cipher()).Content is not { } content) return null;
            var result = _backup.Import(content, parts);
            _seenUtc = content.Manifest.CreatedUtc;
            SaveSeen();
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
            if (Unseen(current.Manifest!))
            {
                // A clear-text file stays readable after the password is saved, so nothing is lost by saving it now.
                return current.Encrypted
                    ? new(false, $"Há alterações de {current.Manifest!.Machine} que este computador ainda não importou. Importe-as antes de trocar a senha.")
                    : Accept(password, $"Senha guardada. Importe as alterações de {current.Manifest!.Machine}; depois o arquivo passa a ser gravado criptografado.");
            }
            return WriteWithNew(cipher, password, "Senha guardada. O arquivo da pasta foi regravado criptografado.");
        }
    }

    /// <summary>Turns encryption off; the folder's file is rewritten in clear text when this computer can do it safely.</summary>
    public SyncPasswordResult RemovePassword()
    {
        lock (_gate)
        {
            if (!_password.IsEnabled) return new(true, "A criptografia já está desligada.");
            var file = FilePath is null ? new FolderFile(FolderFileState.Absent) : Read(Cipher());
            if (file is { State: FolderFileState.Readable, Encrypted: true } && Unseen(file.Manifest!))
                return new(false, $"Há alterações de {file.Manifest!.Machine} que este computador ainda não importou. Importe-as antes de desligar a criptografia.");

            // The file first, the saved password after: if the folder cannot be written, the password must still be there to open the file.
            if (file is { State: FolderFileState.Readable, Encrypted: true })
            {
                WriteFile(null);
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
    private SyncPasswordResult WriteWithNew(BackupCipher cipher, string password, string message)
    {
        WriteFile(cipher);
        _password.Set(password);
        _cipher = null;
        return new(true, message);
    }

    private void ForgetPassword()
    {
        _password.Clear();
        _cipher = null;
    }

    private bool Unseen(BackupManifest manifest) => SyncPolicy.IsUnseenFromElsewhere(manifest, _machine, _seenUtc);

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

    private void WriteFile(BackupCipher? cipher)
    {
        string path = FilePath!;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var content = _backup.Create();
        using var zip = new MemoryStream();
        BackupBundle.Write(zip, content);
        byte[] data = cipher is null ? zip.ToArray() : cipher.Encrypt(zip.ToArray());

        string temp = path + ".tmp";
        File.WriteAllBytes(temp, data);
        File.Move(temp, path, overwrite: true);

        _seenUtc = content.Manifest.CreatedUtc;
        SaveSeen();
    }

    private sealed class State
    {
        public DateTime SeenUtc { get; set; }
    }

    private DateTime LoadSeen()
    {
        try
        {
            if (File.Exists(_stateFile)) return JsonSerializer.Deserialize<State>(File.ReadAllText(_stateFile))?.SeenUtc ?? DateTime.MinValue;
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return DateTime.MinValue;
    }

    private void SaveSeen()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_stateFile))!);
            File.WriteAllText(_stateFile, JsonSerializer.Serialize(new State { SeenUtc = _seenUtc }));
        }
        catch (IOException ex)
        {
            AppLog.Warn($"Saving the sync state failed: {ex.Message}");
        }
    }
}
