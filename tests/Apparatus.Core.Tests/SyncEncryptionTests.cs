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
