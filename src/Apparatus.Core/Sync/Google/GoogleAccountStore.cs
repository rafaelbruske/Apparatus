using System.Security.Cryptography;
using System.Text.Json;
using Apparatus.Core.Clipboard;

namespace Apparatus.Core.Sync.Google;

/// <summary>What this computer keeps to reach the user's Drive. An empty <see cref="RefreshToken"/> means not connected.</summary>
public sealed record GoogleAccount(string ClientId, string ClientSecret, string RefreshToken, string Email)
{
    public bool IsConnected => RefreshToken.Length > 0;

    public GoogleClient Client => new(ClientId, ClientSecret);

    // Keeps the secrets out of anything that prints the record.
    public override string ToString() => $"GoogleAccount({(IsConnected ? "connected" : "disconnected")})";
}

/// <summary>
/// The Google account of the sync, on this computer only: a file wrapped by the OS (DPAPI, current user) in the local app folder,
/// never part of the settings, of a backup or of what is synced.
/// </summary>
public sealed class GoogleAccountStore
{
    public const string Purpose = "Apparatus.sync.google.v1";

    private readonly string _path;
    private readonly IKeyProtector _protector;

    public GoogleAccountStore(string path, IKeyProtector protector)
    {
        _path = path;
        _protector = protector;
    }

    public static GoogleAccountStore CreateDefault(string path) => new(path, new DpapiKeyProtector(Purpose));

    /// <summary>The account, or null when there is none or it cannot be read (then the user connects again).</summary>
    public GoogleAccount? Get()
    {
        if (!File.Exists(_path)) return null;
        try
        {
            byte[] plain = _protector.Unprotect(File.ReadAllBytes(_path));
            try { return JsonSerializer.Deserialize<GoogleAccount>(plain); }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException or JsonException)
        {
            AppLog.Warn($"The Google account could not be read ({ex.GetType().Name}); connect again");
            return null;
        }
    }

    public void Set(GoogleAccount account)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(account);
        try
        {
            string temp = _path + ".tmp";
            File.WriteAllBytes(temp, _protector.Protect(plain));
            File.Move(temp, _path, overwrite: true);
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    /// <summary>Forgets the tokens, keeping the application's identity so connecting again needs no file.</summary>
    public void Disconnect()
    {
        if (Get() is { } account) Set(account with { RefreshToken = "", Email = "" });
        else File.Delete(_path);
    }
}
