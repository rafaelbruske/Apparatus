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
            .Where(r => !r.Deleted && r.Applied is not null && !local.ContainsKey((r.Kind, r.Uid)))
            .ToList();

    public bool IsMassDeletion(IReadOnlyList<SyncRecord> vanished) => vanished.GroupBy(r => r.Kind).Any(g =>
        g.Count() >= MassDeletionMinimum
        && g.Count() * 2 > _state.Records.Values.Count(r => r.Kind == g.Key && !r.Deleted && r.Applied is not null));

    /// <summary>Whether the item is meant to exist on this computer.</summary>
    public bool IsForHere(SyncEntry entry) => entry.Devices is null || entry.Devices.Contains(Me);

    /// <summary>Records the changes made on this computer. Returns how many there were.</summary>
    public int Scan()
    {
        var local = _local.Export();
        int changes = 0;

        foreach (var record in Vanished(local))
        {
            record.Payload = record.Applied = record.Note = null;
            record.Pending = false;
            record.Held.Clear();
            record.Deleted = true;
            // Deleting a private item says nothing to anyone.
            if (record.OnlyHere)
            {
                if (record.Version.Count == 0) _state.Records.Remove((record.Kind, record.Uid));
                continue;
            }
            Bump(record);
            changes++;
        }

        foreach (var ((kind, uid), payload) in local)
        {
            if (ScanOne(kind, uid, payload)) changes++;
        }
        return changes;
    }

    private bool ScanOne(SyncKind kind, string uid, string payload)
    {
        if (!_state.Records.TryGetValue((kind, uid), out var record))
        {
            record = new SyncRecord { Kind = kind, Uid = uid, Payload = payload, Applied = payload };
            Accept(record, payload, written: true);
            Bump(record);
            _state.Records[(kind, uid)] = record;
            return true;
        }
        // Editing an action that is waiting does not approve it: only switching it on does.
        Accept(record, payload, written: !record.Held.ContainsKey("enabled")
            && (record.Applied is null || !SyncLocalData.SameSteps(record.Applied, payload)));
        if (record.OnlyHere)
        {
            record.Payload = record.Applied = payload;
            record.Deleted = false;
            return false;
        }
        if (record.Applied is not null && SyncPayload.Same(payload, record.Applied)) return false;
        // A received version that could not be applied here must not be replaced by an edit of the older copy.
        if (record.Pending && record.Applied is not null)
        {
            record.Applied = payload;
            return false;
        }

        string published = Restore(record, payload);
        record.Applied = payload;
        // The user brought back, or imported, something that was not meant to be here: from now on it is.
        bool arrived = !IsForHere(record);
        if (arrived) record.Devices!.Add(Me);
        if (!arrived && !record.Deleted && SyncPayload.Same(published, record.Payload)) return false;
        record.Payload = published;
        record.Deleted = record.Pending = false;
        if (record.Held.Count == 0) record.Note = null;
        Bump(record);
        return true;
    }

    /// <summary>Remembers the steps of an action the user of this computer accepted (see <see cref="SyncRecord.Approved"/>).</summary>
    private static void Accept(SyncRecord record, string local, bool written)
    {
        if (record.Kind == SyncKind.Action && (written || SyncLocalData.IsSwitchedOn(local))) record.Approved = SyncLocalData.StepsKey(local);
    }

    // ------------------------------------------------------- where it exists

    public SyncAvailability Availability(SyncKind kind, string uid) =>
        !_state.Records.TryGetValue((kind, uid), out var record) ? SyncAvailability.Everywhere
        : record.OnlyHere ? SyncAvailability.Here
        : record.Devices is null ? SyncAvailability.Everywhere : SyncAvailability.On(record.Devices);

    /// <summary>Says on which computers an item exists. What this changes here is applied by <see cref="ApplyPending"/>.</summary>
    public void SetAvailability(SyncKind kind, string uid, SyncAvailability availability)
    {
        bool known = _state.Records.ContainsKey((kind, uid));
        if (_local.ExportOne(kind, uid) is { } payload) ScanOne(kind, uid, payload);
        if (!_state.Records.TryGetValue((kind, uid), out var record)) return;

        if (availability.OnlyHere)
        {
            if (record.OnlyHere) return;
            // Others are told to drop what they were given; something never published stays unknown to them.
            if (!known) record.Version.Clear();
            else if (record.Version.Count > 0) Bump(record);
            record.OnlyHere = true;
            record.Devices = null;
            _state.Conflicts.RemoveAll(c => c.Kind == kind && c.Uid == uid);
            return;
        }

        var devices = availability.Devices?.Distinct().Order(StringComparer.Ordinal).ToList();
        if (devices is { Count: 0 }) return;   // an item has to be somewhere
        if (!record.OnlyHere && SyncPayload.SameDevices(record.Devices, devices)) return;
        record.OnlyHere = false;
        record.Devices = devices;
        record.Deleted = false;
        Bump(record);
        record.Pending = IsForHere(record) ? record.Applied is null : record.Applied is not null;
    }

    /// <summary>After joining without sharing: what only this computer has stays private.</summary>
    public void KeepPrivate(IEnumerable<SyncDeviceFile> others)
    {
        var shared = others.SelectMany(f => f.Items).Where(e => !e.Deleted).Select(e => (e.Kind, Resolve(e.Uid))).ToHashSet();
        foreach (var record in _state.Records.Values.Where(r => !r.Deleted && r.Applied is not null && !shared.Contains((r.Kind, r.Uid))))
        {
            record.OnlyHere = true;
            record.Devices = null;
            record.Version.Clear();
        }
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

    /// <param name="sharing">False when joining without sharing: then only identical items are taken as one.</param>
    public void Merge(IEnumerable<SyncDeviceFile> files, bool sharing = true)
    {
        var ordered = files.OrderBy(f => f.DeviceId, StringComparer.Ordinal).ToList();
        foreach (var file in ordered)
            foreach (var (old, kept) in file.Aliases)
                AddAlias(old, kept);
        ApplyAliases();

        foreach (var file in ordered)
        {
            var theirs = file.Items.Select(e => (e.Kind, Resolve(e.Uid))).ToHashSet();
            foreach (var entry in file.Items)
            {
                string uid = Resolve(entry.Uid);
                if (!_state.Records.ContainsKey((entry.Kind, uid)) && !entry.Deleted && IsForHere(entry))
                {
                    uid = Unify(entry, uid, file.DeviceId, theirs, sharing);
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
                Kind = entry.Kind, Uid = uid, Payload = entry.Payload, Deleted = entry.Deleted, Devices = entry.Devices?.ToList(),
                Version = new(entry.Version), ChangedBy = entry.ChangedBy, Pending = !entry.Deleted && IsForHere(entry),
            };
            return;
        }
        if (record.OnlyHere) return;   // this computer's copy is its own

        var order = VersionVector.Compare(record.Version, entry.Version);
        if (order == VersionVector.Order.Before)
        {
            bool wanted = !entry.Deleted && IsForHere(entry);
            bool nothingToDo = wanted
                ? record.Applied is not null && !record.Deleted && SyncPayload.Same(record.Payload, entry.Payload)
                : record.Applied is null;
            record.Payload = entry.Payload;
            record.Deleted = entry.Deleted;
            record.Devices = entry.Devices?.ToList();
            record.Version = new(entry.Version);
            record.ChangedBy = entry.ChangedBy;
            record.Pending = !nothingToDo;
        }
        else if (order == VersionVector.Order.Concurrent)
        {
            if (SyncPayload.SameVersion(record, entry))
            {
                record.Version = VersionVector.Merge(record.Version, entry.Version);
            }
            else
            {
                _state.Conflicts.RemoveAll(c => c.Kind == entry.Kind && c.Uid == uid && c.DeviceId == file.DeviceId);
                _state.Conflicts.Add(new SyncConflict
                {
                    Kind = entry.Kind, Uid = uid, Payload = entry.Payload, Deleted = entry.Deleted, Devices = entry.Devices?.ToList(),
                    Version = new(entry.Version), ChangedBy = entry.ChangedBy, DeviceId = file.DeviceId, DeviceName = file.DeviceName,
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
            bool agrees = SyncPayload.SameVersion(record, conflict);
            if (!seen && !agrees) continue;
            if (!seen) record.Version = VersionVector.Merge(record.Version, conflict.Version);
            _state.Conflicts.Remove(conflict);
        }
    }

    // ------------------------------------------- the same item under two names

    /// <summary>
    /// A snippet or action created on each computer on its own (the examples of a first run, or the same thing typed twice):
    /// when each side has exactly one by that name the other does not know, and both are meant for both, they are one item. The
    /// smaller identity is kept, so both computers choose the same.
    /// </summary>
    private string Unify(SyncEntry entry, string uid, string device, ISet<(SyncKind, string)> theirs, bool sharing)
    {
        string name = Name(entry.Payload);
        if (name.Length == 0) return uid;
        var same = _state.Records.Values
            .Where(r => r.Kind == entry.Kind && !r.Deleted && !r.OnlyHere && r.Applied is not null && !theirs.Contains((r.Kind, r.Uid))
                && (r.Devices is null || r.Devices.Contains(device))
                && Name(r.Payload).Equals(name, StringComparison.CurrentCultureIgnoreCase))
            .Take(2).ToList();
        if (same.Count != 1 || (!sharing && !SyncPayload.Same(same[0].Payload, entry.Payload))) return uid;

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

    private string Resolve(string uid)
    {
        while (_state.Aliases.TryGetValue(uid, out var next)) uid = next;
        return uid;
    }

    private void ApplyAliases()
    {
        foreach (var record in _state.Records.Values.ToList())
        {
            string kept = Resolve(record.Uid);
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
    public int ApplyPending(bool retry)
    {
        var due = _state.Records.Values
            .Where(r => r.Pending || (retry && r.Applied is not null && (r.Held.ContainsKey("trigger") || r.Held.ContainsKey("hotkey"))))
            .ToList();
        bool Wanted(SyncRecord r) => !r.Deleted && IsForHere(r);

        int changed = 0;
        foreach (var record in due.Where(r => !Wanted(r))) changed += Apply(record, () => Delete(record));
        foreach (var record in due.Where(r => Wanted(r) && r.Kind == SyncKind.Snippet).ToList())
            changed += Apply(record, () => Take(record, _local.ApplySnippet(record.Uid, record.Payload!)));
        foreach (var record in due.Where(r => Wanted(r) && r.Kind == SyncKind.Action).ToList())
            changed += Apply(record, () => Take(record, _local.ApplyAction(record.Uid, record.Payload!, record.Approved)));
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
        record.Applied = _local.ExportOne(record.Kind, record.Uid);
        return record.Applied == before ? 0 : 1;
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
        record.Devices = conflict.Devices?.ToList();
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
        var mine = _state.Records[(conflict.Kind, conflict.Uid)];
        var record = new SyncRecord
        {
            Kind = conflict.Kind, Uid = ItemIdentity.New(), Payload = SyncPayload.Canonical(copy), Devices = mine.Devices?.ToList(), Pending = true,
        };
        Bump(record);
        _state.Records[(record.Kind, record.Uid)] = record;
        KeepMine(conflict);
    }
}
