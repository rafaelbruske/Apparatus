using System.Security.Cryptography;
using System.Text;
using Apparatus.Core.Clipboard;

namespace Apparatus.Core.Backup;

/// <summary>
/// The password of the sync folder, on this computer only: a file wrapped by the OS (DPAPI, current user) in the local app folder,
/// never part of a backup. The file existing means encryption is on, even if it can no longer be unwrapped, so a damaged or copied
/// profile never makes Apparatus start writing the folder in clear text.
/// </summary>
public sealed class SyncPasswordStore
{
    public const string Purpose = "Apparatus.sync.password.v1";

    private readonly string _path;
    private readonly IKeyProtector _protector;

    public SyncPasswordStore(string path, IKeyProtector protector)
    {
        _path = path;
        _protector = protector;
    }

    public static SyncPasswordStore CreateDefault(string path) => new(path, new DpapiKeyProtector(Purpose));

    public bool IsEnabled => File.Exists(_path);

    /// <summary>The password, or null when there is none or it cannot be read (then it must be typed again).</summary>
    public string? Get()
    {
        if (!File.Exists(_path)) return null;
        try
        {
            byte[] plain = _protector.Unprotect(File.ReadAllBytes(_path));
            try { return Encoding.UTF8.GetString(plain); }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"The sync password could not be read ({ex.GetType().Name}); it must be typed again");
            return null;
        }
    }

    public void Set(string password)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        byte[] plain = Encoding.UTF8.GetBytes(password);
        try
        {
            string temp = _path + ".tmp";
            File.WriteAllBytes(temp, _protector.Protect(plain));
            File.Move(temp, _path, overwrite: true);
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public void Clear() => File.Delete(_path);
}
