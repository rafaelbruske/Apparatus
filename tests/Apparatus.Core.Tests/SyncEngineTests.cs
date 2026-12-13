using Apparatus.Core.Actions;
using Apparatus.Core.Backup;
using Apparatus.Core.Search;
using Apparatus.Core.Settings;
using Apparatus.Core.Snippets;
using Apparatus.Core.Sync;

namespace Apparatus.Core.Tests;

public sealed class SyncEngineTests : IDisposable
{
    private const string Password = "senha-de-teste";

    private readonly TempFolder _shared = new();
    private readonly List<Pc> _computers = new();

    private sealed class Pc : IDisposable
    {
        private readonly TempFolder _local = new();
        private readonly string _shared;

        public Pc(string name, string shared)
        {
            Name = name;
            _shared = shared;
            Folder = shared;
            Machine = new Machine(name);
            Protector = new SyncTestProtector();
            Passwords = new SyncPasswordStore(_local.File("sync.key"), Protector);
            Engine = NewEngine();
        }

        public string Name { get; }
        public string? Folder { get; set; }
        public Machine Machine { get; }
        public SyncTestProtector Protector { get; }
        public SyncPasswordStore Passwords { get; }
        public SyncEngine Engine { get; private set; }
        public int SafetyCopies { get; private set; }

        private SyncEngine NewEngine() => new(
            new SyncLocalData(Machine.Settings, Machine.Snippets, Machine.Actions, Machine.Start),
            Passwords, () => Folder, _local.File("sync-state.json"), () => SafetyCopies++, Name, iterations: 1_000);

        /// <summary>A new run of the program on this computer.</summary>
        public void Restart() => Engine = NewEngine();

        public SyncReport Sync() => Engine.Sync(join: true);

        public Snippet AddSnippet(string name, string content = "texto", string trigger = "") =>
            Machine.Snippets.Save(new Snippet { Name = name, Content = content, Trigger = trigger });

        public Snippet Snippet(string name) => Machine.Snippets.All.Single(s => s.Name == name);

        public void Edit(string name, string content)
        {
            var copy = Snippet(name).Clone();
            copy.Content = content;
            Machine.Snippets.Save(copy);
        }

        public string SnippetList => string.Join(", ", Machine.Snippets.All.Select(s => $"{s.Name}={s.Content}").Order());

        public ActionDefinition AddAction(string name, string url = "https://exemplo.com", bool risky = true) =>
            Machine.Actions.Save(new ActionDefinition
            {
                Name = name,
                Steps = { risky ? ActionStep.Create(StepKind.OpenUrl, ("url", url)) : ActionStep.Create(StepKind.Volume, ("mode", "mute")) },
            });

        public ActionDefinition Action(string name) => Machine.Actions.All.Single(a => a.Name == name);

        public void Set(Action<AppSettings> change)
        {
            var copy = Machine.Settings.Current.Clone();
            change(copy);
            Machine.Settings.Update(copy);
        }

        public string OwnFile => Directory.GetFiles(Path.Combine(_shared, SyncEngine.FolderName), "*" + SyncEngine.Extension)
            .Single(f => File.ReadAllText(f).Contains($"\"DeviceName\":\"{Name}\""));

        /// <summary>Rewrites this computer's file as if it had a newer version of an action with a step unknown here.</summary>
        public void PublishUnknownStep(string name)
        {
            var file = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(OwnFile))!;
            var item = file["Items"]!.AsArray().Single(i => (string?)i!["Kind"] == "Action" && ((string)i["Payload"]!).Contains($"\"{name}\""))!;
            item["Payload"] = ((string)item["Payload"]!).Replace("\"OpenUrl\"", "\"PassoDoFuturo\"");
            var version = item["Version"]!.AsObject();
            var device = version.First().Key;
            version[device] = (long)version[device]! + 10;
            File.WriteAllText(OwnFile, file.ToJsonString());
        }

        public void Dispose()
        {
            Machine.Dispose();
            _local.Dispose();
        }
    }

    private Pc New(string name)
    {
        var pc = new Pc(name, _shared.File(""));
        _computers.Add(pc);
        return pc;
    }

    public void Dispose()
    {
        foreach (var pc in _computers) pc.Dispose();
        _shared.Dispose();
    }

    private (string, DateTime)[] Files() => Directory.GetFiles(Path.Combine(_shared.File(""), SyncEngine.FolderName))
        .Order().Select(f => (Convert.ToBase64String(File.ReadAllBytes(f)), File.GetLastWriteTimeUtc(f))).ToArray();

    /// <summary>Two computers that already exchanged what they had.</summary>
    private (Pc A, Pc B) Pair(Action<Pc>? first = null)
    {
        var a = New("PC-A");
        var b = New("PC-B");
        first?.Invoke(a);
        a.Sync();
        b.Sync();
        a.Sync();
        return (a, b);
    }

    // ------------------------------------------------------------ first contact

    [Fact]
    public void JoiningAFolderWithData_WaitsForTheUser()
    {
        var a = New("PC-A");
        a.AddSnippet("de A");
        a.Sync();
        var b = New("PC-B");

        var report = b.Engine.Sync();

        Assert.Equal(SyncOutcome.NeedsJoin, report.Outcome);
        Assert.Equal(new[] { "PC-A" }, report.Devices);
        Assert.Empty(b.Machine.Snippets.All);
        Assert.Single(Files());   // nothing of B went to the folder either
    }

    [Fact]
    public void Joining_CombinesBothSides()
    {
        var a = New("PC-A");
        var b = New("PC-B");
        a.AddSnippet("de A");
        b.AddSnippet("de B");
        a.Sync();

        b.Sync();
        a.Sync();

        Assert.Equal(a.SnippetList, b.SnippetList);
        Assert.Equal(2, a.Machine.Snippets.All.Count);
    }

    [Fact]
    public void WhenNothingChanges_NothingIsWritten()
    {
        var (a, b) = Pair(pc => { pc.AddSnippet("um"); pc.AddAction("abrir"); });
        var files = Files();

        for (int i = 0; i < 3; i++)
        {
            a.Sync();
            b.Sync();
        }
        a.Restart();
        a.Sync();

        Assert.Equal(files, Files());
    }

    [Fact]
    public void TheSameThingCreatedOnBoth_BecomesOne()
    {
        var a = New("PC-A");
        var b = New("PC-B");
        a.AddSnippet("Assinatura", "Abraços", ";ass");
        b.AddSnippet("Assinatura", "Abraços", ";ass");
        a.Sync();

        var report = b.Sync();
        a.Sync();

        Assert.Empty(report.Conflicts);
        Assert.Single(a.Machine.Snippets.All);
        Assert.Single(b.Machine.Snippets.All);
        Assert.Equal(a.Snippet("Assinatura").Uid, b.Snippet("Assinatura").Uid);
        Assert.Equal(";ass", b.Snippet("Assinatura").Trigger);
    }

    [Fact]
    public void ADefaultSetting_DoesNotOverrideTheOtherComputersChoice()
    {
        var a = New("PC-A");
        var b = New("PC-B");
        a.Set(s => s.MaxResults = 12);
        a.Sync();

        var report = b.Sync();
        a.Sync();

        Assert.Empty(report.Conflicts);
        Assert.Equal(12, b.Machine.Settings.Current.MaxResults);
        Assert.Equal(12, a.Machine.Settings.Current.MaxResults);
    }

    // ------------------------------------------------------------------ changes

    [Fact]
    public void Edits_AndDeletions_Travel()
    {
        var (a, b) = Pair(pc => { pc.AddSnippet("um", "v1"); pc.AddSnippet("dois", "v1"); });

        a.Edit("um", "v2");
        a.Machine.Snippets.Delete(a.Snippet("dois").Id);
        a.Sync();
        var report = b.Sync();

        Assert.Equal("um=v2", b.SnippetList);
        Assert.Equal(2, report.Received);
        Assert.Equal(1, b.SafetyCopies);
    }

    [Fact]
    public void ADeletedItem_DoesNotComeBack_FromAComputerThatWasAway()
    {
        var (a, b) = Pair(pc => pc.AddSnippet("um"));
        var c = New("PC-C");
        c.Sync();
        a.Machine.Snippets.Delete(a.Snippet("um").Id);
        a.Sync();
        b.Sync();

        c.Sync();
        a.Sync();
        b.Sync();

        Assert.Empty(a.Machine.Snippets.All);
        Assert.Empty(b.Machine.Snippets.All);
        Assert.Empty(c.Machine.Snippets.All);
    }

    [Fact]
    public void DifferentSettingsChangedOnEachSide_BothSurvive()
    {
        var (a, b) = Pair();

        a.Set(s => s.MaxResults = 12);
        b.Set(s => s.StartColumns = 8);
        a.Sync();
        b.Sync();
        a.Sync();

        Assert.Equal((12, 8), (a.Machine.Settings.Current.MaxResults, a.Machine.Settings.Current.StartColumns));
        Assert.Equal((12, 8), (b.Machine.Settings.Current.MaxResults, b.Machine.Settings.Current.StartColumns));
    }

    [Fact]
    public void SettingsOfTheComputer_DoNotTravel()
    {
        var (a, b) = Pair();
        b.Set(s => { s.Hotkey = "Ctrl+Alt+B"; s.RunAtStartup = true; });

        a.Set(s => { s.Hotkey = "Ctrl+Alt+A"; s.MaxResults = 11; });
        a.Sync();
        b.Sync();

        Assert.Equal("Ctrl+Alt+B", b.Machine.Settings.Current.Hotkey);
        Assert.True(b.Machine.Settings.Current.RunAtStartup);
        Assert.Equal(11, b.Machine.Settings.Current.MaxResults);
    }

    [Fact]
    public void TheListOfOwnSettings_MatchesWhatABackupKeeps()
    {
        var mine = new AppSettings
        {
            Hotkey = "x", RunAtStartup = true, IndexRoots = new() { "x" }, SyncFolder = "x", UpdateSource = "x", ClipboardHistory = true,
            StartMenuEnabled = true, EnabledExtensions = new() { "x" }, GlobalExtensions = new() { "x" }, ExtensionSampleInstalled = true,
            AssistantEnabled = true, AssistantBaseUrl = "x",
        };
        var kept = BackupService.KeepMachineSpecific(new AppSettings(), mine);

        var different = typeof(AppSettings).GetProperties()
            .Where(p => System.Text.Json.JsonSerializer.Serialize(p.GetValue(kept)) != System.Text.Json.JsonSerializer.Serialize(p.GetValue(new AppSettings())))
            .Select(p => p.Name);

        Assert.Equal(SyncLocalData.OwnSettings.Order(), different.Order());
    }

    // ---------------------------------------------------------------- conflicts

    private (Pc A, Pc B) Diverged()
    {
        var (a, b) = Pair(pc => pc.AddSnippet("um", "original"));
        a.Edit("um", "de A");
        b.Edit("um", "de B");
        a.Sync();
        b.Sync();
        a.Sync();
        return (a, b);
    }

    [Fact]
    public void ChangedOnBothSides_EachKeepsItsOwnAndSeesAConflict()
    {
        var (a, b) = Diverged();

        var onA = a.Sync();
        var onB = b.Sync();

        Assert.Equal("um=de A", a.SnippetList);
        Assert.Equal("um=de B", b.SnippetList);
        var conflict = Assert.Single(onA.Conflicts);
        Assert.Equal(("PC-B", "de A", "de B", true), (conflict.OtherDevice, conflict.Here, conflict.There, conflict.CanKeepBoth));
        Assert.Equal("PC-A", Assert.Single(onB.Conflicts).OtherDevice);
    }

    [Fact]
    public void KeepingMine_SettlesItOnBoth()
    {
        var (a, b) = Diverged();

        a.Engine.Resolve(a.Sync().Conflicts[0].Id, SyncChoice.KeepMine);
        a.Engine.Publish();
        var onB = b.Sync();

        Assert.Equal("um=de A", b.SnippetList);
        Assert.Empty(onB.Conflicts);
        Assert.Empty(a.Sync().Conflicts);
    }

    [Fact]
    public void KeepingTheirs_SettlesItOnBoth()
    {
        var (a, b) = Diverged();

        a.Engine.Resolve(a.Sync().Conflicts[0].Id, SyncChoice.KeepTheirs);
        a.Engine.Publish();
        var onB = b.Sync();

        Assert.Equal("um=de B", a.SnippetList);
        Assert.Equal("um=de B", b.SnippetList);
        Assert.Empty(onB.Conflicts);
    }

    [Fact]
    public void KeepingBoth_GivesBothComputersTwoItems()
    {
        var (a, b) = Diverged();

        a.Engine.Resolve(a.Sync().Conflicts[0].Id, SyncChoice.KeepBoth);
        a.Engine.Publish();
        b.Sync();
        a.Sync();

        Assert.Equal("um (PC-B)=de B, um=de A", a.SnippetList);
        Assert.Equal(a.SnippetList, b.SnippetList);
    }

    [Fact]
    public void DeletedOnOneSide_ChangedOnTheOther_IsAsked()
    {
        var (a, b) = Pair(pc => pc.AddSnippet("um", "original"));
        a.Machine.Snippets.Delete(a.Snippet("um").Id);
        b.Edit("um", "de B");
        a.Sync();

        var onB = b.Sync();
        var onA = a.Sync();

        Assert.Equal("um=de B", b.SnippetList);
        Assert.True(Assert.Single(onB.Conflicts).DeletedThere);
        Assert.True(Assert.Single(onA.Conflicts).DeletedHere);
        a.Engine.Resolve(onA.Conflicts[0].Id, SyncChoice.KeepTheirs);
        a.Engine.Publish();
        b.Sync();
        Assert.Equal("um=de B", a.SnippetList);
        Assert.Empty(b.Sync().Conflicts);
    }

    [Fact]
    public void TheSameChangeOnBothSides_IsNoConflict()
    {
        var (a, b) = Pair(pc => pc.AddSnippet("um", "original"));
        a.Edit("um", "igual");
        b.Edit("um", "igual");
        a.Sync();

        Assert.Empty(b.Sync().Conflicts);
        Assert.Empty(a.Sync().Conflicts);
    }

    [Fact]
    public void ATriggerTakenHere_IsLeftOut_WithoutRemovingItFromTheOthers()
    {
        var (a, b) = Pair();
        a.AddSnippet("do A", "a", ";x");
        b.AddSnippet("do B", "b", ";x");
        a.Sync();

        var onB = b.Sync();
        a.Sync();

        Assert.Equal("", b.Snippet("do A").Trigger);
        Assert.Contains(onB.Notices, n => n.Contains(";x"));
        b.Edit("do A", "editado em B");
        b.Sync();
        a.Sync();
        Assert.Equal(";x", a.Snippet("do A").Trigger);
        Assert.Equal("editado em B", a.Snippet("do A").Content);

        // Freeing the trigger here brings it in.
        b.Machine.Snippets.Delete(b.Snippet("do B").Id);
        b.Sync();
        Assert.Equal(";x", b.Snippet("do A").Trigger);
    }

    // ------------------------------------------------------------------ actions

    [Fact]
    public void AReceivedAction_ThatOpensSomething_StaysOffUntilApprovedHere()
    {
        var (a, b) = Pair();
        a.AddAction("abrir site");
        a.Sync();

        var report = b.Sync();
        a.Sync();

        Assert.False(b.Action("abrir site").Enabled);
        Assert.True(a.Action("abrir site").Enabled);   // the wait for approval is B's alone
        var waiting = Assert.Single(report.Approvals);
        Assert.Equal(("abrir site", "PC-A"), (waiting.Name, waiting.From));
        Assert.Contains("https://exemplo.com", waiting.Steps);

        var approved = b.Engine.Approve(waiting.Uid);
        b.Engine.Publish();
        a.Sync();
        Assert.True(b.Action("abrir site").Enabled);
        Assert.Empty(approved.Approvals);
        Assert.True(a.Action("abrir site").Enabled);
    }

    [Fact]
    public void AnApprovedActionThatChangesWhatItDoes_AsksAgain_ButNotForARename()
    {
        var (a, b) = Pair();
        a.AddAction("abrir site");
        a.Sync();
        b.Engine.Approve(b.Sync().Approvals[0].Uid);
        b.Engine.Publish();
        a.Sync();

        var renamed = a.Action("abrir site").Clone();
        renamed.Name = "abrir o site";
        a.Machine.Actions.Save(renamed);
        a.Sync();
        Assert.Empty(b.Sync().Approvals);
        Assert.True(b.Action("abrir o site").Enabled);

        var changed = a.Action("abrir o site").Clone();
        changed.Steps[0] = ActionStep.Create(StepKind.RunPowerShell, ("script", "Get-Date"));
        a.Machine.Actions.Save(changed);
        a.Sync();

        Assert.Single(b.Sync().Approvals);
        Assert.False(b.Action("abrir o site").Enabled);
    }

    [Fact]
    public void AnActionThatCannotOpenOrType_NeedsNoApproval()
    {
        var (a, b) = Pair();
        a.AddAction("mudo", risky: false);
        a.Sync();

        Assert.Empty(b.Sync().Approvals);
        Assert.True(b.Action("mudo").Enabled);
    }

    [Fact]
    public void PinnedActions_RunTheRightOne_OnTheOtherComputer()
    {
        var (a, b) = Pair();
        b.AddAction("de B");   // B numbers its actions differently
        b.Sync();
        a.Sync();
        var pinned = a.AddAction("fixada");
        a.Machine.Start.Pin(new SearchResult($"action:{pinned.Id}", ResultKind.Action, pinned.Name, "", pinned.Id.ToString()));
        a.Sync();

        var report = b.Sync();

        Assert.Empty(report.Conflicts);
        var item = b.Machine.Start.Snapshot().Sections.SelectMany(s => s.Items).Single();
        Assert.Equal("fixada", b.Machine.Actions.All.Single(x => x.Id.ToString() == item.Payload).Name);
    }

    // ------------------------------------------------------------------- safety

    [Fact]
    public void ManyItemsVanishing_IsNotSpreadWithoutConfirmation()
    {
        var (a, b) = Pair(pc => { for (int i = 0; i < 6; i++) pc.AddSnippet($"s{i}"); });
        foreach (var s in a.Machine.Snippets.All.ToList()) a.Machine.Snippets.Delete(s.Id);

        var report = a.Sync();
        b.Sync();

        Assert.Equal((SyncOutcome.MassDeletion, 6), (report.Outcome, report.Vanished));
        Assert.Equal(6, b.Machine.Snippets.All.Count);
    }

    [Fact]
    public void VanishedItems_CanBeBroughtBack_OrDeletedEverywhere()
    {
        var (a, b) = Pair(pc => { for (int i = 0; i < 6; i++) pc.AddSnippet($"s{i}"); });
        foreach (var s in a.Machine.Snippets.All.ToList()) a.Machine.Snippets.Delete(s.Id);
        a.Sync();

        a.Engine.RestoreVanished();
        Assert.Equal(6, a.Machine.Snippets.All.Count);
        Assert.Equal(SyncOutcome.Synced, a.Sync().Outcome);

        foreach (var s in a.Machine.Snippets.All.ToList()) a.Machine.Snippets.Delete(s.Id);
        a.Sync();
        a.Engine.ConfirmDeletion();
        Assert.Equal(SyncOutcome.Synced, a.Sync().Outcome);
        b.Sync();
        Assert.Empty(b.Machine.Snippets.All);
    }

    [Fact]
    public void ApprovingSomething_DoesNotConfirmAMassDeletionByTheWay()
    {
        var (a, b) = Pair(pc => { for (int i = 0; i < 6; i++) pc.AddSnippet($"s{i}"); });
        b.AddAction("abrir site");
        b.Sync();
        var waiting = a.Sync().Approvals.Single();
        foreach (var s in a.Machine.Snippets.All.ToList()) a.Machine.Snippets.Delete(s.Id);

        Assert.Equal(SyncOutcome.MassDeletion, a.Engine.Approve(waiting.Uid).Outcome);
        Assert.Equal(SyncOutcome.MassDeletion, a.Engine.Resolve("nenhum", SyncChoice.KeepMine).Outcome);
        Assert.Equal(SyncOutcome.MassDeletion, a.Sync().Outcome);
        b.Sync();

        Assert.Equal(6, b.Machine.Snippets.All.Count);
    }

    [Fact]
    public void AnItemThatCannotBeAppliedHere_IsNotOverwrittenByTheOlderCopy()
    {
        var (a, b) = Pair(pc => pc.AddAction("abrir site"));
        b.Engine.Approve(b.Sync().Approvals.Single().Uid);
        // What a newer version of the program might publish: a kind of step this one does not know.
        a.PublishUnknownStep("abrir site");
        b.Sync();
        string published = File.ReadAllText(a.OwnFile);
        Assert.Contains("PassoDoFuturo", published);

        var old = b.Action("abrir site").Clone();
        old.Name = "renomeada em B";
        b.Machine.Actions.Save(old);
        b.Sync();

        Assert.DoesNotContain("renomeada em B", File.ReadAllText(b.OwnFile));
    }

    [Fact]
    public void AnOldCopyOfAFile_PutBack_UndoesNothing()
    {
        var (a, b) = Pair(pc => pc.AddSnippet("um", "v1"));
        byte[] old = File.ReadAllBytes(a.OwnFile);
        a.Edit("um", "v2");
        a.Sync();
        b.Sync();

        File.WriteAllBytes(a.OwnFile, old);
        b.Sync();

        Assert.Equal("um=v2", b.SnippetList);
    }

    [Fact]
    public void ADamagedFile_IsReported_AndTheRestStillSyncs()
    {
        var (a, b) = Pair();
        File.WriteAllText(Path.Combine(_shared.File(""), SyncEngine.FolderName, "quebrado" + SyncEngine.Extension), "{ metade");
        a.AddSnippet("um");
        a.Sync();

        var report = b.Sync();

        Assert.Equal("um=texto", b.SnippetList);
        Assert.Contains(report.Notices, n => n.Contains("não puderam ser lidos"));
    }

    // --------------------------------------------------------------- encryption

    [Fact]
    public void WithAPassword_TheFileIsEncrypted_AndTheOtherComputerNeedsIt()
    {
        var a = New("PC-A");
        var b = New("PC-B");
        a.Engine.SetPassword(Password);
        a.AddSnippet("segredo", "nao pode aparecer");
        a.Sync();
        var file = Directory.GetFiles(Path.Combine(_shared.File(""), SyncEngine.FolderName)).Single();
        Assert.True(BackupCipher.IsEncrypted(File.ReadAllBytes(file)));

        Assert.Equal(SyncOutcome.NeedsPassword, b.Sync().Outcome);
        Assert.Single(Files());
        Assert.False(b.Engine.SetPassword("senha-errada!").Accepted);
        Assert.True(b.Engine.SetPassword(Password).Accepted);
        b.Sync();

        Assert.Equal("segredo=nao pode aparecer", b.SnippetList);
        Assert.All(Directory.GetFiles(Path.Combine(_shared.File(""), SyncEngine.FolderName)), f => Assert.True(BackupCipher.IsEncrypted(File.ReadAllBytes(f))));
    }

    [Fact]
    public void WithAPasswordHere_AClearFileIsNotTrusted()
    {
        var (a, b) = Pair();
        a.Engine.SetPassword(Password);
        a.Sync();
        b.AddSnippet("sem proteção");
        b.Sync();   // B has no password: it cannot read A's file and writes nothing
        Assert.Equal(SyncOutcome.NeedsPassword, b.Sync().Outcome);

        var report = a.Sync();

        Assert.Empty(a.Machine.Snippets.All);
        Assert.Contains(report.Notices, n => n.Contains("sem criptografia"));
    }

    [Fact]
    public void RemovingThePassword_RewritesTheFileInClearText()
    {
        var a = New("PC-A");
        a.Sync();
        a.Engine.SetPassword(Password);
        a.AddSnippet("um");
        a.Sync();

        Assert.True(a.Engine.RemovePassword().Accepted);

        Assert.False(a.Engine.EncryptionEnabled);
        Assert.False(BackupCipher.IsEncrypted(File.ReadAllBytes(a.OwnFile)));
    }

    [Fact]
    public void AnUnreadableSavedPassword_StopsTheSync_InsteadOfWritingClearText()
    {
        var a = New("PC-A");
        a.Sync();
        a.Engine.SetPassword(Password);
        var files = Files();
        a.Protector.Broken = true;
        a.Restart();
        a.AddSnippet("um");

        Assert.Equal(SyncOutcome.NeedsPassword, a.Sync().Outcome);
        Assert.Equal(files, Files());
    }

    [Fact]
    public void AFolderThatCannotBeWritten_KeepsThePreviousPassword()
    {
        var a = New("PC-A");
        a.AddSnippet("um");
        a.Sync();
        string file = a.OwnFile;
        using (File.Create(file + ".tmp"))
        {
            Assert.ThrowsAny<IOException>(() => a.Engine.SetPassword(Password));
        }
        Assert.False(a.Engine.EncryptionEnabled);
    }

    [Fact]
    public void AFolderThatCannotBeWritten_KeepsEncryptionOn()
    {
        var a = New("PC-A");
        a.Sync();
        a.Engine.SetPassword(Password);
        a.AddSnippet("um");
        a.Sync();
        string file = Directory.GetFiles(Path.Combine(_shared.File(""), SyncEngine.FolderName)).Single();
        using (File.Create(file + ".tmp"))
        {
            Assert.ThrowsAny<IOException>(() => a.Engine.RemovePassword());
        }
        Assert.True(a.Engine.EncryptionEnabled);
    }
}
