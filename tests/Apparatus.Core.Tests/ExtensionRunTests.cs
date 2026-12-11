using System.Text.Json;
using Apparatus.Core.Extensions;

namespace Apparatus.Core.Tests;

/// <summary>Running in the foreground, forms, and how an extension says that something did not work.</summary>
public class ExtensionFormTests
{
    private static ExtAction Form(params ExtField[] fields) => new() { Type = "form", Fields = fields.ToList() };

    [Theory]
    [InlineData(null, false)]
    [InlineData("background", false)]
    [InlineData("foreground", true)]
    [InlineData("Foreground", true)]
    public void Execution_IsInTheBackgroundUnlessTheManifestSaysOtherwise(string? execution, bool foreground)
    {
        var manifest = new ExtensionManifest { Id = "my-ext", Name = "x", Command = "x.exe" };
        if (execution is not null) manifest.Execution = execution;

        manifest.Validate();

        Assert.Equal(foreground, manifest.RunsInForeground);
    }

    [Fact]
    public void AnUnknownExecution_IsRejected()
    {
        var manifest = new ExtensionManifest { Id = "my-ext", Name = "x", Command = "x.exe", Execution = "janela" };

        Assert.Contains("execution", Assert.Throws<ExtensionManifestException>(() => manifest.Validate()).Message);
    }

    [Fact]
    public void AFormIsReadFromAResult()
    {
        var message = ExtMessage.Parse("""
            {"type":"results","results":[{"id":"senha","title":"Senha","action":{"type":"form","title":"Entrar","button":"Conectar",
             "fields":[{"id":"usuario","label":"Usuário","default":"SYSDBA"},{"id":"senha","type":"password"}]}}]}
            """.ReplaceLineEndings(""))!;

        var form = ExtForm.From(message.Results!.Single().Action!, "reserva");

        Assert.Equal("Entrar", form.Title);
        Assert.Equal("Conectar", form.Button);
        Assert.Equal(new[] { "usuario", "senha" }, form.Fields.Select(f => f.Id));
        Assert.Equal("text", form.Fields[0].Type);
        Assert.Equal("SYSDBA", form.Fields[0].Default);
        Assert.Equal("password", form.Fields[1].Type);
        Assert.Equal("senha", form.Fields[1].Label);   // without a label, the id is shown
    }

    [Fact]
    public void TitleAndButton_HaveDefaults()
    {
        var form = ExtForm.From(Form(new ExtField { Id = "a" }), "Nome da extensão");

        Assert.Equal("Nome da extensão", form.Title);
        Assert.Equal("OK", form.Button);
    }

    [Fact]
    public void FormsThatMakeNoSense_AreRejected()
    {
        Assert.Throws<InvalidOperationException>(() => ExtForm.From(Form(), "t"));
        Assert.Throws<InvalidOperationException>(() => ExtForm.From(Form(new ExtField()), "t"));
        Assert.Throws<InvalidOperationException>(() => ExtForm.From(Form(new ExtField { Id = "a" }, new ExtField { Id = "a" }), "t"));
        Assert.Throws<InvalidOperationException>(() => ExtForm.From(Form(new ExtField { Id = "a", Type = "arquivo" }), "t"));
        Assert.Throws<InvalidOperationException>(() => ExtForm.From(Form(new ExtField { Id = "a", Type = "choice" }), "t"));
        Assert.Throws<InvalidOperationException>(() =>
            ExtForm.From(Form(Enumerable.Range(0, ExtForm.MaxFields + 1).Select(i => new ExtField { Id = $"c{i}" }).ToArray()), "t"));
    }

    [Fact]
    public void TheFormSurvivesBeingStoredInAResult()
    {
        var payload = new ExtPayload { E = "x", R = "senha", A = Form(new ExtField { Id = "senha", Type = "password" }) };

        var back = ExtPayload.FromJson(payload.ToJson())!;

        Assert.Equal("password", back.ActionFor(secondary: false).Fields!.Single().Type);
    }

    [Fact]
    public void CtrlEnter_FallsBackToEnter_AndNoActionMeansCallback()
    {
        var copy = new ExtAction { Type = "copy" };

        Assert.Equal("copy", new ExtPayload { A = copy }.ActionFor(secondary: true).Type);
        Assert.Equal("open", new ExtPayload { A = copy, Alt = new ExtAction { Type = "open" } }.ActionFor(secondary: true).Type);
        Assert.Equal("callback", new ExtPayload().ActionFor(secondary: false).Type);
    }
}

[Collection(PowerShellCollection.Name)]
public class ExtensionOutcomeTests : IDisposable
{
    private readonly TempDir _dir = new();
    private ExtensionHost? _host;

    public void Dispose()
    {
        _host?.Dispose();
        _dir.Dispose();
    }

    private ExtensionHost Host(string script, string mode = "persistent", string execution = "foreground")
    {
        string folder = Path.Combine(_dir.Path, "ext");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "main.ps1"), script);
        File.WriteAllText(Path.Combine(folder, "extension.json"), JsonSerializer.Serialize(new
        {
            id = "ext", name = "Teste", command = "powershell.exe", mode, execution, timeoutMs = PowerShellWarmUp.AnswerLimitMs,
            args = new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", "main.ps1" },
        }));
        return _host = new ExtensionHost(_dir.Path, () => new[] { "ext" }, () => Array.Empty<string>(), (_, _) => { });
    }

    private const string Echo = """
        while ($null -ne ($line = [Console]::In.ReadLine())) {
            $r = $line | ConvertFrom-Json
            if ($r.result -eq 'falha') { $answer = @{ type = 'done'; id = $r.id; ok = $false; message = 'nao deu' } }
            elseif ($r.result -eq 'calado') { $answer = @{ type = 'done'; id = $r.id } }
            else { $answer = @{ type = 'done'; id = $r.id; ok = $true; message = "usuario=$($r.values.usuario)" } }
            [Console]::Out.WriteLine(($answer | ConvertTo-Json -Compress))
        }
        """;

    [Fact]
    public async Task TheExtensionSaysHowItEnded_AndReceivesTheValuesOfAForm()
    {
        var host = Host(Echo);

        var ok = await host.ActivateAsync("ext", "ok", null, CancellationToken.None, new Dictionary<string, string> { ["usuario"] = "SYSDBA" });
        var failed = await host.ActivateAsync("ext", "falha", null, CancellationToken.None);
        var silent = await host.ActivateAsync("ext", "calado", null, CancellationToken.None);

        Assert.Equal(new ExtOutcome(true, "usuario=SYSDBA"), ok);
        Assert.Equal(new ExtOutcome(false, "nao deu"), failed);
        Assert.Equal(new ExtOutcome(true, ""), silent);   // what extensions did before there was "ok"
    }

    [Fact]
    public async Task AOneShotThatCrashes_IsNotASuccess()
    {
        var host = Host("$null = [Console]::In.ReadLine(); exit 3", mode: "oneshot");

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.ActivateAsync("ext", "a", null, CancellationToken.None));
    }

    [Fact]
    public void OnlyCallsToAForegroundExtension_KeepTheLauncherOpen()
    {
        var host = Host(Echo);
        ExtPayload With(string type) => new() { E = "ext", R = "a", A = new ExtAction { Type = type } };

        Assert.True(host.RunsInForeground(With("callback"), secondary: false));
        Assert.True(host.RunsInForeground(new ExtPayload { E = "ext", R = "a" }, secondary: false));
        Assert.False(host.RunsInForeground(With("insert"), secondary: false));
        Assert.False(host.RunsInForeground(With("form"), secondary: false));
        Assert.False(host.RunsInForeground(new ExtPayload { E = "outra", R = "a" }, secondary: false));
    }

    [Fact]
    public void ABackgroundExtension_NeverKeepsTheLauncherOpen()
    {
        var host = Host(Echo, execution: "background");

        Assert.False(host.RunsInForeground(new ExtPayload { E = "ext", R = "a" }, secondary: false));
    }
}
