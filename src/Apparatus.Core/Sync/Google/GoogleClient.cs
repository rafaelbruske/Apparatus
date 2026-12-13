using System.Text.Json;

namespace Apparatus.Core.Sync.Google;

/// <summary>
/// The identity of the application at Google, from the credentials file that Google Cloud Console lets the owner download
/// (an OAuth client of the "Desktop app" type). It identifies the program, not the user; it is not kept in the repository.
/// </summary>
public sealed record GoogleClient(string ClientId, string ClientSecret)
{
    /// <summary>Reads the downloaded file. Only the identity is taken: the addresses written in it are ignored on purpose.</summary>
    /// <exception cref="FormatException">Not a credentials file of a desktop application.</exception>
    public static GoogleClient Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("web", out _))
                throw new FormatException("Essa credencial é de um aplicativo web. Crie uma do tipo “App para computador”.");
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("installed", out var installed))
            {
                string id = installed.TryGetProperty("client_id", out var i) ? i.GetString() ?? "" : "";
                string secret = installed.TryGetProperty("client_secret", out var s) ? s.GetString() ?? "" : "";
                if (id.Length > 0) return new(id, secret);
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // falls through to the message below
        }
        throw new FormatException("Este não é o arquivo de credenciais do Google (client_secret_….json).");
    }
}
