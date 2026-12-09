using Apparatus.Core.Actions;
using Apparatus.Core.Search;
using Apparatus.Core.Start;

namespace Apparatus.Core.Backup;

/// <summary>
/// An action pinned to the Start menu is remembered by its id in <c>actions.db</c>, which is different on every computer. This
/// translates the pins of an imported layout to the ids of this computer. A pin that cannot be matched safely is left out:
/// a missing shortcut is a nuisance, one that runs another action is a danger.
/// </summary>
internal sealed class PinnedActionTranslator
{
    private readonly IReadOnlyDictionary<long, long> _imported;
    private readonly IReadOnlyDictionary<long, string> _exported;
    private readonly IReadOnlyList<ActionDefinition> _local;

    /// <param name="imported">File id → local id of the actions imported right now.</param>
    /// <param name="exported">File id → name of every action in the file (empty for old files, or without the actions part).</param>
    /// <param name="local">The actions of this computer, after the import.</param>
    public PinnedActionTranslator(IReadOnlyDictionary<long, long> imported, IReadOnlyDictionary<long, string> exported, IReadOnlyList<ActionDefinition> local)
    {
        _imported = imported;
        _exported = exported;
        _local = local;
    }

    /// <summary>Titles of the pins that were left out.</summary>
    public List<string> LeftOut { get; } = new();

    public StartItem? Translate(StartItem item)
    {
        if (item.Kind != ResultKind.Action) return item;

        var action = Find(item);
        if (action is null)
        {
            LeftOut.Add(item.Title);
            return null;
        }
        item.Key = $"action:{action.Id}";
        item.Payload = action.Id.ToString();
        item.Title = action.Name;
        return item;
    }

    private ActionDefinition? Find(StartItem item)
    {
        if (!long.TryParse(item.Payload, out long fileId)) return null;
        if (_imported.TryGetValue(fileId, out long localId)) return _local.FirstOrDefault(a => a.Id == localId);

        // The file lists its actions but not this one: it was already gone when the backup was made.
        string? name = item.Title;
        if (_exported.Count > 0 && !_exported.TryGetValue(fileId, out name)) return null;

        var namesakes = _local.Where(a => a.Name.Equals(name?.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
        // Two actions with that name: only the one with the very same id (a restore on the same computer) is certain.
        return namesakes.Count == 1 ? namesakes[0] : namesakes.FirstOrDefault(a => a.Id == fileId);
    }
}
