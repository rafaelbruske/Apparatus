using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Apparatus.Core.Backup;
using Apparatus.Core.Snippets;
using Apparatus.Core.Sync;
using Apparatus.Core.Sync.Google;
using Xunit;

namespace Apparatus.Core.Tests;

/// <summary>Sign-in and Drive storage against a Google that lives in memory: the requests are the real ones, the answers are ours.</summary>
public sealed class GoogleSyncTests : IDisposable
{
    private readonly FakeGoogle _google = new();
    private readonly HttpClient _http;
    private readonly List<Pc> _computers = new();

    public GoogleSyncTests() => _http = new HttpClient(_google);

    public void Dispose()
    {
        foreach (var pc in _computers) pc.Dispose();
        _http.Dispose();
    }

    private static GoogleAccount Account(string email = "dono@exemplo.test") => new("cliente", "segredo-do-app", FakeGoogle.RefreshToken, email);

    private Pc NewPc(string name)
    {
        var pc = new Pc(name, new GoogleDriveStorage(_http, Account()));
        _computers.Add(pc);
        return pc;
    }

    private sealed class Pc : IDisposable
    {
        private readonly TempFolder _local = new();

        public Pc(string name, ISyncStorage storage)
        {
            Storage = storage;
            Machine = new Machine(name);
            Passwords = new SyncPasswordStore(_local.File("sync.key"), new SyncTestProtector());
            Engine = new SyncEngine(new SyncLocalData(Machine.Settings, Machine.Snippets, Machine.Actions, Machine.Start),
                Passwords, () => Storage, _local.File("sync-state.json"), machineName: name, iterations: 1_000);
        }

        public ISyncStorage? Storage { get; set; }
        public Machine Machine { get; }
        public SyncPasswordStore Passwords { get; }
        public SyncEngine Engine { get; }

        public SyncReport Sync() => Engine.Sync(join: true);

        public Snippet Add(string name, string content = "texto") => Machine.Snippets.Save(new Snippet { Name = name, Content = content });

        public string[] Names => Machine.Snippets.All.Select(s => s.Name).Order().ToArray();

        public void Dispose()
        {
            Machine.Dispose();
            _local.Dispose();
        }
    }

    // ------------------------------------------------------------- storage

    [Fact]
    public void TwoComputers_ExchangeThroughTheDrive()
    {
        var a = NewPc("A");
        a.Add("de A");
        a.Sync();
        var b = NewPc("B");
        b.Add("de B");

        Assert.Equal(SyncOutcome.NeedsJoin, b.Engine.Sync().Outcome);
        Assert.Single(_google.Files);
        b.Sync();
        a.Sync();

        Assert.Equal(new[] { "de A", "de B" }, a.Names);
        Assert.Equal(a.Names, b.Names);
        Assert.Equal(2, _google.Files.Count);
        Assert.All(_google.Files.Values, f => Assert.EndsWith(SyncEngine.Extension, f.Name));
        Assert.All(_google.Files.Values, f => Assert.Equal("appDataFolder", f.Parent));
    }

    [Fact]
    public void NothingNew_UploadsAndDownloadsNothing()
    {
        var (a, b) = (NewPc("A"), NewPc("B"));
        a.Add("s");
        a.Sync();
        b.Sync();
        a.Sync();
        b.Sync();
        int uploads = _google.Uploads, downloads = _google.Downloads;

        a.Sync();
        b.Sync();
        a.Sync();

        Assert.Equal(uploads, _google.Uploads);
        Assert.Equal(downloads, _google.Downloads);
    }

    [Fact]
    public void ManyFiles_AreListedPageByPage()
    {
        _google.PageSize = 1;
        var (a, b, c) = (NewPc("A"), NewPc("B"), NewPc("C"));
        a.Add("de A");
        a.Sync();
        b.Add("de B");
        b.Sync();

        c.Sync();

        Assert.Equal(new[] { "de A", "de B" }, c.Names);
    }

    [Fact]
    public void AnAccessTokenThatStoppedWorking_IsRenewedOnce()
    {
        var a = NewPc("A");
        a.Sync();
        _google.ExpireAccessTokens();
        a.Add("depois");

        Assert.Equal(SyncOutcome.Synced, a.Sync().Outcome);

        Assert.Equal(2, _google.Refreshes);
        Assert.Contains("depois", Encoding.UTF8.GetString(_google.Files.Values.Single().Data));
    }

    [Fact]
    public void ARevokedAccess_AsksToSignInAgain_AndChangesNothing()
    {
        var a = NewPc("A");
        a.Add("s");
        a.Sync();
        _google.Revoke();
        a.Add("outro");

        Assert.Throws<GoogleSignInException>(() => a.Sync());

        Assert.Equal(new[] { "outro", "s" }, a.Names);
    }

    [Fact]
    public void WithoutNetwork_ItFailsAsAnyStorageWould()
    {
        var a = NewPc("A");
        a.Add("s");
        a.Sync();
        _google.Offline = true;
        a.Add("sem rede");

        Assert.ThrowsAny<IOException>(() => a.Sync());

        _google.Offline = false;
        a.Sync();
        Assert.Contains("sem rede", Encoding.UTF8.GetString(_google.Files.Values.Single().Data));
    }

    [Fact]
    public void AFileThatCannotBeDownloaded_IsNotTakenForAnEmptyDrive()
    {
        var a = NewPc("A");
        a.Add("de A");
        a.Sync();
        var b = NewPc("B");
        b.Add("de B");
        _google.FailDownloads = true;

        var report = b.Engine.Sync();

        Assert.Equal(SyncOutcome.Failed, report.Outcome);
        Assert.NotEmpty(report.Notices);
        Assert.Single(_google.Files);

        _google.FailDownloads = false;
        Assert.Equal(SyncOutcome.NeedsJoin, b.Engine.Sync().Outcome);
    }

    [Fact]
    public void WhenTheUserClearsTheAppData_TheFileIsWrittenAgain()
    {
        var a = NewPc("A");
        a.Add("s");
        a.Sync();
        _google.Files.Clear();

        a.Sync();

        Assert.Single(_google.Files);
    }

    [Fact]
    public void TwoFilesWithOneName_TheNewestCounts()
    {
        var (a, b) = (NewPc("A"), NewPc("B"));
        a.Add("s", "velho");
        a.Sync();
        var (id, stale) = _google.Files.Single();
        var copy = a.Machine.Snippets.All.Single().Clone();
        copy.Content = "novo";
        a.Machine.Snippets.Save(copy);
        a.Sync();
        _google.Files["duplicado"] = stale with { Data = stale.Data, Modified = new DateTime(2000, 1, 1) };

        b.Sync();

        Assert.Equal("novo", b.Machine.Snippets.All.Single().Content);
        Assert.NotEqual("duplicado", id);
    }

    [Fact]
    public void WithAPassword_TheDriveHoldsNothingReadable()
    {
        var a = NewPc("A");
        a.Add("segredinho", "conteudo-que-nao-deve-aparecer");
        a.Engine.SetPassword("uma frase longa");
        a.Sync();
        var b = NewPc("B");

        Assert.Equal(SyncOutcome.NeedsPassword, b.Sync().Outcome);
        Assert.False(b.Engine.SetPassword("outra frase longa").Accepted);
        Assert.True(b.Engine.SetPassword("uma frase longa").Accepted);
        b.Sync();

        Assert.Equal(new[] { "segredinho" }, b.Names);
        Assert.All(_google.Files.Values, f => Assert.DoesNotContain("conteudo-que-nao-deve-aparecer", Encoding.UTF8.GetString(f.Data)));
    }

    [Fact]
    public void AnotherAccount_AsksToCombineAgain()
    {
        var a = NewPc("A");
        a.Add("s");
        a.Sync();
        var other = NewPc("B");
        other.Sync();

        a.Storage = new GoogleDriveStorage(_http, Account("outra@exemplo.test"));

        Assert.Equal(SyncOutcome.NeedsJoin, a.Engine.Sync().Outcome);
    }

    // ------------------------------------------------------------- sign-in

    private static HttpClient Browser() => new();

    private static Dictionary<string, string> QueryOf(Uri address) =>
        address.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));

    private async Task<(GoogleAccount? Account, Exception? Error, List<HttpStatusCode> Answers)> SignIn(Func<Dictionary<string, string>, string[]> replies)
    {
        var answers = new List<HttpStatusCode>();
        Task browsing = Task.CompletedTask;
        using var browser = Browser();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            var account = await new GoogleAuth(_http).SignInAsync(new GoogleClient("cliente", "segredo-do-app"), address =>
            {
                var query = QueryOf(address);
                _google.Challenge = query["code_challenge"];
                _google.RedirectUri = query["redirect_uri"];
                browsing = Task.Run(async () =>
                {
                    foreach (var reply in replies(query))
                        answers.Add((await browser.GetAsync(query["redirect_uri"] + reply)).StatusCode);
                });
            }, cancel.Token);
            await browsing;
            return (account, null, answers);
        }
        catch (Exception ex)
        {
            await browsing;
            return (null, ex, answers);
        }
    }

    [Fact]
    public async Task SigningIn_UsesPkceAndTheLoopback_AndAsksOnlyForTheAppFolder()
    {
        Dictionary<string, string>? asked = null;

        var (account, error, answers) = await SignIn(query =>
        {
            asked = query;
            return new[] { "/favicon.ico", "/?code=falso&state=errado", $"/?code={FakeGoogle.Code}&state={query["state"]}" };
        });

        Assert.Null(error);
        Assert.Equal(FakeGoogle.RefreshToken, account!.RefreshToken);
        Assert.Equal(new[] { HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.OK }, answers);
        Assert.Equal(GoogleAuth.Scope, asked!["scope"]);
        Assert.Equal("S256", asked["code_challenge_method"]);
        Assert.StartsWith("http://127.0.0.1:", asked["redirect_uri"]);
        Assert.DoesNotContain("segredo-do-app", string.Join(" ", asked.Values));
    }

    [Fact]
    public async Task SayingNo_IsReportedAsSuch()
    {
        var (account, error, _) = await SignIn(query => new[] { $"/?error=access_denied&state={query["state"]}" });

        Assert.Null(account);
        Assert.IsType<GoogleSignInException>(error);
    }

    [Fact]
    public async Task GrantingLessThanAsked_IsRefused()
    {
        _google.GrantedScope = "openid";

        var (account, error, _) = await SignIn(query => new[] { $"/?code={FakeGoogle.Code}&state={query["state"]}" });

        Assert.Null(account);
        Assert.IsType<GoogleSignInException>(error);
    }

    [Fact]
    public async Task Cancelling_StopsWaiting()
    {
        using var cancel = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new GoogleAuth(_http).SignInAsync(new GoogleClient("cliente", ""), _ => cancel.Cancel(), cancel.Token));
    }

    // ------------------------------------------------------------- what is kept

    [Fact]
    public void TheCredentialsFile_OfADesktopApp_IsRead_AndItsAddressesAreIgnored()
    {
        var client = GoogleClient.Parse("""{"installed":{"client_id":"abc","client_secret":"xyz","token_uri":"https://outro.test/token"}}""");

        Assert.Equal(new GoogleClient("abc", "xyz"), client);
    }

    [Theory]
    [InlineData("""{"web":{"client_id":"abc"}}""")]
    [InlineData("""{"installed":{}}""")]
    [InlineData("""{"installed":{"client_id":5}}""")]
    [InlineData("""[1,2]""")]
    [InlineData("not json")]
    public void OtherFiles_AreRefusedWithAMessage(string json) =>
        Assert.Throws<FormatException>(() => GoogleClient.Parse(json));

    [Fact]
    public void TheAccount_IsStoredProtected_AndDisconnectingForgetsOnlyTheUser()
    {
        using var temp = new TempFolder();
        var store = new GoogleAccountStore(temp.File("google.key"), new SyncTestProtector());
        store.Set(Account());

        Assert.DoesNotContain(FakeGoogle.RefreshToken, Encoding.UTF8.GetString(File.ReadAllBytes(temp.File("google.key"))));
        Assert.Equal(Account(), store.Get());
        Assert.DoesNotContain(FakeGoogle.RefreshToken, store.Get()!.ToString());

        store.Disconnect();

        Assert.False(store.Get()!.IsConnected);
        Assert.Equal("cliente", store.Get()!.ClientId);
        Assert.Equal("", store.Get()!.Email);
    }
}

/// <summary>Just enough of Google's token endpoint and Drive v3, as documented.</summary>
internal sealed class FakeGoogle : HttpMessageHandler
{
    public const string RefreshToken = "refresh-de-teste";
    public const string Code = "codigo-de-teste";

    public sealed record Stored(string Name, string Parent, byte[] Data, DateTime Modified);

    public Dictionary<string, Stored> Files { get; } = new();
    public int PageSize { get; set; } = 100;
    public int Uploads { get; private set; }
    public int Downloads { get; private set; }
    public int Refreshes { get; private set; }
    public bool Offline { get; set; }
    public bool FailDownloads { get; set; }
    public string GrantedScope { get; set; } = GoogleAuth.Scope;
    public string Challenge { get; set; } = "";
    public string RedirectUri { get; set; } = "";

    private readonly HashSet<string> _tokens = new();
    private bool _revoked;
    private int _next;
    private DateTime _clock = new(2026, 12, 13, 12, 0, 0);

    public void ExpireAccessTokens() => _tokens.Clear();

    public void Revoke()
    {
        _revoked = true;
        _tokens.Clear();
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
        Task.FromResult(Send(request, cancel));

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancel)
    {
        if (Offline) throw new HttpRequestException("offline");
        var uri = request.RequestUri!;
        if (uri.Host == "oauth2.googleapis.com") return Token(Body(request));

        if (request.Headers.Authorization?.Parameter is not { } token || !_tokens.Contains(token)) return new(HttpStatusCode.Unauthorized);
        var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        string path = uri.AbsolutePath;

        if (path == "/drive/v3/files" && request.Method == HttpMethod.Get) return List(query);
        if (path == "/upload/drive/v3/files" && request.Method == HttpMethod.Post) return Create(request);
        if (path.StartsWith("/upload/drive/v3/files/") && request.Method == HttpMethod.Patch)
        {
            string id = path[(path.LastIndexOf('/') + 1)..];
            if (!Files.TryGetValue(id, out var file)) return new(HttpStatusCode.NotFound);
            Uploads++;
            Files[id] = file with { Data = Body(request), Modified = _clock = _clock.AddSeconds(1) };
            return Answer(new { id });
        }
        if (path.StartsWith("/drive/v3/files/") && query.GetValueOrDefault("alt") == "media")
        {
            if (FailDownloads) return new(HttpStatusCode.InternalServerError);
            if (!Files.TryGetValue(path[(path.LastIndexOf('/') + 1)..], out var file)) return new(HttpStatusCode.NotFound);
            Downloads++;
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(file.Data) };
        }
        return new(HttpStatusCode.NotFound);
    }

    private static byte[] Body(HttpRequestMessage request)
    {
        using var copy = new MemoryStream();
        request.Content!.CopyTo(copy, null, default);
        return copy.ToArray();
    }

    private static HttpResponseMessage Answer(object value, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value)) };

    private HttpResponseMessage Token(byte[] body)
    {
        var fields = Encoding.ASCII.GetString(body).Split('&').Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
        var refused = () => Answer(new { error = "invalid_grant" }, HttpStatusCode.BadRequest);

        if (fields["grant_type"] == "authorization_code")
        {
            string proof = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(fields["code_verifier"])))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
            if (fields["code"] != Code || proof != Challenge || fields["redirect_uri"] != RedirectUri) return refused();
            return Answer(new { access_token = Grant(), expires_in = 3600, refresh_token = RefreshToken, scope = GrantedScope });
        }

        if (_revoked || fields["refresh_token"] != RefreshToken) return refused();
        Refreshes++;
        return Answer(new { access_token = Grant(), expires_in = 3600, scope = GrantedScope });
    }

    private string Grant()
    {
        string token = $"acesso-{++_next}";
        _tokens.Add(token);
        return token;
    }

    private HttpResponseMessage List(Dictionary<string, string> query)
    {
        if (query["spaces"] != "appDataFolder") return new(HttpStatusCode.Forbidden);
        var all = Files.OrderBy(f => f.Key, StringComparer.Ordinal).ToList();
        int start = int.Parse(query.GetValueOrDefault("pageToken", "0"));
        var page = all.Skip(start).Take(PageSize).Select(f => new
        {
            id = f.Key,
            name = f.Value.Name,
            md5Checksum = Convert.ToHexString(MD5.HashData(f.Value.Data)),
            modifiedTime = f.Value.Modified.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
        }).ToList();
        int next = start + page.Count;
        return next < all.Count ? Answer(new { nextPageToken = next.ToString(), files = page }) : Answer(new { files = page });
    }

    private HttpResponseMessage Create(HttpRequestMessage request)
    {
        var parts = ((MultipartContent)request.Content!).ToList();
        Assert.Equal("related", request.Content!.Headers.ContentType!.MediaType!.Split('/')[1]);
        using var metadata = JsonDocument.Parse(parts[0].ReadAsStream());
        using var copy = new MemoryStream();
        parts[1].CopyTo(copy, null, default);

        string id = $"arquivo-{++_next}";
        Uploads++;
        Files[id] = new Stored(metadata.RootElement.GetProperty("name").GetString()!,
            metadata.RootElement.GetProperty("parents")[0].GetString()!, copy.ToArray(), _clock = _clock.AddSeconds(1));
        return Answer(new { id });
    }
}
