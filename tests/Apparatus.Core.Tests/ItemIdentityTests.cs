using Apparatus.Core.Actions;
using Apparatus.Core.Backup;
using Apparatus.Core.Snippets;
using Microsoft.Data.Sqlite;

namespace Apparatus.Core.Tests;

public class ItemIdentityTests
{
    private static ActionDefinition Action(string name) =>
        new() { Name = name, Steps = { ActionStep.Create(StepKind.OpenUrl, ("url", "https://exemplo.com")) } };

    [Fact]
    public void NewItemsGetAnIdentity_ThatEditingKeeps()
    {
        using var m = new Machine("CASA");
        var s = m.Snippets.Save(new Snippet { Name = "a", Content = "1" });
        var a = m.Actions.Save(Action("a"));

        Assert.Equal(32, s.Uid.Length);
        Assert.Equal(32, a.Uid.Length);

        s.Name = "b";
        a.Name = "b";
        Assert.Equal(s.Uid, m.Snippets.Save(s).Uid);
        Assert.Equal(a.Uid, m.Actions.Save(a).Uid);

        // An editor object that lost the identity must not erase it.
        var blank = new Snippet { Id = s.Id, Name = "c", Content = "2" };
        Assert.Equal(s.Uid, m.Snippets.Save(blank).Uid);
    }

    [Fact]
    public void ADuplicateGetsItsOwnIdentity()
    {
        using var m = new Machine("CASA");
        var s = m.Snippets.Save(new Snippet { Name = "a", Content = "1" });
        var a = m.Actions.Save(Action("a"));
        var s2 = s.Clone();
        s2.Id = 0;
        var a2 = a.Clone();
        a2.Id = 0;

        Assert.NotEqual(s.Uid, m.Snippets.Save(s2).Uid);
        Assert.NotEqual(a.Uid, m.Actions.Save(a2).Uid);
    }

    [Fact]
    public void ARenameOnOneComputer_UpdatesTheSameItemOnTheOther()
    {
        using var home = new Machine("CASA");
        using var work = new Machine("TRABALHO");
        var s = home.Snippets.Save(new Snippet { Name = "Assinatura", Content = "1" });
        var a = home.Actions.Save(Action("Abrir"));
        work.Import(home.Export());

        s.Name = "Assinatura nova";
        a.Name = "Abrir o site";
        home.Snippets.Save(s);
        home.Actions.Save(a);
        work.Import(home.Export());

        Assert.Equal("Assinatura nova", Assert.Single(work.Snippets.All).Name);
        Assert.Equal("Abrir o site", Assert.Single(work.Actions.All).Name);
    }

    [Fact]
    public void ItemsCreatedApartWithTheSameName_BecomeOneOnTheFirstImport()
    {
        using var home = new Machine("CASA");
        using var work = new Machine("TRABALHO");
        var theirs = home.Snippets.Save(new Snippet { Name = "Assinatura", Content = "de casa" });
        work.Snippets.Save(new Snippet { Name = "assinatura", Content = "do trabalho" });

        work.Import(home.Export());

        var mine = Assert.Single(work.Snippets.All);
        Assert.Equal(theirs.Uid, mine.Uid);
        Assert.Equal("de casa", mine.Content);
    }

    [Fact]
    public void TwoActionsWithTheSameName_StayTwoOnTheOtherComputer()
    {
        using var home = new Machine("CASA");
        using var work = new Machine("TRABALHO");
        home.Actions.Save(Action("Abrir"));
        home.Actions.Save(Action("Abrir"));

        work.Import(home.Export());
        work.Import(home.Export());

        Assert.Equal(2, work.Actions.All.Count);
        Assert.Equal(home.Actions.All.Select(a => a.Uid).Order(), work.Actions.All.Select(a => a.Uid).Order());
    }

    [Fact]
    public void AnEntryWithTheSameNameDoesNotTakeTheSnippetThatAnotherEntryIdentifies()
    {
        using var m = new Machine("CASA");
        var kept = m.Snippets.Save(new Snippet { Name = "x", Content = "original" });
        string json = $$"""
            {"Version":1,"Snippets":[
              {"Name":"x","Content":"outro","Uid":"{{new string('b', 32)}}"},
              {"Name":"y","Content":"o mesmo, renomeado","Uid":"{{kept.Uid}}"}]}
            """;

        m.Snippets.ImportJson(json);

        Assert.Equal(2, m.Snippets.All.Count);
        Assert.Equal("o mesmo, renomeado", m.Snippets.All.Single(s => s.Uid == kept.Uid).Content);
    }

    [Fact]
    public void ADatabaseFromBefore_IsUpgradedAndKeepsItsData()
    {
        using var dir = new TempFolder();
        string path = dir.File("actions.db");
        using (var store = new ActionStore(path)) store.Save(Action("antiga"));
        // Back to what version 1 wrote: no identity column.
        Sql(path, "DROP INDEX ux_actions_uid; ALTER TABLE actions DROP COLUMN uid; PRAGMA user_version = 1;");

        string uid;
        using (var store = new ActionStore(path))
        {
            var a = Assert.Single(store.All);
            Assert.Equal("antiga", a.Name);
            Assert.Equal(32, a.Uid.Length);
            uid = a.Uid;
        }
        using (var again = new ActionStore(path)) Assert.Equal(uid, Assert.Single(again.All).Uid);
    }

    [Fact]
    public void ASnippetDatabaseFromBefore_IsUpgradedAndStillSearchable()
    {
        using var dir = new TempFolder();
        string path = dir.File("snippets.db");
        using (var store = new SnippetStore(path)) store.Save(new Snippet { Name = "antigo", Content = "conteudo procurado" });
        Sql(path, "DROP INDEX ux_snippets_uid; ALTER TABLE snippets DROP COLUMN uid; PRAGMA user_version = 1;");

        using var upgraded = new SnippetStore(path);

        Assert.Equal(32, Assert.Single(upgraded.All).Uid.Length);
        Assert.Single(upgraded.SearchContent("procurado"));
    }

    [Fact]
    public void ARowWrittenByAnOlderVersionAfterTheUpgrade_GetsAnIdentityOnTheNextStart()
    {
        using var dir = new TempFolder();
        string path = dir.File("actions.db");
        using (new ActionStore(path)) { }
        Sql(path, "INSERT INTO actions(name, steps, created, updated) VALUES('velha', '[]', 0, 0);");

        using var store = new ActionStore(path);

        Assert.Equal(32, Assert.Single(store.All).Uid.Length);
    }

    [Fact]
    public void AStepFollowsItsSnippetThroughARename_AndOldStepsStillGoByName()
    {
        using var m = new Machine("CASA");
        var s = m.Snippets.Save(new Snippet { Name = "Assinatura", Content = "1" });
        var chosen = new ActionStep { Kind = StepKind.InsertSnippet };
        SnippetReference.Point(chosen, s);
        var old = ActionStep.Create(StepKind.InsertSnippet, (SnippetReference.NameKey, "assinatura"));
        Assert.Equal(s.Id, SnippetReference.Resolve(old, m.Snippets.All)!.Id);

        s.Name = "Rodapé";
        m.Snippets.Save(s);

        Assert.Equal("Rodapé", SnippetReference.Resolve(chosen, m.Snippets.All)!.Name);
        Assert.Null(SnippetReference.Resolve(old, m.Snippets.All));
    }

    private static void Sql(string path, string sql)
    {
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
        // The stores' connections are pooled and remember the old table; a new run of the program would not.
        SqliteConnection.ClearAllPools();
    }
}
