using System.Text.Json;
using System.Text.Json.Nodes;
using Apparatus.Core.Actions;
using Apparatus.Core.Snippets;

namespace Apparatus.Core.Sync;

/// <summary>
/// The rules of the merge, with no files and no screens: notices what changed here, takes in what other computers published
/// and keeps both versions when two computers changed the same item without seeing each other. Not thread-safe.
/// </summary>
internal sealed class SyncMerge
{
    /// <summary>Losing this many items at once (and most of a kind) looks like a lost database, not like deleting.</summary>
    internal const int MassDeletionMinimum = 5;

    private static readonly (string Field, string Substitute)[] HeldFields = { ("enabled", "false"), ("trigger", ""), ("hotkey", "") };

    private readonly SyncLocalData _local;
    private readonly SyncState _state;
    private readonly string _machine;

    public SyncMerge(SyncLocalData local, SyncState state, string machine)
    {
        _local = local;
        _state = state;
        _machine = machine;
    }

    private string Me => _state.DeviceId;

    // ------------------------------------------------------- what changed here

    /// <summary>Snippets and actions that were here and are not anymore.</summary>
    public List<SyncRecord> Vanished(IReadOnlyDictionary<(SyncKind, string), string> local) =>
        _state.Records.Values
            .Where(r => r.Kind is SyncKind.Snippet or SyncKind.Action && !r.Deleted && r.Applied is not null && !local.ContainsKey((r.Kind, r.Uid)))
            .ToList();

    public bool IsMassDeletion(IReadOnlyList<SyncRecord> vanished) => vanished.GroupBy(r => r.Kind).Any(g =>
        g.Count() >= MassDeletionMinimum
        && g.Count() * 2 > _state.Records.Values.Count(r => r.Kind == g.Key && !r.Deleted && r.Applied is not null));

    /// <summary>Records the changes made on this computer. Returns how many there were.</summary>
    public int Scan()
    {
        var local = _local.Export();
        int changes = 0;

        foreach (var record in Vanished(local))
        {
            record.Deleted = true;
            record.Payload = record.Applied = record.Note = null;
            record.Pending = false;
            record.Held.Clear();
            Bump(record);
            changes++;
        }

        foreach (var ((kind, uid), payload) in local)
        {
            if (!_state.Records.TryGetValue((kind, uid), out var record))
            {
                record = new SyncRecord { Kind = kind, Uid = uid, Payload = payload, Applied = payload };
                if (!_local.IsUntouched(kind, uid, payload))
                {
                    Bump(record);
                    changes++;
                }
                _state.Records[(kind, uid)] = record;
                continue;
            }
            if (record.Applied is not null && SyncPayload.Same(kind, payload, record.Applied)) continue;
            // A received version that could not be applied here must not be replaced by an edit of the older copy.
            if (record.Pending && record.Applied is not null)
            {
                record.Applied = payload;
                continue;
            }

            string published = Restore(record, payload);
            record.Applied = payload;
            if (!record.Deleted && SyncPayload.Same(kind, published, record.Payload)) continue;
            record.Payload = published;
            record.Deleted = record.Pending = false;
            if (record.Held.Count == 0) record.Note = null;
            Bump(record);
            changes++;
        }
        return changes;
    }

    private void Bump(SyncEntry entry)
    {
        entry.Version[Me] = entry.Version.GetValueOrDefault(Me) + 1;
        entry.ChangedBy = _machine;
    }

    /// <summary>
    /// This computer's copy with the published values put back in the fields it could not take. A held field the user has set
    /// to something else since is theirs now.
    /// </summary>
    private static string Restore(SyncRecord record, string local)
    {
        if (record.Held.Count == 0 || SyncPayload.Parse(local) is not JsonObject here || SyncPayload.Parse(record.Payload) is not JsonObject published)
            return local;
        foreach (var (field, substitute) in HeldFields)
        {
            if (!record.Held.ContainsKey(field)) continue;
            if (string.Equals(SyncPayload.Text(here, field), substitute, StringComparison.OrdinalIgnoreCase)) here[field] = published[field]?.DeepClone();
            else record.Held.Remove(field);
        }
        return SyncPayload.Canonical(here);
    }

    // ---------------------------------------------------- what came from others

    public void Merge(IEnumerable<SyncDeviceFile> files)
    {
        var ordered = files.OrderBy(f => f.DeviceId, StringComparer.Ordinal).ToList();
        foreach (var file in ordered)
            foreach (var (old, kept) in file.Aliases)
                AddAlias(old, kept);
        ApplyAliases();

        foreach (var file in ordered)
        {
            var theirs = file.Items.Select(e => (e.Kind, Resolve(e.Kind, e.Uid))).ToHashSet();
            foreach (var entry in file.Items)
            {
                string uid = Resolve(entry.Kind, entry.Uid);
                if (!_state.Records.ContainsKey((entry.Kind, uid)) && !entry.Deleted && entry.Kind is SyncKind.Snippet or SyncKind.Action)
                {
                    uid = Unify(entry.Kind, uid, entry.Payload, theirs);
                    theirs.Add((entry.Kind, uid));
                }
                Take(entry, uid, file);
            }
        }
    }

    private void Take(SyncEntry entry, string uid, SyncDeviceFile file)
    {
        var key = (entry.Kind, uid);
        if (!_state.Records.TryGetValue(key, out var record))
        {
            _state.Records[key] = new SyncRecord
            {
                Kind = entry.Kind, Uid = uid, Payload = entry.Payload, Deleted = entry.Deleted,
                Version = new(entry.Version), ChangedBy = entry.ChangedBy, Pending = !entry.Deleted,
            };
            return;
        }

        var order = VersionVector.Compare(record.Version, entry.Version);
        if (order == VersionVector.Order.Before)
        {
            bool nothingToDo = record.Applied is not null && !entry.Deleted && SyncPayload.Same(entry.Kind, record.Payload, entry.Payload);
            record.Payload = entry.Payload;
            record.Deleted = entry.Deleted;
            record.Version = new(entry.Version);
            record.ChangedBy = entry.ChangedBy;
            record.Pending = !nothingToDo;
        }
        else if (order == VersionVector.Order.Concurrent)
        {
            if (SyncPayload.Same(entry.Kind, record.Payload, entry.Payload))
            {
                record.Version = VersionVector.Merge(record.Version, entry.Version);
            }
            else
            {
                _state.Conflicts.RemoveAll(c => c.Kind == entry.Kind && c.Uid == uid && c.DeviceId == file.DeviceId);
                _state.Conflicts.Add(new SyncConflict
                {
                    Kind = entry.Kind, Uid = uid, Payload = entry.Payload, Deleted = entry.Deleted, Version = new(entry.Version),
                    ChangedBy = entry.ChangedBy, DeviceId = file.DeviceId, DeviceName = file.DeviceName,
                });
            }
        }
        Settle(record);
    }

    /// <summary>Drops the conflicts this record has already seen, or now agrees with.</summary>
    private void Settle(SyncRecord record)
    {
        foreach (var conflict in _state.Conflicts.Where(c => c.Kind == record.Kind && c.Uid == record.Uid).ToList())
        {
            bool seen = VersionVector.Compare(conflict.Version, record.Version) is VersionVector.Order.Before or VersionVector.Order.Equal;
            bool agrees = SyncPayload.Same(record.Kind, record.Payload, conflict.Payload);
            if (!seen && !agrees) continue;
            if (!seen) record.Version = VersionVector.Merge(record.Version, conflict.Version);
            _state.Conflicts.Remove(conflict);
        }
    }

    // ------------------------------------------- the same item under two names

    /// <summary>
    /// A snippet or action created on each computer on its own (the examples of a first run, or the same thing typed twice):
    /// when each side has exactly one by that name the other does not know, they are one item. The smaller identity is kept,
    /// so both computers choose the same.
    /// </summary>
    private string Unify(SyncKind kind, string uid, string? payload, ISet<(SyncKind, string)> theirs)
    {
        string name = Name(payload);
        if (name.Length == 0) return uid;
        var same = _state.Records.Values
            .Where(r => r.Kind == kind && !r.Deleted && r.Applied is not null && !theirs.Contains((kind, r.Uid))
                && Name(r.Payload).Equals(name, StringComparison.CurrentCultureIgnoreCase))
            .Take(2).ToList();
        if (same.Count != 1) return uid;

        string mine = same[0].Uid;
        if (string.CompareOrdinal(uid, mine) < 0)
        {
            AddAlias(mine, uid);
            Move(same[0], uid);
            return uid;
        }
        AddAlias(uid, mine);
        return mine;
    }

    private static string Name(string? payload) => SyncPayload.Text(SyncPayload.Parse(payload), "name").Trim();

    private void AddAlias(string old, string kept)
    {
        // Always from the larger to the smaller identity: no cycles, and everyone ends at the same one.
        if (string.CompareOrdinal(kept, old) < 0) _state.Aliases[old] = kept;
    }

    private string Resolve(SyncKind kind, string uid)
    {
        if (kind is not (SyncKind.Snippet or SyncKind.Action)) return uid;
        while (_state.Aliases.TryGetValue(uid, out var next)) uid = next;
        return uid;
    }

    private void ApplyAliases()
    {
        foreach (var record in _state.Records.Values.ToList())
        {
            string kept = Resolve(record.Kind, record.Uid);
            if (kept == record.Uid) continue;
            if (!_state.Records.ContainsKey((record.Kind, kept))) Move(record, kept);
            else if (record.Applied is null)
            {
                _state.Records.Remove((record.Kind, record.Uid));
                _state.Conflicts.RemoveAll(c => c.Kind == record.Kind && c.Uid == record.Uid);
            }
        }
    }

    private void Move(SyncRecord record, string uid)
    {
        _local.Rename(record.Kind, record.Uid, uid);
        _state.Records.Remove((record.Kind, record.Uid));
        foreach (var conflict in _state.Conflicts.Where(c => c.Kind == record.Kind && c.Uid == record.Uid)) conflict.Uid = uid;
        record.Uid = uid;
        _state.Records[(record.Kind, uid)] = record;
    }

    // ---------------------------------------------------------------- applying

    /// <summary>Whether applying would change or delete something this computer has.</summary>
    public bool WouldChangeSomething => _state.Records.Values.Any(r => r.Pending && r.Applied is not null);

    /// <summary>Puts the received changes into the local data. Returns how many items changed here.</summary>
    /// <param name="retry">Try again what did not fit here before (a trigger or hotkey that was taken).</param>
    /// <param name="trusted">Items being restored from this computer's own memory: no approval to ask.</param>
    public int ApplyPending(bool retry, ISet<string>? trusted = null)
    {
        var due = _state.Records.Values
            .Where(r => r.Pending || (retry && !r.Deleted && (r.Held.ContainsKey("trigger") || r.Held.ContainsKey("hotkey"))))
            .ToList();
        if (due.Any(r => r.Kind == SyncKind.Action)
            && _state.Records.TryGetValue((SyncKind.StartMenu, SyncLocalData.LayoutUid), out var layout) && layout.Note is not null && !due.Contains(layout))
            due.Add(layout);   // its missing pins may have arrived

        int changed = 0;
        foreach (var record in due.Where(r => r.Deleted)) changed += Apply(record, () => Delete(record));
        foreach (var record in due.Where(r => !r.Deleted && r.Kind == SyncKind.Snippet).ToList())
            changed += Apply(record, () => Take(record, _local.ApplySnippet(record.Uid, record.Payload!)));
        foreach (var record in due.Where(r => !r.Deleted && r.Kind == SyncKind.Action).ToList())
        {
            bool own = trusted?.Contains(record.Uid) == true;
            changed += Apply(record, () =>
            {
                if (own) _local.ApplyTrustedAction(record.Uid, record.Payload!);
                else Take(record, _local.ApplyAction(record.Uid, record.Payload!, record.Held.ContainsKey("enabled")));
            });
        }
        changed += ApplySettings(due.Where(r => !r.Deleted && r.Kind == SyncKind.Setting).ToList());
        foreach (var record in due.Where(r => !r.Deleted && r.Kind == SyncKind.StartMenu))
            changed += Apply(record, () => Take(record, _local.ApplyLayout(record.Payload!)));
        return changed;
    }

    private void Delete(SyncRecord record)
    {
        _local.Delete(record.Kind, record.Uid);
        record.Held.Clear();
        record.Note = null;
    }

    private static void Take(SyncRecord record, ApplyResult result)
    {
        record.Held = result.Held;
        record.Note = result.Note;
    }

    private int Apply(SyncRecord record, Action apply)
    {
        string? before = record.Applied;
        try
        {
            apply();
            record.Pending = false;
        }
        catch (Exception ex) when (ex is SnippetValidationException or ActionValidationException or JsonException or NotSupportedException)
        {
            record.Note = $"Um item recebido não pôde ser aplicado neste computador: {ex.Message}";
        }
        record.Applied = record.Deleted && !record.Pending ? null : _local.ExportOne(record.Kind, record.Uid);
        return record.Applied == before ? 0 : 1;
    }

    private int ApplySettings(IReadOnlyList<SyncRecord> records)
    {
        if (records.Count == 0) return 0;
        var before = records.ToDictionary(r => r, r => r.Applied);
        try
        {
            _local.ApplySettings(records.ToDictionary(r => r.Uid, r => r.Payload!));
            foreach (var record in records)
            {
                record.Pending = false;
                record.Note = null;
            }
        }
        catch (JsonException ex)
        {
            foreach (var record in records) record.Note = $"Um ajuste recebido não pôde ser aplicado: {ex.Message}";
        }
        foreach (var record in records) record.Applied = _local.ExportOne(record.Kind, record.Uid);
        return records.Count(r => r.Applied != before[r]);
    }

    // ----------------------------------------------------------------- choices

    public static string Id(SyncConflict c) => $"{c.Kind}/{c.Uid}/{c.DeviceId}";

    /// <summary>Keeps this computer's version; the choice travels, so the other one takes it too.</summary>
    public void KeepMine(SyncConflict conflict)
    {
        var record = _state.Records[(conflict.Kind, conflict.Uid)];
        record.Version = VersionVector.Merge(record.Version, conflict.Version);
        Bump(record);
        _state.Conflicts.Remove(conflict);
        Settle(record);
    }

    public void KeepTheirs(SyncConflict conflict)
    {
        var record = _state.Records[(conflict.Kind, conflict.Uid)];
        record.Version = VersionVector.Merge(record.Version, conflict.Version);
        record.Payload = conflict.Payload;
        record.Deleted = conflict.Deleted;
        record.Pending = true;
        record.Held.Remove("trigger");
        record.Held.Remove("hotkey");
        Bump(record);
        _state.Conflicts.Remove(conflict);
        Settle(record);
    }

    /// <summary>Keeps this computer's version and adds the other one as a new item, without its trigger or hotkey.</summary>
    public void KeepBoth(SyncConflict conflict)
    {
        if (SyncPayload.Parse(conflict.Payload) is not JsonObject copy) return;
        copy["name"] = $"{SyncPayload.Text(copy, "name")} ({conflict.DeviceName})";
        foreach (var field in new[] { "trigger", "hotkey" })
        {
            if (copy.ContainsKey(field)) copy[field] = "";
        }
        var record = new SyncRecord { Kind = conflict.Kind, Uid = ItemIdentity.New(), Payload = SyncPayload.Canonical(copy), Pending = true };
        Bump(record);
        _state.Records[(record.Kind, record.Uid)] = record;
        KeepMine(conflict);
    }
}
