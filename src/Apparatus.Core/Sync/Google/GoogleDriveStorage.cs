using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Apparatus.Core.Sync.Google;

/// <summary>
/// The computers' files in the application's hidden folder of the user's Google Drive (<c>appDataFolder</c>), over the Drive v3
/// REST API. Each computer writes only its own file, so there is nothing to lock. Blocks on the network: use off the UI thread.
/// </summary>
public sealed class GoogleDriveStorage : ISyncStorage
{
    private const string Files = "https://www.googleapis.com/drive/v3/files";
    private const string Upload = "https://www.googleapis.com/upload/drive/v3/files";
    private const string About = "https://www.googleapis.com/drive/v3/about?fields=user(emailAddress)";

    private readonly HttpClient _http;
    private readonly GoogleAuth _auth;
    private readonly GoogleAccount _account;
    private readonly object _gate = new();
    private string _token = "";
    private DateTime _tokenUntil;
    /// <summary>Device id to file id, from the last listing and the writes since.</summary>
    private Dictionary<string, string> _ids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Version, byte[] Data)> _downloaded = new();

    public GoogleDriveStorage(HttpClient http, GoogleAccount account)
    {
        _http = http;
        _auth = new GoogleAuth(http);
        _account = account;
    }

    /// <summary>One per account: connecting another one asks to combine again.</summary>
    public string Id => "google-drive:" + (_account.Email.Length > 0 ? _account.Email.ToLowerInvariant() : _account.ClientId);

    public bool HasOldFile => false;

    /// <summary>The address of the account, to show which one is connected. Empty when Google does not tell.</summary>
    public string ReadEmail()
    {
        try
        {
            using var document = Json(() => new HttpRequestMessage(HttpMethod.Get, About));
            return document.RootElement.TryGetProperty("user", out var user) && user.TryGetProperty("emailAddress", out var e)
                ? e.GetString() ?? "" : "";
        }
        catch (IOException ex) when (ex is not GoogleSignInException)
        {
            AppLog.Warn($"The Google account name could not be read: {ex.Message}");
            return "";
        }
    }

    public IReadOnlyList<SyncStoredFile> List()
    {
        var found = new Dictionary<string, List<(string Id, string Version, string Modified)>>(StringComparer.Ordinal);
        string page = "";
        do
        {
            string url = Files + "?spaces=appDataFolder&pageSize=100&fields=nextPageToken,files(id,name,md5Checksum,modifiedTime)"
                + (page.Length > 0 ? "&pageToken=" + Uri.EscapeDataString(page) : "");
            using var document = Json(() => new HttpRequestMessage(HttpMethod.Get, url));
            foreach (var file in document.RootElement.GetProperty("files").EnumerateArray())
            {
                string name = Property(file, "name");
                if (!name.EndsWith(SyncEngine.Extension, StringComparison.Ordinal)) continue;
                string device = name[..^SyncEngine.Extension.Length];
                if (!found.TryGetValue(device, out var list)) found[device] = list = new();
                list.Add((Property(file, "id"), Property(file, "md5Checksum"), Property(file, "modifiedTime")));
            }
            page = Property(document.RootElement, "nextPageToken");
        } while (page.Length > 0);

        // The Drive allows two files with one name (a creation retried after a lost answer): the newest one counts.
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        var result = new List<SyncStoredFile>();
        foreach (var (device, list) in found)
        {
            var newest = list.OrderByDescending(f => f.Modified, StringComparer.Ordinal).First();
            ids[device] = newest.Id;
            result.Add(new SyncStoredFile(device, newest.Id, newest.Version));
        }
        lock (_gate) _ids = ids;
        return result;
    }

    public byte[] Read(SyncStoredFile file)
    {
        lock (_gate)
        {
            if (file.Version.Length > 0 && _downloaded.TryGetValue(file.Reference, out var kept) && kept.Version == file.Version) return kept.Data;
        }
        using var response = Send(() => new HttpRequestMessage(HttpMethod.Get, $"{Files}/{Uri.EscapeDataString(file.Reference)}?alt=media"));
        using var body = response.Content.ReadAsStream();
        using var copy = new MemoryStream();
        body.CopyTo(copy);
        var data = copy.ToArray();
        lock (_gate) _downloaded[file.Reference] = (file.Version, data);
        return data;
    }

    public bool Contains(string deviceId)
    {
        lock (_gate) return _ids.ContainsKey(deviceId);
    }

    public void Write(string deviceId, byte[] data)
    {
        string? id;
        lock (_gate) _ids.TryGetValue(deviceId, out id);
        if (id is null)
        {
            List();   // it may be there although this run never listed (a password change right after starting)
            lock (_gate) _ids.TryGetValue(deviceId, out id);
        }

        if (id is not null)
        {
            using var updated = Send(() => new HttpRequestMessage(HttpMethod.Patch, $"{Upload}/{Uri.EscapeDataString(id)}?uploadType=media")
            {
                Content = Bytes(data),
            }, missingIsNull: true);
            if (updated is not null) return;
            lock (_gate) _ids.Remove(deviceId);   // deleted meanwhile (the user cleared the application data)
        }

        string metadata = JsonSerializer.Serialize(new { name = deviceId + SyncEngine.Extension, parents = new[] { "appDataFolder" } });
        using var document = Json(() =>
        {
            var content = new MultipartContent("related");
            content.Add(new StringContent(metadata, Encoding.UTF8, "application/json"));
            content.Add(Bytes(data));
            return new HttpRequestMessage(HttpMethod.Post, Upload + "?uploadType=multipart&fields=id") { Content = content };
        });
        lock (_gate) _ids[deviceId] = Property(document.RootElement, "id");
    }

    // ------------------------------------------------------------- requests

    private static ByteArrayContent Bytes(byte[] data)
    {
        var content = new ByteArrayContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return content;
    }

    private static string Property(JsonElement element, string name) =>
        element.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private JsonDocument Json(Func<HttpRequestMessage> request)
    {
        using var response = Send(request);
        try
        {
            using var body = response.Content.ReadAsStream();
            return JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new IOException("O Google Drive respondeu algo que não se entende.", ex);
        }
    }

    private HttpResponseMessage Send(Func<HttpRequestMessage> request) => Send(request, missingIsNull: false)!;

    /// <summary>Sends with a valid token, asking for a new one once if the current one is refused.</summary>
    private HttpResponseMessage? Send(Func<HttpRequestMessage> request, bool missingIsNull)
    {
        for (int attempt = 0; ; attempt++)
        {
            string token = Token(renew: attempt > 0);
            HttpResponseMessage response;
            try
            {
                using var message = request();
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                response = _http.Send(message);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                throw new IOException("Não foi possível falar com o Google Drive. Confira a conexão.", ex);
            }
            if (response.IsSuccessStatusCode) return response;

            var status = response.StatusCode;
            response.Dispose();
            if (status == HttpStatusCode.Unauthorized && attempt == 0) continue;
            if (status == HttpStatusCode.NotFound && missingIsNull) return null;
            if (status == HttpStatusCode.Unauthorized) throw new GoogleSignInException("O Google Drive recusou o acesso. Conecte de novo.");
            throw new IOException($"O Google Drive recusou o pedido ({(int)status}).");
        }
    }

    private string Token(bool renew)
    {
        lock (_gate)
        {
            if (!renew && _token.Length > 0 && DateTime.UtcNow < _tokenUntil) return _token;
        }
        var (token, lifetime) = _auth.Refresh(_account);
        lock (_gate)
        {
            _token = token;
            _tokenUntil = DateTime.UtcNow + lifetime - TimeSpan.FromMinutes(1);
        }
        return token;
    }
}
