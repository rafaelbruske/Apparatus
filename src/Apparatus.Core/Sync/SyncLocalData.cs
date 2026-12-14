using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Apparatus.Core.Actions;
using Apparatus.Core.Search;
using Apparatus.Core.Settings;
using Apparatus.Core.Snippets;
using Apparatus.Core.Start;

namespace Apparatus.Core.Sync;

/// <summary>What came of applying a received item to this computer's data.</summary>
internal sealed record ApplyResult(Dictionary<string, string> Held, string? Note);

/// <summary>
/// This computer's data as the sync sees it: snippets and actions as items, settings and the Start menu as a profile. Nothing
/// that leaves here carries a local number: pinned actions are named by identity.
/// </summary>
public sealed class SyncLocalData
{
    public const string PinPrefix = "action:uid:";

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

    /// <summary>Every snippet and action of this computer, by kind and identity.</summary>
    internal Dictionary<(SyncKind Kind, string Uid), string> Export()
    {
        var items = new Dictionary<(SyncKind, string), string>();
        foreach (var s in _snippets.All) items[(SyncKind.Snippet, s.Uid)] = Payload(s);
        foreach (var a in _actions.All) items[(SyncKind.Action, a.Uid)] = Payload(a);
        return items;
    }

    internal string? ExportOne(SyncKind kind, string uid) => kind == SyncKind.Snippet
        ? _snippets.All.FirstOrDefault(s => s.Uid == uid) is { } s ? Payload(s) : null
        : _actions.All.FirstOrDefault(a => a.Uid == uid) is { } a ? Payload(a) : null;

    /// <summary>This computer's settings and Start menu, to offer to others.</summary>
    /// <param name="privateActions">Actions kept to this computer: their pins do not leave it either.</param>
    internal SyncProfile Profile(IReadOnlySet<string> privateActions) => new()
    {
        Settings = SyncProfiles.Export(_settings.Current),
        StartMenu = _start.Seeded || !_start.IsEmpty ? StartMenu(privateActions) : null,
    };

    /// <summary>What copying the profile would change here, group by group.</summary>
    internal List<ProfileDifference> Differences(SyncProfile theirs)
    {
        var mine = SyncProfiles.Export(_settings.Current);
        var differences = new List<ProfileDifference>();
        foreach (var group in SyncProfiles.Groups)
        {
            foreach (var (name, label) in group.Settings)
            {
                if (name == SyncProfiles.PinsName)
                {
                    string here = StartMenu(new HashSet<string>());
                    if (theirs.StartMenu is { } there && !SyncPayload.SameStartMenu(here, there))
                        differences.Add(new(group.Id, name, label, Pins(here), Pins(there)));
                }
                else if (theirs.Settings.TryGetValue(name, out var value) && mine.TryGetValue(name, out var current) && !SyncPayload.Same(current, value))
                {
                    differences.Add(new(group.Id, name, label, SyncProfiles.Show(current), SyncProfiles.Show(value)));
                }
            }
        }
        return differences;
    }

    private static string Pins(string layout)
    {
        var data = Read<LayoutData>(layout);
        var titles = (data.Sections ?? new()).SelectMany(s => s.Items ?? new()).Select(i => i.Title).ToList();
        return titles.Count == 0 ? "(nenhum)" : Short(string.Join(", ", titles));
    }

    private static string Canonical<T>(T value) => SyncPayload.Canonical(JsonSerializer.SerializeToNode(value, Portable));

    private static string Payload(Snippet s) =>
        Canonical(new SnippetData(s.Name, s.Trigger, s.Content, s.Category, s.Tags.ToList(), s.Favorite, s.AutoExpand, s.Mode));

    private static string Payload(ActionDefinition a) =>
        Canonical(new ActionData(a.Name, a.Category, a.Hotkey, a.Scope, a.ScopeApps.ToList(), a.Enabled, a.OnError, a.Steps));

    // ------------------------------------------------------------ what an action does

    /// <summary>Stands for what an action does: two with the same key run the same steps.</summary>
    private static string StepsKey(List<ActionStep> steps) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Canonical(steps))));

    internal static string StepsKey(string actionPayload) => StepsKey(Read<ActionData>(actionPayload).Steps ?? new());

    internal static bool SameSteps(string actionPayload, string other) => StepsKey(actionPayload) == StepsKey(other);

    internal static bool IsSwitchedOn(string actionPayload) => Read<ActionData>(actionPayload).Enabled;

    private string StartMenu(IReadOnlySet<string> privateActions)
    {
        var layout = _start.Snapshot();
        var actions = _actions.All.ToDictionary(a => $"action:{a.Id}", a => a.Uid);
        PinData? Pin(StartItem i)
        {
            if (i.Kind != ResultKind.Action || !actions.TryGetValue(i.Key, out var uid))
                return new(i.Kind, i.Key, i.Title, i.Subtitle, i.Payload, i.Icon);
            return privateActions.Contains(uid) ? null : new(i.Kind, PinPrefix + uid, i.Title, i.Subtitle, uid, i.Icon);
        }
        return Canonical(new LayoutData(
            layout.Sections.Select(s => new SectionData(s.Id, s.Name, s.Items.Select(Pin).OfType<PinData>().ToList())).ToList(),
            layout.Quick.Select(Pin).OfType<PinData>().ToList()));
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
    /// Creates or updates an action. One that can open, run or type something is only switched on if its steps were accepted on
    /// this computer (<paramref name="approved"/>); otherwise it stays off until the user approves it here.
    /// </summary>
    internal ApplyResult ApplyAction(string uid, string payload, string? approved)
    {
        var data = Read<ActionData>(payload);
        var action = _actions.All.FirstOrDefault(a => a.Uid == uid)?.Clone() ?? new ActionDefinition();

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
        if (action.Enabled && risky && StepsKey(action.Steps) != approved)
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

    /// <summary>Replaces the Start menu. Pins of actions this computer does not have are left out; returns which, or null.</summary>
    internal string? ApplyStartMenu(string payload)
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
        return missing.Count == 0 ? null
            : $"Fixados de ações que não estão neste computador ficaram de fora: {string.Join(", ", missing.Distinct())}.";
    }

    // ----------------------------------------------------------------- helpers

    internal ActionDefinition? Action(string uid) => _actions.All.FirstOrDefault(a => a.Uid == uid);

    internal void Enable(long actionId) => _actions.SetEnabled(actionId, true);

    /// <summary>One line that tells the user what a version of an item is.</summary>
    internal static string Describe(SyncKind kind, string? payload)
    {
        if (payload is null) return "apagado";
        if (kind == SyncKind.Snippet)
        {
            var node = SyncPayload.Parse(payload);
            string trigger = SyncPayload.Text(node, "trigger");
            return Short((trigger.Length > 0 ? trigger + "  " : "") + SyncPayload.Text(node, "content"));
        }
        var data = Read<ActionData>(payload);
        return Short(Steps(data.Steps ?? new()) + (data.Hotkey is { Length: > 0 } h ? $"  ({h})" : ""));
    }

    /// <summary>What an action does, step by step, with the values that matter (the program, the script, the text).</summary>
    internal static string Steps(IEnumerable<ActionStep> steps) =>
        string.Join("\n", steps.Select(s =>
            $"{StepCatalog.Get(s.Kind).Title}: {string.Join(" ", s.Args.OrderBy(a => a.Key).Select(a => a.Value))}".TrimEnd(' ', ':')));

    private static string Short(string text) => text.Length <= 200 ? text : text[..199] + "…";

    private static T Read<T>(string payload) =>
        JsonSerializer.Deserialize<T>(payload, Portable) ?? throw new JsonException("item vazio");
}
