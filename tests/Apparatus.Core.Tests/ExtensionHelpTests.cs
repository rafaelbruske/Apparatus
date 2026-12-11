using Apparatus.Core.Extensions;

namespace Apparatus.Core.Tests;

public sealed class ExtensionHelpTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly List<ExtensionHost> _hosts = new();

    public void Dispose()
    {
        foreach (var host in _hosts) host.Dispose();
        _dir.Dispose();
    }

    private ExtensionHost Host(params string[] enabled)
    {
        var host = new ExtensionHost(_dir.Path, () => enabled, () => Array.Empty<string>(), (_, _) => { });
        _hosts.Add(host);
        return host;
    }

    private string Extension(string id, string keyword, string? help = null, string description = "Faz uma coisa.")
    {
        string folder = Path.Combine(_dir.Path, id);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "extension.json"),
            $$"""{ "id": "{{id}}", "name": "Nome de {{id}}", "description": "{{description}}", "keyword": "{{keyword}}", "command": "nada.exe" }""");
        if (help is not null) File.WriteAllText(Path.Combine(folder, ExtensionHelp.FileName), help);
        return folder;
    }

    [Theory]
    [InlineData("help", true)]
    [InlineData("HELP ", true)]
    [InlineData("ajuda", true)]
    [InlineData("-h", true)]
    [InlineData("--help", true)]
    [InlineData("?", true)]
    [InlineData("", false)]
    [InlineData("h", false)]
    [InlineData("help me", false)]
    public void TheWordsThatAskForHelp(string afterKeyword, bool asks) => Assert.Equal(asks, ExtensionHelp.IsRequest(afterKeyword));

    [Fact]
    public void TheKeywordFollowedByHelp_ShowsTheFileOfThatExtension()
    {
        Extension("banco", "netz", "# Banco netz\n\nTexto.");
        Extension("outra", "x", "# Outra");
        var host = Host("banco", "outra");

        var page = host.HelpFor("netz -h");

        Assert.NotNull(page);
        Assert.Equal("netz ", page.Back);
        Assert.Equal("Banco netz", page.Blocks[0].Text);
        Assert.Equal("Outra", host.HelpFor("x help")!.Blocks[0].Text);
    }

    [Theory]
    [InlineData("netz versao help")]
    [InlineData("netz versao -h")]
    [InlineData("netz help versao")]
    [InlineData("NETZ Versao AJUDA")]
    public void ACommandFollowedByHelp_ShowsThePageOfThatCommand(string search)
    {
        string folder = Extension("banco", "netz", "# Banco netz");
        Directory.CreateDirectory(Path.Combine(folder, ExtensionHelp.CommandsFolder));
        File.WriteAllText(Path.Combine(folder, ExtensionHelp.CommandsFolder, "versao.md"), "# netz versao");

        var page = Host("banco").HelpFor(search)!;

        Assert.Equal("netz versao", page.Blocks.Single().Text);
        Assert.Equal("netz versao ", page.Back, ignoreCase: true);
    }

    [Fact]
    public void ACommandWithoutItsOwnPage_IsAnOrdinarySearch()
    {
        Extension("banco", "netz", "# Banco");

        Assert.Null(Host("banco").HelpFor("netz versao help"));
    }

    [Theory]
    [InlineData("versao help", "versao")]
    [InlineData("help versao", "versao")]
    [InlineData("  print   -h ", "print")]
    [InlineData("help", null)]
    [InlineData("versao", null)]
    [InlineData("a b help", null)]
    [InlineData(@"..\segredo help", null)]
    [InlineData("../segredo help", null)]
    public void TheCommandAskedAbout(string afterKeyword, string? command) => Assert.Equal(command, ExtensionHelp.RequestedCommand(afterKeyword));

    [Theory]
    [InlineData("netz")]
    [InlineData("netz versao")]
    [InlineData("netzhelp")]
    [InlineData("help")]
    [InlineData("desconhecido help")]
    public void AnOrdinarySearch_HasNoHelpPage(string search)
    {
        Extension("banco", "netz", "# Banco");

        Assert.Null(Host("banco").HelpFor(search));
    }

    [Fact]
    public void AnExtensionThatIsOff_HasNoHelpPage()
    {
        Extension("banco", "netz", "# Banco");

        Assert.Null(Host().HelpFor("netz help"));
    }

    [Fact]
    public void WithoutAHelpFile_ThePageSaysWhatTheManifestSays()
    {
        Extension("banco", "netz", description: "Roda comandos no banco.");

        var page = Host("banco").HelpFor("netz help")!;

        Assert.Equal(HelpBlockKind.Title, page.Blocks[0].Kind);
        Assert.Equal("Nome de banco", page.Blocks[0].Text);
        Assert.Equal("Roda comandos no banco.", page.Blocks[1].Text);
        Assert.Contains(ExtensionHelp.FileName, page.Blocks[2].Text);
    }

    [Fact]
    public void TitlesListsParagraphsAndCodeAreRecognized()
    {
        var blocks = ExtensionHelp.Parse("﻿# Título\r\n\r\n## Parte\r\nUma frase que\r\ncontinua.\r\n\r\n- um\r\n- dois,\r\n  com resto\r\n\r\n```\r\nnetz print\r\n  recuado\r\n```\r\n");

        Assert.Equal(
            new[] { HelpBlockKind.Title, HelpBlockKind.Heading, HelpBlockKind.Paragraph, HelpBlockKind.Bullet, HelpBlockKind.Bullet, HelpBlockKind.Code },
            blocks.Select(b => b.Kind));
        Assert.Equal("Título", blocks[0].Text);
        Assert.Equal("Uma frase que continua.", blocks[2].Text);
        Assert.Equal("dois, com resto", blocks[4].Text);
        Assert.Equal("netz print\n  recuado", blocks[5].Text);
    }

    [Fact]
    public void BoldAndCodeInsideASentence_AreSeparated()
    {
        var spans = ExtensionHelp.Parse("Digite `netz print` e **confira** o aviso.").Single().Spans;

        Assert.Equal(new[] { new HelpSpan("Digite "), new HelpSpan("netz print", Code: true), new HelpSpan(" e "), new HelpSpan("confira", Bold: true), new HelpSpan(" o aviso.") }, spans);
    }

    [Fact]
    public void CodeWithoutItsClosingLine_IsNotLost() => Assert.Equal("a", ExtensionHelp.Parse("```\na").Single().Text);

    [Fact]
    public void ANewExtension_ComesWithAHelpFile()
    {
        var created = ExtensionFiles.Create(_dir.Path, "Minha", "minha");

        var blocks = ExtensionHelp.Load(created);

        Assert.Equal("Minha", blocks[0].Text);
        Assert.Contains(blocks, b => b.Text.Contains("minha help"));
    }

    [Fact]
    public void EveryExtensionTheAppShips_HasAHelpFile()
    {
        var shipped = ExtensionFiles.Find(Path.Combine(AppContext.BaseDirectory, "Samples"));

        Assert.NotEmpty(shipped);
        Assert.All(shipped, m => Assert.True(File.Exists(Path.Combine(m.Folder, ExtensionHelp.FileName)), m.Id));
    }
}
