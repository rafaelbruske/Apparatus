using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Apparatus.Core.Actions;
using Apparatus.Core.Backup;
using Apparatus.Core.Search;
using Apparatus.Core.Settings;
using Apparatus.Core.Snippets;
using Apparatus.Core.Start;

namespace Apparatus.Core.Sync;

/// <summary>What came of applying a received item to this computer's data.</summary>
internal sealed record ApplyResult(Dictionary<string, string> Held, string? Note);

/// <summary>
/// This computer's snippets, actions, settings and Start menu seen as items, and the way back. An item never carries a local
/// number: pinned actions are named by identity.
/// </summary>
public sealed class SyncLocalData
{
    public const string PinPrefix = "action:uid:";
    public const string LayoutUid = "layout";

    /// <summary>Settings that are each computer's own: the ones a backup strips and the ones an import keeps.</summary>
    internal static readonly IReadOnlySet<string> OwnSettings = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(AppSettings.Hotkey), nameof(AppSettings.RunAtStartup), nameof(AppSettings.IndexRoots), nameof(AppSettings.SyncFolder),
        nameof(AppSettings.UpdateSource), nameof(AppSettings.ClipboardHistory), nameof(AppSettings.StartMenuEnabled),
        nameof(AppSettings.EnabledExtensions), nameof(AppSettings.GlobalExtensions), nameof(AppSettings.ExtensionSampleInstalled),
        nameof(AppSettings.AssistantEnabled), nameof(AppSettings.AssistantBaseUrl),
    };

    /// <summary>Steps that cannot open, run or type anything: an action made only of these needs no approval.</summary>
    private static readonly IReadOnlySet<StepKind> HarmlessSteps = new HashSet<StepKind>
    {
        StepKind.Wait, StepKind.Window, StepKind.Volume, StepKind.Brightness, StepKind.Media, StepKind.OpenLauncher, StepKind.Display,
    };

    private static readonly JsonSerializerOptions Portable = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly SettingsStore _settings;
    private readonly SnippetStore _snippets;
    private readonly ActionStore _actions;
    private readonly StartLayoutStore _start;

    public SyncLocalData(SettingsStore settings, SnippetStore snippets, ActionStore actions, StartLayoutStore start)
    {
        _settings = settings;
        _snippets = snippets;
        _actions = actions;
        _start = start;
    }

    private sealed record SnippetData(string Name, string Trigger, string Content, string Category, List<string> Tags,
        bool Favorite, bool AutoExpand, InsertMode Mode);

    private sealed record ActionData(string Name, string Category, string Hotkey, ScopeMode Scope, List<string> ScopeApps,
        bool Enabled, ErrorPolicy OnError, List<ActionStep> Steps);

    private sealed record PinData(ResultKind Kind, string Key, string Title, string Subtitle, string Payload, string? Icon);

    private sealed record SectionData(string Id, string Name, List<PinData> Items);

    private sealed record LayoutData(List<SectionData> Sections, List<PinData> Quick);

    // ----------------------------------------------------------------- reading

    /// <summary>Every item of this computer, by kind and identity.</summary>
    internal Dictionary<(SyncKind Kind, string Uid), string> Export()
    {
        var items = new Dictionary<(SyncKind, string), string>();
        foreach (var s in _snippets.All) items[(SyncKind.Snippet, s.Uid)] = Payload(s);
        foreach (var a in _actions.All) items[(SyncKind.Action, a.Uid)] = Payload(a);
        foreach (var (name, value) in Settings(_settings.Current)) items[(SyncKind.Setting, name)] = value;
        items[(SyncKind.StartMenu, LayoutUid)] = Layout();
        return items;
    }

    internal string? ExportOne(SyncKind kind, string uid) => kind switch
    {
        SyncKind.Snippet => _snippets.All.FirstOrDefault(s => s.Uid == uid) is { } s ? Payload(s) : null,
        SyncKind.Action => _actions.All.FirstOrDefault(a => a.Uid == uid) is { } a ? Payload(a) : null,
        SyncKind.Setting => Settings(_settings.Current).GetValueOrDefault(uid),
        _ => Layout(),
    };

    /// <summary>Whether this is still what a computer has before the user touches anything (so it must not override another's).</summary>
    internal bool IsUntouched(SyncKind kind, string uid, string payload) => kind switch
    {
        SyncKind.Setting => Settings(new AppSettings()).GetValueOrDefault(uid) == payload,
        SyncKind.StartMenu => !_start.Seeded && _start.IsEmpty,
        _ => false,
    };

    private static string Canonical<T>(T value) => SyncPayload.Canonical(JsonSerializer.SerializeToNode(value, Portable));

    private static string Payload(Snippet s) =>
        Canonical(new SnippetData(s.Name, s.Trigger, s.Content, s.Category, s.Tags.ToList(), s.Favorite, s.AutoExpand, s.Mode));

    private static string Payload(ActionDefinition a) =>
        Canonical(new ActionData(a.Name, a.Category, a.Hotkey, a.Scope, a.ScopeApps.ToList(), a.Enabled, a.OnError, a.Steps));

    private static Dictionary<string, string> Settings(AppSettings settings)
    {
        var node = (JsonObject)JsonSerializer.SerializeToNode(settings, SettingsStore.JsonOptions)!;
        return node.Where(p => !OwnSettings.Contains(p.Key)).ToDictionary(p => p.Key, p => SyncPayload.Canonical(p.Value));
    }

    private string Layout()
    {
        var layout = _start.Snapshot();
        var actions = _actions.All.ToDictionary(a => $"action:{a.Id}", a => a.Uid);
        PinData Pin(StartItem i) => i.Kind == ResultKind.Action && actions.TryGetValue(i.Key, out var uid)
            ? new(i.Kind, PinPrefix + uid, i.Title, i.Subtitle, uid, i.Icon)
            : new(i.Kind, i.Key, i.Title, i.Subtitle, i.Payload, i.Icon);
        return Canonical(new LayoutData(
            layout.Sections.Select(s => new SectionData(s.Id, s.Name, s.Items.Select(Pin).ToList())).ToList(),
            layout.Quick.Select(Pin).ToList()));
    }

    // ----------------------------------------------------------------- writing

    internal void Delete(SyncKind kind, string uid)
    {
        if (kind == SyncKind.Snippet && _snippets.All.FirstOrDefault(s => s.Uid == uid) is { } snippet) _snippets.Delete(snippet.Id);
        if (kind == SyncKind.Action && _actions.All.FirstOrDefault(a => a.Uid == uid) is { } action) _actions.Delete(action.Id);
    }

    /// <summary>Gives an item the identity another computer uses for it.</summary>
    internal void Rename(SyncKind kind, string from, string to)
    {
        if (kind == SyncKind.Snippet && _snippets.All.FirstOrDefault(s => s.Uid == from) is { } snippet) _snippets.SetUid(snippet.Id, to);
        if (kind == SyncKind.Action && _actions.All.FirstOrDefault(a => a.Uid == from) is { } action) _actions.SetUid(action.Id, to);
    }

    /// <summary>Creates or updates a snippet. A trigger taken here is left out, not the snippet.</summary>
    internal ApplyResult ApplySnippet(string uid, string payload)
    {
        var data = Read<SnippetData>(payload);
        var snippet = _snippets.All.FirstOrDefault(s => s.Uid == uid)?.Clone() ?? new Snippet();
        snippet.Uid = uid;
        snippet.Name = data.Name;
        snippet.Trigger = data.Trigger ?? "";
        snippet.Content = data.Content ?? "";
        snippet.Category = data.Category ?? "";
        snippet.Tags = data.Tags ?? new();
        snippet.Favorite = data.Favorite;
        snippet.AutoExpand = data.AutoExpand;
        snippet.Mode = data.Mode;

        var held = new Dictionary<string, string>();
        string? note = null;
        if (_snippets.ValidateTrigger(snippet.Trigger.Trim(), snippet.Id == 0 ? null : snippet.Id) is { } problem)
        {
            note = $"Snippet “{snippet.Name}” ficou sem o gatilho {snippet.Trigger} neste computador: {problem}";
            snippet.Trigger = "";
            held["trigger"] = "";
        }
        _snippets.Save(snippet);
        return new ApplyResult(held, note);
    }

    /// <summary>
    /// Creates or updates an action. One that can open, run or type something arrives switched off until approved here, and so
    /// does a change to what it does.
    /// </summary>
    internal ApplyResult ApplyAction(string uid, string payload, bool awaitingApproval)
    {
        var data = Read<ActionData>(payload);
        var existing = _actions.All.FirstOrDefault(a => a.Uid == uid);
        var action = existing?.Clone() ?? new ActionDefinition();
        string? stepsBefore = existing is null ? null : Canonical(existing.Steps);

        action.Uid = uid;
        action.Name = data.Name;
        action.Category = data.Category ?? "";
        action.Hotkey = data.Hotkey ?? "";
        action.Scope = data.Scope;
        action.ScopeApps = data.ScopeApps ?? new();
        action.Enabled = data.Enabled;
        action.OnError = data.OnError;
        action.Steps = data.Steps ?? new();

        var held = new Dictionary<string, string>();
        var notes = new List<string>();
        bool risky = action.Steps.Any(s => !HarmlessSteps.Contains(s.Kind));
        if (action.Enabled && risky && (awaitingApproval || stepsBefore != Canonical(action.Steps)))
        {
            action.Enabled = false;
            held["enabled"] = "false";
        }
        if (action.Hotkey.Length > 0 && _actions.ValidateHotkey(action) is { } problem)
        {
            notes.Add($"Ação “{action.Name}” ficou sem o atalho {action.Hotkey} neste computador: {problem}");
            action.Hotkey = "";
            held["hotkey"] = "";
        }
        _actions.Save(action);
        return new ApplyResult(held, notes.Count == 0 ? null : string.Join(' ', notes));
    }

    /// <summary>Puts back an action as this computer itself remembers it: nothing to approve.</summary>
    internal void ApplyTrustedAction(string uid, string payload)
    {
        ApplyAction(uid, payload, awaitingApproval: false);
        if (Read<ActionData>(payload).Enabled && Action(uid) is { } action) Enable(action.Id);
    }

    internal void ApplySettings(IReadOnlyDictionary<string, string> values)
    {
        var current = _settings.Current;
        var node = (JsonObject)JsonSerializer.SerializeToNode(current, SettingsStore.JsonOptions)!;
        foreach (var (name, value) in values)
        {
            // A setting of a newer version is kept in the sync data, not applied.
            if (node.ContainsKey(name) && !OwnSettings.Contains(name)) node[name] = SyncPayload.Parse(value);
        }
        var updated = node.Deserialize<AppSettings>(SettingsStore.JsonOptions) ?? throw new JsonException("configurações vazias");
        _settings.Update(BackupService.KeepMachineSpecific(updated, current));
    }

    /// <summary>Replaces the Start menu. Pins of actions this computer does not have are left out of its copy.</summary>
    internal ApplyResult ApplyLayout(string payload)
    {
        var data = Read<LayoutData>(payload);
        var actions = _actions.All.ToDictionary(a => a.Uid);
        var missing = new List<string>();
        StartItem? Item(PinData p)
        {
            var item = new StartItem { Kind = p.Kind, Key = p.Key, Title = p.Title, Subtitle = p.Subtitle, Payload = p.Payload, Icon = p.Icon };
            if (!p.Key.StartsWith(PinPrefix, StringComparison.Ordinal)) return item;
            if (!actions.TryGetValue(p.Key[PinPrefix.Length..], out var action))
            {
                missing.Add(p.Title);
                return null;
            }
            item.Key = $"action:{action.Id}";
            item.Payload = action.Id.ToString();
            item.Title = action.Name;
            return item;
        }

        var layout = new StartLayout
        {
            Seeded = true,
            Sections = (data.Sections ?? new()).Select(s => new StartSection
            {
                Id = s.Id,
                Name = s.Name,
                Items = (s.Items ?? new()).Select(Item).OfType<StartItem>().ToList(),
            }).ToList(),
            Quick = (data.Quick ?? new()).Select(Item).OfType<StartItem>().ToList(),
        };
        _start.ImportJson(JsonSerializer.Serialize(layout, StartLayoutStore.Json));
        return new ApplyResult(new(), missing.Count == 0 ? null
            : $"Menu Iniciar: fixados de ações que não estão neste computador ficaram de fora ({string.Join(", ", missing.Distinct())}).");
    }

    // ----------------------------------------------------------------- helpers

    internal ActionDefinition? Action(string uid) => _actions.All.FirstOrDefault(a => a.Uid == uid);

    internal void Enable(long actionId) => _actions.SetEnabled(actionId, true);

    /// <summary>One line that tells the user what a version of an item is.</summary>
    internal static string Describe(SyncKind kind, string? payload)
    {
        if (payload is null) return "apagado";
        var node = SyncPayload.Parse(payload);
        switch (kind)
        {
            case SyncKind.Snippet:
                string trigger = SyncPayload.Text(node, "trigger");
                return Short((trigger.Length > 0 ? trigger + "  " : "") + SyncPayload.Text(node, "content"));
            case SyncKind.Action:
                var data = Read<ActionData>(payload);
                return Short(Steps(data.Steps ?? new()) + (data.Hotkey is { Length: > 0 } h ? $"  ({h})" : ""));
            case SyncKind.Setting:
                return Short(payload);
            default:
                var layout = Read<LayoutData>(payload);
                return Short(string.Join(", ", (layout.Sections ?? new()).SelectMany(s => s.Items ?? new()).Select(i => i.Title)));
        }
    }

    /// <summary>What an action does, step by step, with the values that matter (the program, the script, the text).</summary>
    internal static string Steps(IEnumerable<ActionStep> steps) =>
        string.Join("\n", steps.Select(s =>
            $"{StepCatalog.Get(s.Kind).Title}: {string.Join(" ", s.Args.OrderBy(a => a.Key).Select(a => a.Value))}".TrimEnd(' ', ':')));

    private static string Short(string text) => text.Length <= 200 ? text : text[..199] + "…";

    private static T Read<T>(string payload) =>
        JsonSerializer.Deserialize<T>(payload, Portable) ?? throw new JsonException("item vazio");
}
