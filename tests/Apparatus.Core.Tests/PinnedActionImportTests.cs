using Apparatus.Core.Actions;
using Apparatus.Core.Backup;
using Apparatus.Core.Search;
using Apparatus.Core.Start;

namespace Apparatus.Core.Tests;

/// <summary>An action pinned to the Start menu must still run that action after the backup moves to another computer, where ids differ.</summary>
public class PinnedActionImportTests
{
    private static ActionDefinition Add(Machine m, string name) =>
        m.Actions.Save(new ActionDefinition { Name = name, Steps = { ActionStep.Create(StepKind.OpenUrl, ("url", "https://exemplo.com")) } });

    private static SearchResult Result(ActionDefinition a) => new($"action:{a.Id}", ResultKind.Action, a.Name, "", a.Id.ToString());

    private static List<StartItem> Pins(Machine m) => m.Start.Snapshot().Sections.SelectMany(s => s.Items).ToList();

    private static string? Runs(Machine m, StartItem item) => m.Actions.Get(long.Parse(item.Payload))?.Name;

    [Fact]
    public void APinFollowsItsActionToAComputerWhereTheSameIdIsAnotherAction()
    {
        using var home = new Machine("CASA");
        using var work = new Machine("TRABALHO");
        var report = Add(home, "Abrir relatório");
        Add(work, "Desligar o PC");                       // same local id as "Abrir relatório" has at home
        home.Start.Pin(Result(report));
        home.Start.AddQuick(Result(report));

        var result = work.Import(home.Export());

        var pin = Assert.Single(Pins(work));
        Assert.Equal("Abrir relatório", Runs(work, pin));
        Assert.Equal($"action:{pin.Payload}", pin.Key);
        Assert.Equal("Abrir relatório", Runs(work, Assert.Single(work.Start.Snapshot().Quick)));
        Assert.Empty(result.Problems);
    }

    [Fact]
    public void ImportingOnlyTheStartMenu_FindsTheActionByTheNameItHadInTheBackup()
    {
        using var home = new Machine("CASA");
        using var work = new Machine("TRABALHO");
        var report = Add(home, "Abrir relatório");
        home.Start.Pin(Result(report));
        home.Actions.Save(new ActionDefinition { Id = report.Id, Name = "Relatório novo", Steps = report.Steps });   // renamed after pinning
        Add(work, "Desligar o PC");
        Add(work, "Relatório novo");

        work.Import(home.Export(), BackupParts.StartLayout);

        Assert.Equal("Relatório novo", Runs(work, Assert.Single(Pins(work))));
    }

    [Fact]
    public void APinWhoseActionDoesNotExistHere_IsLeftOutAndReported()
    {
        using var home = new Machine("CASA");
        using var work = new Machine("TRABALHO");
        home.Start.Pin(Result(Add(home, "Abrir relatório")));
        home.Start.Pin(new SearchResult("app:x", ResultKind.App, "Programa X", "", "x-id"));
        Add(work, "Desligar o PC");

        var result = work.Import(home.Export(), BackupParts.StartLayout);

        Assert.Equal("Programa X", Assert.Single(Pins(work)).Title);
        Assert.Equal(1, result.PinnedItems);
        Assert.Contains("Abrir relatório", Assert.Single(result.Problems));
    }

    [Fact]
    public void APinOfAnActionDeletedBeforeTheBackup_IsNotHandedToANamesake()
    {
        using var home = new Machine("CASA");
        using var work = new Machine("TRABALHO");
        var gone = Add(home, "Abrir relatório");
        home.Start.Pin(Result(gone));
        home.Actions.Delete(gone.Id);
        Add(home, "Outra");
        Add(work, "Abrir relatório");

        work.Import(home.Export());

        Assert.Empty(Pins(work));
    }

    [Fact]
    public void ABackupMadeBeforeIdsWereWritten_MatchesByTheTitleOfThePin()
    {
        using var work = new Machine("TRABALHO");
        Add(work, "Desligar o PC");
        Add(work, "Abrir relatório");
        const string actions = """{"Version":1,"Actions":[{"Name":"Abrir relatório","Steps":[{"Kind":"OpenUrl","Args":{"url":"https://exemplo.com"}}]}]}""";
        const string start = """{"Sections":[{"Id":"a","Name":"Fixados","Items":[{"Key":"action:1","Kind":"Action","Title":"Abrir relatório","Payload":"1"}]}]}""";

        work.Backup.Import(new BackupContent(new BackupManifest(), null, null, actions, start), BackupParts.All);

        Assert.Equal("Abrir relatório", Runs(work, Assert.Single(Pins(work))));
    }

    [Fact]
    public void RestoringOnTheSameComputer_KeepsEachOfTwoActionsWithTheSameName()
    {
        using var home = new Machine("CASA");
        var first = Add(home, "Abrir");
        var second = Add(home, "Abrir");
        home.Start.Pin(Result(second));
        var file = home.Export();

        home.Import(file, BackupParts.StartLayout);

        Assert.Equal(second.Id.ToString(), Assert.Single(Pins(home)).Payload);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void TwoPinsThatEndUpOnTheSameAction_AreKeptOnce()
    {
        using var work = new Machine("TRABALHO");
        Add(work, "Abrir");
        const string start = """{"Sections":[{"Id":"a","Name":"X","Items":[{"Key":"action:7","Kind":"Action","Title":"Abrir","Payload":"7"},{"Key":"action:9","Kind":"Action","Title":"Abrir","Payload":"9"}]}]}""";

        var result = work.Backup.Import(new BackupContent(new BackupManifest(), null, null, null, start), BackupParts.StartLayout);

        Assert.Single(Pins(work));
        Assert.Equal(1, result.PinnedItems);
    }
}
