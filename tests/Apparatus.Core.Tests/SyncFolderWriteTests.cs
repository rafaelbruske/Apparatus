using Apparatus.Core.Actions;
using Apparatus.Core.Backup;
using Apparatus.Core.Search;

namespace Apparatus.Core.Tests;

/// <summary>When the folder's file is rewritten: only when this computer has something to say, and never dropping what it left out.</summary>
public sealed partial class SyncFolderTests
{
    private static ActionDefinition SiteAction(string name) =>
        new() { Name = name, Steps = { ActionStep.Create(StepKind.OpenUrl, ("url", "https://exemplo.com")) } };

    private static void Later() => Thread.Sleep(15);   // the manifests are compared by time

    [Fact]
    public void AfterImporting_NothingIsRewritten_AndTheOtherComputerIsNotHeldBack()
    {
        var a = New("A");
        var b = New("B");
        // Different ids for the same action, and settings that do not travel: none of this is news to the other side.
        b.Machine.Actions.Save(SiteAction("só para ocupar o número"));
        b.Machine.Actions.Delete(b.Machine.Actions.All[0].Id);
        var action = a.Machine.Actions.Save(SiteAction("de A"));
        a.Machine.Start.Pin(new SearchResult($"action:{action.Id}", ResultKind.Action, "de A", "", action.Id.ToString()));
        a.AddSnippet("um");
        a.Machine.Settings.Update(With(a, s => { s.Hotkey = "Ctrl+Alt+A"; s.MaxResults = 9; }));
        b.Machine.Settings.Update(With(b, s => s.Hotkey = "Ctrl+Alt+B"));
        a.Sync.Write();
        var written = Bytes;
        Later();

        b.Sync.Import(BackupParts.All);

        Assert.False(b.Sync.Write().Written);   // what the app does right after an import
        Assert.False(a.Sync.Write().Written);
        Assert.Equal(written, Bytes);
        Assert.False(a.Sync.HasUnseenChanges());
    }

    [Fact]
    public void StartingAgainWithoutChanges_WritesNothing()
    {
        var a = New("A");
        a.AddSnippet("um");
        a.Sync.Write();
        var written = Bytes;
        Later();

        Assert.False(a.Sync.Write().Written);

        Assert.Equal(written, Bytes);
    }

    [Fact]
    public void ImportingOnlySomeParts_KeepsTheRestInTheFile()
    {
        var a = New("A");
        var b = New("B");
        a.Machine.Actions.Save(SiteAction("de A"));
        a.Machine.Settings.Update(With(a, s => s.MaxResults = 9));
        a.Sync.Write();
        var written = Bytes;
        Later();

        b.Sync.Import(BackupParts.Snippets);
        Assert.False(b.Sync.Write().Written);
        Assert.Equal(written, Bytes);

        b.AddSnippet("novo em B");
        Assert.True(b.Sync.Write().Written);

        var file = b.Sync.Peek();
        Assert.Equal(1, file.Manifest!.Actions);
        Assert.Equal(1, file.Manifest.Snippets);
        Assert.Contains("de A", file.Content!.ActionsJson);
        Assert.Contains("\"MaxResults\": 9", file.Content.SettingsJson, StringComparison.OrdinalIgnoreCase);
        Assert.False(b.Sync.Write().Written);   // what stays different on purpose is not news
    }

    [Fact]
    public void AChangeToSomethingLeftOut_OnlyReplacesItWhenTheUserConfirms()
    {
        var a = New("A");
        var b = New("B");
        a.Machine.Actions.Save(SiteAction("de A"));
        a.Sync.Write();
        var written = Bytes;
        Later();
        b.Sync.Import(BackupParts.Snippets);
        b.Machine.Actions.Save(SiteAction("de B"));

        Assert.Equal(SyncDecision.HoldBackSkipped, b.Sync.Write().Decision);
        Assert.Equal(SyncDecision.HoldBackSkipped, b.Sync.Write(requested: true).Decision);
        Assert.Equal(written, Bytes);

        Assert.True(b.Sync.Write(requested: true, replaceSkipped: true).Written);
        Assert.Contains("de B", b.Sync.Peek().Content!.ActionsJson);
        Assert.DoesNotContain("de A", b.Sync.Peek().Content!.ActionsJson);
        b.Machine.Actions.Save(SiteAction("outra de B"));
        Assert.True(b.Sync.Write().Written);   // decided once, not asked again
    }

    [Fact]
    public void ImportingTheRestLater_SendsBothSides()
    {
        var a = New("A");
        var b = New("B");
        a.Machine.Actions.Save(SiteAction("de A"));
        a.Sync.Write();
        Later();
        b.Sync.Import(BackupParts.Snippets);
        b.Machine.Actions.Save(SiteAction("de B"));
        Assert.False(b.Sync.Write().Written);

        b.Sync.Import(BackupParts.All);

        Assert.True(b.Sync.Write().Written);
        Assert.Equal(2, b.Sync.Peek().Manifest!.Actions);
    }

    [Fact]
    public void AStartMenuThatWasNotImported_StaysInTheFile_PointingAtTheRightActions()
    {
        var a = New("A");
        var b = New("B");
        // B numbers its actions differently: the same number is another action here.
        b.Machine.Actions.Save(SiteAction("de B"));
        var pinned = a.Machine.Actions.Save(SiteAction("fixada de A"));
        a.Machine.Start.Pin(new SearchResult($"action:{pinned.Id}", ResultKind.Action, pinned.Name, "", pinned.Id.ToString()));
        a.Sync.Write();
        Later();
        b.Sync.Import(BackupParts.Actions);
        b.AddSnippet("de B");

        Assert.True(b.Sync.Write().Written);

        Assert.Equal(1, b.Sync.Peek().Manifest!.PinnedItems);
        var c = New("C");
        c.Sync.Import(BackupParts.All);
        var item = Assert.Single(c.Machine.Start.Snapshot().Sections.SelectMany(s => s.Items));
        Assert.Equal("fixada de A", c.Machine.Actions.All.Single(x => x.Id.ToString() == item.Payload).Name);
    }

    [Fact]
    public void WhatOnlyTheSecondComputerHas_ReachesTheFirst_AndThenBothAreQuiet()
    {
        var a = New("A");
        var b = New("B");
        a.AddSnippet("de A");
        b.AddSnippet("de B");
        a.Sync.Write();
        Later();

        b.Sync.Import(BackupParts.All);
        Assert.True(b.Sync.Write().Written);
        Assert.Equal(SyncDecision.UpToDate, a.Sync.Write().Decision);   // nothing new on A: not a conflict
        Assert.True(a.Sync.HasUnseenChanges());
        Later();
        a.Sync.Import(BackupParts.All);
        var written = Bytes;

        Assert.False(a.Sync.Write().Written);
        Assert.False(b.Sync.Write().Written);
        Assert.Equal(written, Bytes);
        Assert.Contains("de B", a.Snippets);
    }

    [Fact]
    public void AChangeAfterImporting_IsWritten_AndOneMadeBeforeImportingStillWaits()
    {
        var a = New("A");
        var b = New("B");
        a.AddSnippet("um");
        a.Sync.Write();
        Later();
        b.Sync.Import(BackupParts.All);
        b.AddSnippet("de B");
        Assert.True(b.Sync.Write().Written);
        var written = Bytes;

        a.AddSnippet("de A");

        Assert.Equal(SyncDecision.HoldBackConflict, a.Sync.Write().Decision);
        Assert.Equal(written, Bytes);
    }

    [Fact]
    public void SettingsKeptDifferentOnPurpose_DoNotCauseWrites()
    {
        var a = New("A");
        var b = New("B");
        a.Machine.Settings.Update(With(a, s => s.MaxResults = 9));
        a.AddSnippet("um");
        a.Sync.Write();
        var written = Bytes;
        Later();

        b.Sync.Import(BackupParts.Snippets);

        Assert.False(b.Sync.Write().Written);
        Assert.Equal(written, Bytes);
    }

    [Fact]
    public void ThePasswordIsNotChangedOverItemsThatWereLeftOut()
    {
        var a = New("A");
        var b = New("B");
        a.Machine.Actions.Save(SiteAction("de A"));
        a.Sync.SetPassword(Password);
        Later();
        b.Sync.SetPassword(Password);
        b.Sync.Import(BackupParts.Snippets);
        b.Machine.Actions.Save(SiteAction("de B"));
        var written = Bytes;

        Assert.False(b.Sync.SetPassword("uma-senha-nova").Accepted);
        Assert.False(b.Sync.RemovePassword().Accepted);

        Assert.Equal(written, Bytes);
        Assert.Equal(Password, b.Passwords.Get());
    }

    [Fact]
    public void AFileWrittenByAPreviousVersion_WithoutChanges_IsLeftAlone()
    {
        var a = New("A");
        a.AddSnippet("um");
        a.Sync.Write();
        // What the previous version kept: only the date.
        File.WriteAllText(a.StateFile, "{\"SeenUtc\":\"" + a.Sync.Peek().Manifest!.CreatedUtc.ToString("O") + "\"}");
        var written = Bytes;

        Assert.False(a.Restart().Write().Written);

        Assert.Equal(written, Bytes);
    }

    [Fact]
    public void ChangingThePassword_AfterAPartialImport_KeepsWhatWasLeftOut()
    {
        var a = New("A");
        var b = New("B");
        a.Machine.Actions.Save(SiteAction("de A"));
        a.Sync.SetPassword(Password);
        Later();
        b.Sync.SetPassword(Password);
        b.Sync.Import(BackupParts.Snippets);

        Assert.True(b.Sync.SetPassword("uma-senha-nova").Accepted);

        Assert.Contains("de A", b.Sync.Peek().Content!.ActionsJson);
    }

    private static Settings.AppSettings With(Pc pc, Action<Settings.AppSettings> change)
    {
        var copy = pc.Machine.Settings.Current.Clone();
        change(copy);
        return copy;
    }
}
