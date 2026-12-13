using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Apparatus.Core.Settings;

namespace Apparatus.Core.Backup;

/// <summary>
/// Compares what two backups say, not their bytes: the date, the computer, the local numbers of the actions and the settings that
/// do not travel differ between computers that hold the same data, and must not look like a change.
/// </summary>
internal static class SyncContent
{
    public static readonly BackupParts[] Parts = { BackupParts.Settings, BackupParts.Snippets, BackupParts.Actions, BackupParts.StartLayout };

    /// <summary>One hash per part; equal hashes mean there is nothing to tell the other side about that part.</summary>
    public static Dictionary<BackupParts, string> Fingerprints(BackupContent content) => new()
    {
        [BackupParts.Settings] = Hash(Settings(content.SettingsJson)),
        [BackupParts.Snippets] = Hash(Items(content.SnippetsJson, "snippets")),
        [BackupParts.Actions] = Hash(Items(content.ActionsJson, "actions")),
        [BackupParts.StartLayout] = Hash(Start(content.StartJson, content.ActionsJson)),
    };

    /// <summary>
    /// What to put in the folder: this computer's backup, except the parts <paramref name="keep"/> names, which are taken from
    /// the file as it is (they were left out of an import, and this computer has not touched them since).
    /// </summary>
    public static BackupContent Compose(BackupContent file, BackupContent local, Func<BackupParts, bool> keep)
    {
        var settings = keep(BackupParts.Settings) ? file : local;
        var snippets = keep(BackupParts.Snippets) ? file : local;
        var actions = keep(BackupParts.Actions) ? file : local;
        var start = keep(BackupParts.StartLayout) ? file : local;

        var manifest = new BackupManifest
        {
            Version = local.Manifest.Version,
            Machine = local.Manifest.Machine,
            CreatedUtc = local.Manifest.CreatedUtc,
            Snippets = snippets.Manifest.Snippets,
            Actions = actions.Manifest.Actions,
            PinnedItems = start.Manifest.PinnedItems,
        };
        return new BackupContent(manifest, settings.SettingsJson, snippets.SnippetsJson, actions.ActionsJson,
            ReferenceEquals(start, actions) ? start.StartJson : Repin(start.StartJson, start.ActionsJson, actions.ActionsJson));
    }

    /// <summary>
    /// Points the pinned actions of a layout taken from one backup at the numbers the actions of another one have. A pin whose
    /// action is not there is left out: a missing shortcut is a nuisance, one that runs another action is a danger.
    /// </summary>
    private static string? Repin(string? startJson, string? fromActions, string? toActions)
    {
        if (Parse(startJson) is not JsonObject layout) return startJson;
        var identities = Identities(fromActions);
        var numbers = Identities(toActions).ToDictionary(p => p.Value, p => p.Key);

        var lists = new List<JsonArray>();
        if (Find(layout, "quick") is JsonArray quick) lists.Add(quick);
        if (Find(layout, "sections") is JsonArray sections)
            lists.AddRange(sections.OfType<JsonObject>().Select(s => Find(s, "items")).OfType<JsonArray>());

        foreach (var list in lists)
        {
            foreach (var item in list.OfType<JsonObject>().ToList())
            {
                string key = Text(item, "key");
                if (!key.StartsWith("action:", StringComparison.Ordinal)) continue;
                if (identities.TryGetValue(key, out var uid) && numbers.TryGetValue(uid, out var newKey))
                {
                    Set(item, "key", newKey);
                    Set(item, "payload", newKey["action:".Length..]);
                }
                else list.Remove(item);
            }
        }
        return layout.ToJsonString();
    }

    /// <summary>"action:number" → identity, for the actions of an export.</summary>
    private static Dictionary<string, string> Identities(string? actionsJson)
    {
        var identities = new Dictionary<string, string>();
        foreach (var action in List(actionsJson, "actions"))
        {
            if (Text(action, "localId") is { Length: > 0 } id && Text(action, "uid") is { Length: > 0 } uid) identities[$"action:{id}"] = uid;
        }
        return identities;
    }

    private static string Settings(string? json)
    {
        if (json is null) return "";
        try
        {
            if (JsonSerializer.Deserialize<AppSettings>(json, SettingsStore.JsonOptions) is not { } settings) return json;
            // Blank out both what an export strips and what an import keeps from the destination computer.
            var travelling = BackupService.ForExport(BackupService.KeepMachineSpecific(settings, new AppSettings()));
            return JsonSerializer.Serialize(travelling, SettingsStore.JsonOptions);
        }
        catch (JsonException) { return json; }
    }

    /// <summary>Snippets or actions in an order and shape that do not depend on the computer that wrote them.</summary>
    private static string Items(string? json, string part)
    {
        var items = List(json, part).Select(item =>
        {
            var copy = (JsonObject)item.DeepClone();
            Remove(copy, "localId");   // the number in that computer's database
            return Canonical(copy);
        });
        return string.Join('\n', items.Order(StringComparer.Ordinal));
    }

    /// <summary>The Start layout, with pinned actions named by identity instead of by local number.</summary>
    private static string Start(string? json, string? actionsJson)
    {
        if (Parse(json) is not JsonObject layout) return json ?? "";
        Remove(layout, "seeded");   // whether the first-run selection happened here, not part of the menu
        Rename(layout, Identities(actionsJson));
        return Canonical(layout);
    }

    private static void Rename(JsonNode? node, IReadOnlyDictionary<string, string> identities)
    {
        if (node is JsonArray array)
        {
            foreach (var child in array) Rename(child, identities);
        }
        else if (node is JsonObject obj)
        {
            if (Text(obj, "key") is var key && identities.TryGetValue(key, out var uid))
            {
                Remove(obj, "key");
                Remove(obj, "payload");
                obj["pinnedAction"] = uid;
            }
            foreach (var child in obj.Select(p => p.Value).ToList()) Rename(child, identities);
        }
    }

    // ------------------------------------------------------------------- json

    private static JsonNode? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonNode.Parse(json); }
        catch (JsonException) { return null; }
    }

    private static IEnumerable<JsonObject> List(string? json, string property) =>
        Parse(json) is JsonObject root && Find(root, property) is JsonArray array ? array.OfType<JsonObject>() : Array.Empty<JsonObject>();

    private static JsonNode? Find(JsonObject obj, string name) =>
        obj.FirstOrDefault(p => p.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    private static string Text(JsonObject obj, string name) => Find(obj, name)?.ToString() ?? "";

    private static void Set(JsonObject obj, string name, string value)
    {
        string key = obj.Select(p => p.Key).FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? name;
        obj[key] = value;
    }

    private static void Remove(JsonObject obj, string name)
    {
        foreach (var key in obj.Select(p => p.Key).Where(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList()) obj.Remove(key);
    }

    /// <summary>Text with object properties in a fixed order (argument dictionaries have none of their own).</summary>
    private static string Canonical(JsonNode? node) => node switch
    {
        JsonObject obj => "{" + string.Join(',', obj.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => JsonSerializer.Serialize(p.Key) + ":" + Canonical(p.Value))) + "}",
        JsonArray array => "[" + string.Join(',', array.Select(Canonical)) + "]",
        null => "null",
        _ => node.ToJsonString(),
    };

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
