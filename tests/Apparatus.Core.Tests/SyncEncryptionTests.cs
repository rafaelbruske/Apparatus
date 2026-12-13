using System.Text;
using Apparatus.Core.Backup;
using Apparatus.Core.Clipboard;
using Apparatus.Core.Snippets;

namespace Apparatus.Core.Tests;

public class BackupCipherTests
{
    private const int Fast = 1_000;   // the real number of iterations is slow on purpose
    private static readonly byte[] Secret = Encoding.UTF8.GetBytes("chave pix: 000.000.000-00");

    [Fact]
    public void WhatIsEncrypted_ComesBackWithTheSamePassword_AndNowhereInClear()
    {
        var data = new BackupCipher("senha-de-teste", Fast).Encrypt(Secret);

        Assert.True(BackupCipher.IsEncrypted(data));
        Assert.DoesNotContain("pix", Encoding.UTF8.GetString(data));
        Assert.Equal(Secret, new BackupCipher("senha-de-teste", Fast).Decrypt(data));
    }

    [Fact]
    public void TwoWritesNeverProduceTheSameBytes()
    {
        var cipher = new BackupCipher("senha-de-teste", Fast);
        Assert.NotEqual(cipher.Encrypt(Secret), cipher.Encrypt(Secret));
    }

    [Fact]
    public void AWrongPassword_IsRefused()
    {
        var data = new BackupCipher("senha-de-teste", Fast).Encrypt(Secret);
        Assert.Throws<BackupPasswordException>(() => new BackupCipher("senha-errada", Fast).Decrypt(data));
    }

    [Theory]
    [InlineData(8)]     // iterations
    [InlineData(12)]    // salt
    [InlineData(28)]    // nonce
    [InlineData(45)]    // content
    [InlineData(-1)]    // tag
    public void AChangedByte_IsNoticed(int position)
    {
        var cipher = new BackupCipher("senha-de-teste", Fast);
        var data = cipher.Encrypt(Secret);
        data[position < 0 ? data.Length + position : position] ^= 1;

        var error = Record.Exception(() => new BackupCipher("senha-de-teste", Fast).Decrypt(data));
        Assert.True(error is BackupPasswordException or BackupFormatException, error?.GetType().Name ?? "accepted");
    }

    [Fact]
    public void ATruncatedFile_OrOneFromANewerFormat_IsAFormatError()
    {
        var cipher = new BackupCipher("senha-de-teste", Fast);
        var data = cipher.Encrypt(Secret);

        Assert.Throws<BackupFormatException>(() => cipher.Decrypt(data.AsSpan(0, 30)));
        data[6] = 2;
        Assert.Throws<BackupFormatException>(() => cipher.Decrypt(data));
    }

    [Fact]
    public void AnAbsurdIterationCount_IsRefusedBeforeDeriving()
    {
        var cipher = new BackupCipher("senha-de-teste", Fast);
        var data = cipher.Encrypt(Secret);
        data[8] = 0x7F;
        Assert.Throws<BackupFormatException>(() => cipher.Decrypt(data));
    }

    [Fact]
    public void TheSameAccentedPasswordTypedInTwoForms_OpensTheFile()
    {
        var data = new BackupCipher("senha-é-boa", Fast).Encrypt(Secret);
        Assert.Equal(Secret, new BackupCipher("senha-é-boa", Fast).Decrypt(data));
    }
}

/// <summary>Stands for DPAPI: reversible, and able to fail like a copied profile.</summary>
internal sealed class SyncTestProtector : IKeyProtector
{
    public bool Broken { get; set; }
    public byte[] Protect(byte[] data) => data.Select(b => (byte)(b ^ 0x5A)).ToArray();
    public byte[] Unprotect(byte[] data) => Broken ? throw new System.Security.Cryptography.CryptographicException("other user") : Protect(data);
}

public sealed partial class SyncFolderTests : IDisposable
{
    private const string Password = "senha-de-teste";
    private readonly TempFolder _shared = new();
    private readonly List<Pc> _computers = new();

    private sealed class Pc : IDisposable
    {
        private readonly TempFolder _local = new();

        public Pc(string name, string shared)
        {
            Machine = new Machine(name);
            Protector = new SyncTestProtector();
            Passwords = new SyncPasswordStore(_local.File("sync.key"), Protector);
            StateFile = _local.File("sync-state.json");
            Restart = () => new SyncFolder(Machine.Backup, Passwords, () => shared, StateFile, name, iterations: 1_000);
            Sync = Restart();
        }

        public Machine Machine { get; }
        public SyncTestProtector Protector { get; }
        public SyncPasswordStore Passwords { get; }
        public SyncFolder Sync { get; }
        public string StateFile { get; }

        /// <summary>What a new run of the program on this computer would see.</summary>
        public Func<SyncFolder> Restart { get; }

        public void AddSnippet(string name) => Machine.Snippets.Save(new Snippet { Name = name, Content = "conteudo de " + name });
        public IEnumerable<string> Snippets => Machine.Snippets.All.Select(s => s.Name);

        public void Dispose()
        {
            Machine.Dispose();
            _local.Dispose();
        }
    }

    private Pc New(string name)
    {
        var pc = new Pc(name, Path.GetDirectoryName(_shared.File("x"))!);
        _computers.Add(pc);
        return pc;
    }

    private string FileInFolder => _shared.File(SyncPolicy.FileName);

    private byte[] Bytes => File.ReadAllBytes(FileInFolder);

    public void Dispose()
    {
        foreach (var pc in _computers) pc.Dispose();
        _shared.Dispose();
    }

    [Fact]
    public void WithoutAPassword_TheFileIsAPlainBackup()
    {
        var a = New("A");
        a.AddSnippet("um");

        Assert.True(a.Sync.Write().Written);

        Assert.False(BackupCipher.IsEncrypted(Bytes));
        Assert.False(a.Sync.EncryptionEnabled);
    }

    [Fact]
    public void SettingAPassword_RewritesTheFileEncrypted()
    {
        var a = New("A");
        a.AddSnippet("um");
        a.Sync.Write();

        Assert.True(a.Sync.SetPassword(Password).Accepted);

        Assert.True(BackupCipher.IsEncrypted(Bytes));
        Assert.Equal(FolderFileState.Readable, a.Sync.Peek().State);
        a.AddSnippet("dois");
        Assert.True(a.Sync.Write().Written);
        Assert.True(BackupCipher.IsEncrypted(Bytes));
    }

    [Fact]
    public void AShortPassword_IsRefused()
    {
        var a = New("A");
        Assert.False(a.Sync.SetPassword("curta").Accepted);
        Assert.False(a.Sync.EncryptionEnabled);
    }

    [Fact]
    public void AComputerWithoutThePassword_CannotReadNorReplaceTheFile()
    {
        var a = New("A");
        var b = New("B");
        a.Sync.SetPassword(Password);
        var before = Bytes;
        b.AddSnippet("de B");

        var result = b.Sync.Write();

        Assert.False(result.Written);
        Assert.Equal(SyncDecision.HoldBackPassword, result.Decision);
        Assert.Equal(FolderFileState.NeedsPassword, b.Sync.Peek().State);
        Assert.Null(b.Sync.Import(BackupParts.All));
        Assert.Equal(before, Bytes);
    }

    [Fact]
    public void TheSecondComputer_NeedsTheSamePassword_ThenImports()
    {
        var a = New("A");
        var b = New("B");
        a.AddSnippet("de A");
        a.Sync.SetPassword(Password);

        Assert.False(b.Sync.SetPassword("outra-senha-qualquer").Accepted);
        Assert.False(b.Sync.EncryptionEnabled);

        Assert.True(b.Sync.SetPassword(Password).Accepted);
        Assert.True(b.Sync.HasUnseenChanges());
        Assert.Equal(SyncDecision.HoldBackConflict, b.Sync.Write().Decision);
        Assert.NotNull(b.Sync.Import(BackupParts.All));
        Assert.Contains("de A", b.Snippets);
        b.AddSnippet("de B");
        Assert.True(b.Sync.Write().Written);
        Assert.True(BackupCipher.IsEncrypted(Bytes));
    }

    [Fact]
    public void ThePasswordCannotBeChangedOverChangesThatWereNotImported()
    {
        var a = New("A");
        var b = New("B");
        a.Sync.SetPassword(Password);
        b.Sync.SetPassword(Password);
        b.Sync.Import(BackupParts.All);
        b.AddSnippet("de B");
        Thread.Sleep(5);
        b.Sync.Write();
        var before = Bytes;

        var result = a.Sync.SetPassword("uma-senha-nova");

        Assert.False(result.Accepted);
        Assert.Equal(before, Bytes);
        Assert.Equal(Password, a.Passwords.Get());
    }

    [Fact]
    public void ChangingThePassword_LocksTheOtherComputerUntilItLearnsTheNewOne()
    {
        var a = New("A");
        var b = New("B");
        a.Sync.SetPassword(Password);
        b.Sync.SetPassword(Password);
        b.Sync.Import(BackupParts.All);

        Assert.True(a.Sync.SetPassword("uma-senha-nova").Accepted);

        Assert.Equal(FolderFileState.WrongPassword, b.Sync.Peek().State);
        Assert.Equal(SyncDecision.HoldBackPassword, b.Sync.Write().Decision);
        Assert.True(b.Sync.SetPassword("uma-senha-nova").Accepted);
        Assert.Equal(FolderFileState.Readable, b.Sync.Peek().State);
    }

    [Fact]
    public void TurningEncryptionOff_RewritesTheFileInClear()
    {
        var a = New("A");
        a.AddSnippet("um");
        a.Sync.SetPassword(Password);

        Assert.True(a.Sync.RemovePassword().Accepted);

        Assert.False(a.Sync.EncryptionEnabled);
        Assert.False(BackupCipher.IsEncrypted(Bytes));
    }

    // A folder that cannot be written: the temporary file next to the backup is held open, so the write fails the way a locked file does.
    private FileStream BlockWrites() => new(FileInFolder + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);

    private static void AssertCouldNotWrite(Exception? error) =>
        Assert.True(error is IOException or UnauthorizedAccessException, error?.GetType().Name ?? "no error");

    [Fact]
    public void SettingAPassword_WhenTheFolderCannotBeWritten_ChangesNothing()
    {
        var a = New("A");
        a.AddSnippet("um");
        a.Sync.Write();
        byte[] before = Bytes;

        using (BlockWrites())
            AssertCouldNotWrite(Record.Exception(() => a.Sync.SetPassword(Password)));

        Assert.False(a.Sync.EncryptionEnabled);
        Assert.Equal(before, Bytes);
        Assert.Equal(FolderFileState.Readable, a.Sync.Peek().State);
    }

    [Fact]
    public void ChangingThePassword_WhenTheFolderCannotBeWritten_KeepsTheOldOne()
    {
        var a = New("A");
        a.AddSnippet("um");
        a.Sync.SetPassword(Password);
        byte[] before = Bytes;

        using (BlockWrites())
            AssertCouldNotWrite(Record.Exception(() => a.Sync.SetPassword("outra-senha-longa")));

        Assert.True(a.Sync.EncryptionEnabled);
        Assert.Equal(before, Bytes);
        Assert.Equal(FolderFileState.Readable, a.Sync.Peek().State);   // the saved password still opens the file
    }

    [Fact]
    public void TurningEncryptionOff_WhenTheFolderCannotBeWritten_KeepsThePasswordThatOpensTheFile()
    {
        var a = New("A");
        a.AddSnippet("um");
        a.Sync.SetPassword(Password);
        byte[] before = Bytes;

        using (BlockWrites())
            AssertCouldNotWrite(Record.Exception(() => a.Sync.RemovePassword()));

        Assert.True(a.Sync.EncryptionEnabled);
        Assert.Equal(before, Bytes);
        Assert.Equal(FolderFileState.Readable, a.Sync.Peek().State);
    }

    [Fact]
    public void WhenTheSavedPasswordCanNoLongerBeRead_NothingIsWrittenInClear()
    {
        var a = New("A");
        a.Sync.SetPassword(Password);
        File.Delete(FileInFolder);
        a.Protector.Broken = true;

        var result = a.Sync.Write();

        Assert.False(result.Written);
        Assert.Equal(SyncDecision.HoldBackPassword, result.Decision);
        Assert.False(File.Exists(FileInFolder));
        Assert.True(a.Sync.EncryptionEnabled);
    }

    [Theory]
    [InlineData("não é um zip")]
    [InlineData("APPENC")]   // an encrypted file that is still arriving
    public void AFileThatCannotBeRead_IsNeverReplaced(string content)
    {
        var a = New("A");
        a.Sync.SetPassword(Password);
        File.WriteAllText(FileInFolder, content);

        var result = a.Sync.Write();

        Assert.False(result.Written);
        Assert.Equal(SyncDecision.HoldBackUnreadable, result.Decision);
        Assert.Equal(content, File.ReadAllText(FileInFolder));
    }

    [Fact]
    public void AFileFromANewerVersion_IsNeverReplaced()
    {
        var a = New("A");
        using (var zip = System.IO.Compression.ZipFile.Open(FileInFolder, System.IO.Compression.ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
            writer.Write("{\"Version\":99,\"Machine\":\"B\"}");
        var before = Bytes;

        Assert.Equal(SyncDecision.HoldBackUnreadable, a.Sync.Write().Decision);

        Assert.Equal(before, Bytes);
    }

    [Fact]
    public void APasswordSetBeforeThereIsAFolder_EncryptsTheFirstFile()
    {
        string? folder = null;
        using var machine = new Machine("A");
        using var local = new TempFolder();
        var sync = new SyncFolder(machine.Backup, new SyncPasswordStore(local.File("sync.key"), new SyncTestProtector()),
            () => folder, local.File("sync-state.json"), "A", iterations: 1_000);

        Assert.True(sync.SetPassword(Password).Accepted);
        folder = Path.GetDirectoryName(_shared.File("x"))!;

        Assert.True(sync.Write().Written);
        Assert.True(BackupCipher.IsEncrypted(Bytes));
    }

    [Fact]
    public void ThePasswordNeverTravelsInTheBackup()
    {
        var a = New("A");
        a.Sync.SetPassword("segredo-que-nao-viaja");

        var content = a.Machine.Backup.Create();

        Assert.DoesNotContain("segredo-que-nao-viaja", content.SettingsJson + content.SnippetsJson + content.ActionsJson + content.StartJson);
    }
}
