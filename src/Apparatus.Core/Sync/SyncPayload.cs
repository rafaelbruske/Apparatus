using System.Text.Json;
using System.Text.Json.Nodes;

namespace Apparatus.Core.Sync;

/// <summary>Comparing and reading the JSON of items.</summary>
internal static class SyncPayload
{
    /// <summary>Text with object properties in a fixed order, so that equal values give equal text.</summary>
    public static string Canonical(JsonNode? node) => node switch
    {
        JsonObject obj => "{" + string.Join(',', obj.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => JsonSerializer.Serialize(p.Key) + ":" + Canonical(p.Value))) + "}",
        JsonArray array => "[" + string.Join(',', array.Select(Canonical)) + "]",
        null => "null",
        _ => node.ToJsonString(),
    };

    public static JsonNode? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonNode.Parse(json); }
        catch (JsonException) { return null; }
    }

    public static string Text(JsonNode? node, string name) => (node as JsonObject)?[name]?.ToString() ?? "";

    /// <summary>Whether two payloads say the same thing (null is "deleted").</summary>
    public static bool Same(SyncKind kind, string? a, string? b) =>
        a is null || b is null ? a is null && b is null : Comparable(kind, a) == Comparable(kind, b);

    private static string Comparable(SyncKind kind, string json)
    {
        var node = Parse(json);
        if (node is null) return json;
        // Icons are resolved by each computer, section numbers are made up by each one and a pinned action shows the name the
        // action has here: none of that is a change to the menu.
        if (kind == SyncKind.StartMenu && node is JsonObject layout)
        {
            var sections = layout["sections"] as JsonArray ?? new JsonArray();
            foreach (var section in sections.OfType<JsonObject>()) section.Remove("id");
            var items = sections.OfType<JsonObject>().SelectMany(s => (s["items"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
                .Concat((layout["quick"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>());
            foreach (var item in items.ToList())
            {
                item.Remove("icon");
                if (Text(item, "key").StartsWith(SyncLocalData.PinPrefix, StringComparison.Ordinal))
                {
                    item.Remove("title");
                    item.Remove("subtitle");
                }
            }
        }
        return Canonical(node);
    }
}
