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
    public static bool Same(string? a, string? b) =>
        a is null || b is null ? a is null && b is null : Comparable(a) == Comparable(b);

    private static string Comparable(string json) => Parse(json) is { } node ? Canonical(node) : json;

    /// <summary>Whether two versions of an item agree: what it is, and on which computers it exists.</summary>
    public static bool SameVersion(SyncEntry a, SyncEntry b) =>
        a.Deleted == b.Deleted && Same(a.Payload, b.Payload) && (a.Deleted || SameDevices(a.Devices, b.Devices));

    public static bool SameDevices(IReadOnlyList<string>? a, IReadOnlyList<string>? b) =>
        a is null || b is null ? a is null && b is null : a.ToHashSet().SetEquals(b);

    /// <summary>
    /// Whether two Start menus are the same. Icons are resolved by each computer, section numbers are made up by each one and a
    /// pinned action shows the name the action has there: none of that is a difference.
    /// </summary>
    public static bool SameStartMenu(string? a, string? b)
    {
        return Plain(a) == Plain(b);

        static string Plain(string? json)
        {
            if (Parse(json) is not JsonObject layout) return "";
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
            return Canonical(layout);
        }
    }
}
