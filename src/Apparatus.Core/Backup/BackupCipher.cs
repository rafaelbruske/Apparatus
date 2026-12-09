using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Apparatus.Core.Backup;

/// <summary>The password does not open the file, or the file was changed by someone who does not have the password.</summary>
public sealed class BackupPasswordException : Exception
{
    public BackupPasswordException() : base("A senha não abre este arquivo (ou ele foi alterado).") { }
}

/// <summary>
/// The optional encryption of a backup file: AES-256-GCM with a key derived from the user's password (PBKDF2-SHA256).
/// Layout: "APPENC" | format (1 byte) | key derivation (1 byte) | iterations (4 bytes, big endian) | salt (16) | nonce (12) |
/// encrypted zip | tag (16). Everything before the encrypted zip is authenticated with it, so nothing can be changed unnoticed.
/// One instance keeps the keys it derived, because deriving one is slow on purpose.
/// </summary>
public sealed class BackupCipher
{
    public const int MinPasswordLength = 8;
    public const int DefaultIterations = 600_000;

    private const byte FormatVersion = 1;
    private const byte Pbkdf2Sha256 = 1;
    private const int SaltBytes = 16, NonceBytes = 12, TagBytes = 16, KeyBytes = 32;
    private const int HeaderBytes = 6 + 1 + 1 + 4 + SaltBytes + NonceBytes;
    private const int MinIterations = 1_000, MaxIterations = 5_000_000;   // a crafted file must not freeze the program

    private static ReadOnlySpan<byte> Magic => "APPENC"u8;

    private readonly byte[] _password;
    private readonly int _iterations;
    private readonly byte[] _salt = RandomNumberGenerator.GetBytes(SaltBytes);   // of what this instance writes
    private readonly Dictionary<string, byte[]> _keys = new();

    public BackupCipher(string password, int iterations = DefaultIterations)
    {
        if (password.Length == 0) throw new ArgumentException("A senha não pode ser vazia.", nameof(password));
        _password = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC));   // the same accents typed anywhere
        _iterations = iterations;
    }

    public static bool IsEncrypted(ReadOnlySpan<byte> data) => data.StartsWith(Magic);

    public byte[] Encrypt(ReadOnlySpan<byte> plain)
    {
        var output = new byte[HeaderBytes + plain.Length + TagBytes];
        var header = output.AsSpan(0, HeaderBytes);
        Magic.CopyTo(header);
        header[6] = FormatVersion;
        header[7] = Pbkdf2Sha256;
        BinaryPrimitives.WriteInt32BigEndian(header[8..], _iterations);
        _salt.CopyTo(header[12..]);
        var nonce = header.Slice(12 + SaltBytes, NonceBytes);
        RandomNumberGenerator.Fill(nonce);   // a new one for every file written with the same key

        using var aes = new AesGcm(Key(_salt, _iterations), TagBytes);
        aes.Encrypt(nonce, plain, output.AsSpan(HeaderBytes, plain.Length), output.AsSpan(HeaderBytes + plain.Length), header);
        return output;
    }

    /// <exception cref="BackupPasswordException">Wrong password, or altered content.</exception>
    /// <exception cref="BackupFormatException">Not an encrypted backup, truncated, or from a newer version.</exception>
    public byte[] Decrypt(ReadOnlySpan<byte> data)
    {
        if (!IsEncrypted(data) || data.Length < HeaderBytes + TagBytes) throw new BackupFormatException("O arquivo criptografado está incompleto.");
        var header = data[..HeaderBytes];
        if (header[6] != FormatVersion || header[7] != Pbkdf2Sha256)
            throw new BackupFormatException("Este backup foi criptografado por uma versão mais nova do Apparatus. Atualize o programa.");
        int iterations = BinaryPrimitives.ReadInt32BigEndian(header[8..]);
        if (iterations is < MinIterations or > MaxIterations) throw new BackupFormatException("O arquivo criptografado está corrompido.");

        var plain = new byte[data.Length - HeaderBytes - TagBytes];
        try
        {
            using var aes = new AesGcm(Key(header.Slice(12, SaltBytes).ToArray(), iterations), TagBytes);
            aes.Decrypt(header.Slice(12 + SaltBytes, NonceBytes), data.Slice(HeaderBytes, plain.Length), data[^TagBytes..], plain, header);
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new BackupPasswordException();
        }
        return plain;
    }

    private byte[] Key(byte[] salt, int iterations)
    {
        string id = Convert.ToHexString(salt) + ":" + iterations;
        lock (_keys)
        {
            if (!_keys.TryGetValue(id, out var key))
                _keys[id] = key = Rfc2898DeriveBytes.Pbkdf2(_password, salt, iterations, HashAlgorithmName.SHA256, KeyBytes);
            return key;
        }
    }
}
