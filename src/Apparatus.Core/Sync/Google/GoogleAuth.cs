using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Apparatus.Core.Sync.Google;

/// <summary>Google no longer accepts what this computer has: the user has to connect again.</summary>
public sealed class GoogleSignInException : IOException
{
    public GoogleSignInException(string message) : base(message) { }
}

/// <summary>
/// Signing in as Google documents it for desktop programs: the user's own browser, an answer on a loopback port that only this
/// computer can reach, and PKCE, so the answer is useless to anyone who did not start the request. The only permission asked for
/// is the application's own hidden folder in the Drive: nothing else of the user's can be seen.
/// </summary>
public sealed class GoogleAuth
{
    public const string Scope = "https://www.googleapis.com/auth/drive.appdata";
    private const string AuthorizeUrl = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenUrl = "https://oauth2.googleapis.com/token";

    private readonly HttpClient _http;

    public GoogleAuth(HttpClient http) => _http = http;

    /// <summary>Opens the browser, waits for the answer and returns the account (not saved yet).</summary>
    /// <param name="openBrowser">Shows the address to the user.</param>
    /// <exception cref="GoogleSignInException">Refused, or the permission was not granted.</exception>
    /// <exception cref="OperationCanceledException">Cancelled, or no answer in time.</exception>
    public async Task<GoogleAccount> SignInAsync(GoogleClient client, Action<Uri> openBrowser, CancellationToken cancel)
    {
        string verifier = Random(64);
        string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        string state = Random(24);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            string redirect = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
            openBrowser(new Uri(AuthorizeUrl + "?" + Query(
                ("client_id", client.ClientId), ("redirect_uri", redirect), ("response_type", "code"), ("scope", Scope),
                ("code_challenge", challenge), ("code_challenge_method", "S256"), ("state", state))));

            string code = await WaitForCodeAsync(listener, state, cancel);
            return await Task.Run(() => Exchange(client, code, verifier, redirect), cancel);
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>A new access token. Blocks on the network: call off the UI thread.</summary>
    public (string Token, TimeSpan Lifetime) Refresh(GoogleAccount account)
    {
        var fields = new Dictionary<string, string>
        {
            ["client_id"] = account.ClientId,
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = account.RefreshToken,
        };
        if (account.ClientSecret.Length > 0) fields["client_secret"] = account.ClientSecret;
        using var answer = Post(fields);
        return (Text(answer, "access_token"), Lifetime(answer));
    }

    private GoogleAccount Exchange(GoogleClient client, string code, string verifier, string redirect)
    {
        var fields = new Dictionary<string, string>
        {
            ["client_id"] = client.ClientId,
            ["code"] = code,
            ["code_verifier"] = verifier,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirect,
        };
        if (client.ClientSecret.Length > 0) fields["client_secret"] = client.ClientSecret;
        using var answer = Post(fields);

        // The user may untick a permission on Google's page.
        if (!Text(answer, "scope").Split(' ').Contains(Scope))
            throw new GoogleSignInException("A permissão para a pasta do Apparatus no Drive não foi marcada. Conecte de novo e marque-a.");
        string refresh = Text(answer, "refresh_token");
        if (refresh.Length == 0) throw new GoogleSignInException("O Google não devolveu um acesso permanente. Conecte de novo.");
        return new GoogleAccount(client.ClientId, client.ClientSecret, refresh, "");
    }

    private JsonDocument Post(Dictionary<string, string> fields)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, TokenUrl) { Content = new FormUrlEncodedContent(fields) };
            using var response = _http.Send(request);
            using var body = response.Content.ReadAsStream();
            var document = JsonDocument.Parse(body);
            if (response.IsSuccessStatusCode) return document;

            // Only the error code is kept: the body of a token answer is not something to log.
            string error = Text(document, "error");
            document.Dispose();
            if (error is "invalid_grant")
                throw new GoogleSignInException("O acesso ao Google Drive expirou ou foi revogado. Conecte de novo.");
            if (error is "invalid_client" or "unauthorized_client")
                throw new GoogleSignInException("O Google não reconhece a credencial do aplicativo. Confira o arquivo e conecte de novo.");
            throw new IOException($"O Google recusou o pedido ({(int)response.StatusCode}{(error.Length > 0 ? ", " + error : "")}).");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new IOException("Não foi possível falar com o Google. Confira a conexão.", ex);
        }
    }

    // ------------------------------------------------------------- loopback

    /// <summary>Waits for the browser to come back. Anything else that reaches the port is turned away.</summary>
    private static async Task<string> WaitForCodeAsync(TcpListener listener, string state, CancellationToken cancel)
    {
        while (true)
        {
            using var connection = await listener.AcceptTcpClientAsync(cancel);
            var stream = connection.GetStream();
            Dictionary<string, string> query;
            try
            {
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                patience.CancelAfter(TimeSpan.FromSeconds(10));
                query = await ReadQueryAsync(stream, patience.Token);
            }
            catch (Exception ex) when (ex is IOException || (ex is OperationCanceledException && !cancel.IsCancellationRequested))
            {
                continue;   // a connection that says nothing (browsers open spare ones)
            }

            if (!query.TryGetValue("state", out var got) || got != state)
            {
                await AnswerAsync(stream, "404 Not Found", "Nada aqui.", cancel);
                continue;
            }
            if (query.TryGetValue("code", out var code) && code.Length > 0)
            {
                await AnswerAsync(stream, "200 OK", "Pronto. Pode fechar esta aba e voltar ao Apparatus.", cancel);
                return code;
            }
            await AnswerAsync(stream, "200 OK", "O acesso não foi concedido. Pode fechar esta aba.", cancel);
            throw new GoogleSignInException("O acesso não foi concedido no Google.");
        }
    }

    private static async Task<Dictionary<string, string>> ReadQueryAsync(NetworkStream stream, CancellationToken cancel)
    {
        var buffer = new byte[8192];
        int length = 0;
        while (length < buffer.Length && Array.IndexOf(buffer, (byte)'\n', 0, length) < 0)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(length), cancel);
            if (read == 0) break;
            length += read;
        }

        var query = new Dictionary<string, string>();
        var parts = Encoding.ASCII.GetString(buffer, 0, length).Split('\n')[0].Split(' ');
        if (parts.Length < 2 || parts[1].IndexOf('?') is not (>= 0 and var mark)) return query;
        foreach (var pair in parts[1][(mark + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var halves = pair.Split('=', 2);
            query[Uri.UnescapeDataString(halves[0])] = halves.Length > 1 ? Uri.UnescapeDataString(halves[1]) : "";
        }
        return query;
    }

    private static async Task AnswerAsync(NetworkStream stream, string status, string text, CancellationToken cancel)
    {
        var body = Encoding.UTF8.GetBytes($"<!doctype html><meta charset=\"utf-8\"><title>Apparatus</title><p style=\"font:16px sans-serif\">{text}</p>");
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        try
        {
            await stream.WriteAsync(head, cancel);
            await stream.WriteAsync(body, cancel);
        }
        catch (IOException)
        {
            // the browser went away; the answer was only a courtesy
        }
    }

    // ------------------------------------------------------------- helpers

    private static string Text(JsonDocument document, string name) =>
        document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? "" : "";

    private static TimeSpan Lifetime(JsonDocument document) =>
        document.RootElement.TryGetProperty("expires_in", out var v) && v.TryGetInt32(out var seconds)
            ? TimeSpan.FromSeconds(seconds) : TimeSpan.FromMinutes(30);

    private static string Query(params (string Name, string Value)[] pairs) =>
        string.Join("&", pairs.Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value)}"));

    private static string Random(int bytes) => Base64Url(RandomNumberGenerator.GetBytes(bytes));

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
