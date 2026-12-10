using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Apparatus.Core.Extensions;

namespace Apparatus.Core.Tests;

[Collection(PowerShellCollection.Name)]
public sealed class ExtensionFilesTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly List<ExtensionHost> _hosts = new();

    private string Mine => Path.Combine(_dir.Path, "mine");
    private string Theirs => Path.Combine(_dir.Path, "theirs");
    private static string Bundled => Path.Combine(AppContext.BaseDirectory, "Samples");

    public void Dispose()
    {
        foreach (var host in _hosts) host.Dispose();
        _dir.Dispose();
    }

    private static ExtensionManifest Make(string root, string folder, string id, string script = "# empty")
    {
        string path = Path.Combine(root, folder);
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "extension.json"), $$"""{"id":"{{id}}","name":"{{id}}","command":"powershell.exe","keyword":"{{id}}"}""");
        File.WriteAllText(Path.Combine(path, "main.ps1"), script);
        return ExtensionManifest.Load(path);
    }

    private string Zip(string name, params (string Entry, string Content)[] entries)
    {
        string path = Path.Combine(_dir.Path, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entry, content) in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
            writer.Write(content);
        }
        return path;
    }

    private static string Manifest(string id) => $$"""{"id":"{{id}}","name":"{{id}}","command":"powershell.exe"}""";

    // ------------------------------------------------------------- changed from the original

    [Fact]
    public void ACopyJustInstalled_IsNotChanged()
    {
        var original = Make(Theirs, "a", "aa", "linha um\nlinha dois");

        Assert.False(ExtensionFiles.DiffersFromOriginal(ExtensionFiles.Install(original, Mine), original));
    }

    [Fact]
    public void EditingOrRemovingAFile_IsAChange_AndInstallingAgainUndoesIt()
    {
        var original = Make(Theirs, "a", "aa", "original");
        var copy = ExtensionFiles.Install(original, Mine);
        string script = Path.Combine(copy.Folder, "main.ps1");

        File.WriteAllText(script, "mudado");
        Assert.True(ExtensionFiles.DiffersFromOriginal(copy, original));

        File.Delete(script);
        Assert.True(ExtensionFiles.DiffersFromOriginal(copy, original));

        Assert.False(ExtensionFiles.DiffersFromOriginal(ExtensionFiles.Install(original, Mine), original));
    }

    [Fact]
    public void ExtraFilesAndLineEndings_AreNotAChange()
    {
        var original = Make(Theirs, "a", "aa", "linha um\nlinha dois\n");
        var copy = ExtensionFiles.Install(original, Mine);

        File.WriteAllText(Path.Combine(copy.Folder, "config.txt"), "meu");
        File.WriteAllText(Path.Combine(copy.Folder, "main.ps1"), "linha um\r\nlinha dois\r\n");

        Assert.False(ExtensionFiles.DiffersFromOriginal(copy, original));
    }

    // ------------------------------------------------------------- share and import

    [Fact]
    public void AnExportedExtension_ArrivesWholeOnTheOtherSide()
    {
        var original = Make(Mine, "conversor", "conversor", "Write-Host 'olá'");
        Directory.CreateDirectory(Path.Combine(original.Folder, "dados"));
        File.WriteAllText(Path.Combine(original.Folder, "dados", "tabela.txt"), "abc");
        string file = Path.Combine(_dir.Path, "out", "conversor.zip");

        ExtensionFiles.Export(original, file);
        using var bundle = ExtensionFiles.Open(file);
        var installed = ExtensionFiles.Install(bundle.Extensions.Single(), Theirs);

        Assert.Equal(Path.Combine(Theirs, "conversor"), installed.Folder);
        Assert.Equal("Write-Host 'olá'", File.ReadAllText(Path.Combine(installed.Folder, "main.ps1")));
        Assert.Equal("abc", File.ReadAllText(Path.Combine(installed.Folder, "dados", "tabela.txt")));
    }

    [Fact]
    public void ExportingAgain_ReplacesTheFile()
    {
        var extension = Make(Mine, "a", "aa");
        string file = Path.Combine(_dir.Path, "aa.zip");

        ExtensionFiles.Export(extension, file);
        ExtensionFiles.Export(extension, file);

        using var bundle = ExtensionFiles.Open(file);
        Assert.Equal("aa", bundle.Extensions.Single().Id);
    }

    [Fact]
    public void AZip_MayHoldTheExtensionAtItsRoot()
    {
        using var bundle = ExtensionFiles.Open(Zip("root.zip", ("extension.json", Manifest("solta")), ("main.ps1", "")));

        Assert.Equal("solta", bundle.Extensions.Single().Id);
    }

    [Fact]
    public void AZip_MayHoldSeveralExtensions()
    {
        using var bundle = ExtensionFiles.Open(Zip("two.zip", ("um/extension.json", Manifest("um")), (@"dois\extension.json", Manifest("dois"))));

        Assert.Equal(new[] { "dois", "um" }, bundle.Extensions.Select(m => m.Id).OrderBy(id => id));
    }

    [Fact]
    public void ClosingTheBundle_RemovesWhatWasUnpacked()
    {
        var bundle = ExtensionFiles.Open(Zip("x.zip", ("extension.json", Manifest("xx"))));
        string unpacked = bundle.Extensions.Single().Folder;

        bundle.Dispose();

        Assert.False(Directory.Exists(unpacked));
    }

    [Theory]
    [InlineData("readme.txt", "nothing here")]
    [InlineData("extension.json", "{ \"id\": \"sem-nome\" }")]
    public void AZipWithoutAGoodExtension_IsRefused(string entry, string content) =>
        Assert.Throws<ExtensionManifestException>(() => ExtensionFiles.Open(Zip("bad.zip", (entry, content))));

    [Fact]
    public void AFileThatIsNotAZip_IsRefused()
    {
        string file = Path.Combine(_dir.Path, "fake.zip");
        File.WriteAllText(file, "this is not a zip");

        Assert.Contains(".zip", Assert.Throws<ExtensionManifestException>(() => ExtensionFiles.Open(file)).Message);
    }

    [Theory]
    [InlineData("../apparatus-escaped.txt")]
    [InlineData(@"..\apparatus-escaped.txt")]
    [InlineData("a/../../apparatus-escaped.txt")]
    public void AnEntryPointingOutsideTheFolder_IsRefused(string entry)
    {
        string outside = Path.Combine(Path.GetTempPath(), "apparatus-escaped.txt");
        File.Delete(outside);

        Assert.Throws<ExtensionManifestException>(() => ExtensionFiles.Open(Zip("evil.zip", ("extension.json", Manifest("evil")), (entry, "x"))));

        Assert.False(File.Exists(outside));
    }

    // ------------------------------------------------------------- install

    [Fact]
    public void InstallingOverTheSameId_UpdatesThatFolder_AndKeepsFilesOfTheUser()
    {
        var old = Make(Mine, "pasta-com-outro-nome", "conv", "old");
        File.WriteAllText(Path.Combine(old.Folder, "config.txt"), "minha configuração");
        var update = Make(Theirs, "conv", "conv", "new");

        var installed = ExtensionFiles.Install(update, Mine);

        Assert.Equal(old.Folder, installed.Folder);
        Assert.Equal("new", File.ReadAllText(Path.Combine(installed.Folder, "main.ps1")));
        Assert.Equal("minha configuração", File.ReadAllText(Path.Combine(installed.Folder, "config.txt")));
        Assert.Single(ExtensionFiles.Find(Mine));
    }

    [Fact]
    public void AFolderTakenByAnotherExtension_IsNotOverwritten()
    {
        Make(Mine, "conv", "outra", "keep me");

        var installed = ExtensionFiles.Install(Make(Theirs, "conv", "conv", "new"), Mine);

        Assert.Equal(Path.Combine(Mine, "conv-2"), installed.Folder);
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(Mine, "conv", "main.ps1")));
    }

    // ------------------------------------------------------------- create

    [Fact]
    public void ANewExtension_GetsAnIdFromItsName()
    {
        var first = ExtensionFiles.Create(Mine, "  Conversão de Datas! ", "datas");
        var second = ExtensionFiles.Create(Mine, "Conversão de datas", "datas2");

        Assert.Equal("conversao-de-datas", first.Id);
        Assert.Equal("Conversão de Datas!", first.Name);
        Assert.Equal("conversao-de-datas-2", second.Id);
    }

    [Theory]
    [InlineData("", "abc")]
    [InlineData("Nome", "")]
    [InlineData("Nome", "duas palavras")]
    public void ANewExtension_NeedsANameAndAOneWordKeyword(string name, string keyword)
    {
        Assert.Throws<ExtensionManifestException>(() => ExtensionFiles.Create(Mine, name, keyword));

        Assert.Empty(ExtensionFiles.Find(Mine));
    }

    [Fact]
    public void AKeywordInUse_IsRefused()
    {
        ExtensionFiles.Create(Mine, "Primeira", "abc");

        Assert.Throws<ExtensionManifestException>(() => ExtensionFiles.Create(Mine, "Segunda", "ABC"));
    }

    [Fact]
    public async Task ANewExtension_WorksAsCreated()
    {
        var created = ExtensionFiles.Create(Mine, "Minha primeira", "minha");

        var results = await Ask(Mine, created.Id, "ação");

        Assert.Contains(results, r => r.Title == "AÇÃO" && r.Action is { Type: "insert", Text: "AÇÃO" });   // accents survive
        Assert.Contains(results, r => r.Action!.Type == "open");
    }

    // ------------------------------------------------------------- bundled

    [Fact]
    public void TheAppShipsTheseExtensions() =>
        Assert.Equal(new[] { "cnpj-teste", "consulta-cep", "cpf-teste", "hello-powershell", "portas-em-uso" },
            ExtensionFiles.Find(Bundled).Select(m => m.Id).OrderBy(id => id));

    [Fact]
    public async Task TheCpfExtension_GeneratesAndChecksNumbers()
    {
        ExtensionFiles.Install(ExtensionFiles.Find(Bundled).Single(m => m.Id == "cpf-teste"), Mine);

        var generated = await Ask(Mine, "cpf-teste", "");
        Assert.Matches(new Regex(@"^\d{3}\.\d{3}\.\d{3}-\d{2}$"), generated[0].Title);
        Assert.Contains("válido", (await Ask(Mine, "cpf-teste", generated[0].Title))[0].Subtitle);
        Assert.Equal("insert", (await Ask(Mine, "cpf-teste", "529.982.247-25"))[0].Action!.Type);
        Assert.Contains("não é", (await Ask(Mine, "cpf-teste", "529.982.247-24"))[0].Title);
        Assert.Contains("não é", (await Ask(Mine, "cpf-teste", "111.111.111-11"))[0].Title);
    }

    [Fact]
    public async Task TheCnpjExtension_KnowsTheNumericAndTheAlphanumericForm()
    {
        ExtensionFiles.Install(ExtensionFiles.Find(Bundled).Single(m => m.Id == "cnpj-teste"), Mine);

        var generated = await Ask(Mine, "cnpj-teste", "");
        Assert.Equal(4, generated.Count);
        foreach (var result in generated)
            Assert.Equal("insert", (await Ask(Mine, "cnpj-teste", result.Title))[0].Action!.Type);
        Assert.Equal("insert", (await Ask(Mine, "cnpj-teste", "11.222.333/0001-81"))[0].Action!.Type);
        Assert.Equal("insert", (await Ask(Mine, "cnpj-teste", "12.ABC.345/01DE-35"))[0].Action!.Type);   // the Receita Federal example
        Assert.Contains("não é", (await Ask(Mine, "cnpj-teste", "12.ABC.345/01DE-36"))[0].Title);
    }

    [Fact]
    public async Task TheCepExtension_TurnsTheAnswerIntoAnAddress()
    {
        // A local server stands in for ViaCEP: the test must not depend on the internet.
        int port = FreePort();
        using var server = new HttpListener();
        server.Prefixes.Add($"http://localhost:{port}/");
        server.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                HttpListenerContext context;
                try { context = await server.GetContextAsync(); }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
                var body = Encoding.UTF8.GetBytes(context.Request.Url!.AbsolutePath == "/ws/01001000/json/"
                    ? """{"cep":"01001-000","logradouro":"Praça da Sé","bairro":"Sé","localidade":"São Paulo","uf":"SP","ibge":"3550308"}"""
                    : """{"erro":"true"}""");
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.OutputStream.WriteAsync(body);
                context.Response.Close();
            }
        });
        var installed = ExtensionFiles.Install(ExtensionFiles.Find(Bundled).Single(m => m.Id == "consulta-cep"), Mine);
        string json = Path.Combine(installed.Folder, "extension.json");
        File.WriteAllText(json, File.ReadAllText(json).Replace("\"main.ps1\"", $"\"main.ps1\", \"-Servidor\", \"http://localhost:{port}\""));

        Assert.Contains("8 números", (await Ask(Mine, "consulta-cep", "0100"))[0].Title);
        var found = await Ask(Mine, "consulta-cep", "01001-000");
        Assert.Equal("Praça da Sé, Sé, São Paulo - SP", found[0].Title);
        Assert.Equal("Praça da Sé, Sé, São Paulo - SP, 01001-000", found[0].Action!.Text);
        Assert.Contains(found, r => r.Title == "3550308");
        Assert.Contains("não encontrado", (await Ask(Mine, "consulta-cep", "99999999"))[0].Title);
    }

    [Fact]
    public async Task ThePortExtension_SaysWhichProgramUsesAPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            ExtensionFiles.Install(ExtensionFiles.Find(Bundled).Single(m => m.Id == "portas-em-uso"), Mine);

            var results = await Ask(Mine, "portas-em-uso", port.ToString());
            Assert.StartsWith($"Porta {port}  ·  ", results[0].Title);
            Assert.Equal($"taskkill /PID {Environment.ProcessId} /F", results[0].Action!.Text);
            Assert.Contains(results, r => r.Action!.Target == $"http://localhost:{port}");

            string me = System.Diagnostics.Process.GetCurrentProcess().ProcessName;
            Assert.Contains(await Ask(Mine, "portas-em-uso", me), r => r.Title.StartsWith($"Porta {port}  ·  "));
            Assert.Contains("não existe", (await Ask(Mine, "portas-em-uso", "70000"))[0].Title);
        }
        finally { listener.Stop(); }
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private ExtensionHost? _host;

    private async Task<IReadOnlyList<ExtResult>> Ask(string folder, string id, string query)
    {
        if (_host is null)
        {
            _host = new ExtensionHost(folder, () => new[] { id }, () => Array.Empty<string>(), (_, _) => { });
            _hosts.Add(_host);
        }
        var manifest = _host.List().Single(e => e.Manifest.Id == id).Manifest;
        // The first answer waits for PowerShell to start, which can be slow on a busy build machine.
        manifest.TimeoutMs = PowerShellWarmUp.AnswerLimitMs;
        return await _host.QueryAsync(manifest, query, manifest.Keyword, CancellationToken.None);
    }
}
