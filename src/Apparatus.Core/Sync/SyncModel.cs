namespace Apparatus.Core.Sync;

/// <summary>What is kept in step between computers. Stored by name: never rename a value.</summary>
public enum SyncKind
{
    Snippet,
    Action,
}

/// <summary>On which computers a snippet or action exists.</summary>
/// <param name="OnlyHere">Never leaves this computer.</param>
/// <param name="Devices">The computers it is for; null is every computer.</param>
public sealed record SyncAvailability(bool OnlyHere, IReadOnlyList<string>? Devices = null)
{
    public static readonly SyncAvailability Everywhere = new(false);
    public static readonly SyncAvailability Here = new(true);

    public static SyncAvailability On(IEnumerable<string> devices) => new(false, devices.ToList());
}

/// <summary>A shared item that is not on this computer, and the computers that have it.</summary>
public sealed record SyncElsewhere(SyncKind Kind, string Uid, string Name, IReadOnlyList<string> On);

/// <summary>
/// Which changes of each computer a version of an item includes (a version vector). Clocks differ between computers, so dates
/// cannot tell which version is newer; counters per computer can, and they also tell when neither version saw the other.
/// </summary>
public static class VersionVector
{
    public enum Order
    {
        Equal,
        /// <summary>The first is older: the second includes everything it has.</summary>
        Before,
        /// <summary>The first is newer.</summary>
        After,
        /// <summary>Each has changes the other never saw.</summary>
        Concurrent,
    }

    public static Order Compare(IReadOnlyDictionary<string, long> a, IReadOnlyDictionary<string, long> b)
    {
        bool aMore = a.Any(p => p.Value > b.GetValueOrDefault(p.Key));
        bool bMore = b.Any(p => p.Value > a.GetValueOrDefault(p.Key));
        return aMore && bMore ? Order.Concurrent : aMore ? Order.After : bMore ? Order.Before : Order.Equal;
    }

    public static Dictionary<string, long> Merge(IReadOnlyDictionary<string, long> a, IReadOnlyDictionary<string, long> b)
    {
        var merged = new Dictionary<string, long>(a);
        foreach (var (key, value) in b)
        {
            if (value > merged.GetValueOrDefault(key)) merged[key] = value;
        }
        return merged;
    }
}

/// <summary>One item as a computer publishes it.</summary>
public class SyncEntry
{
    public SyncKind Kind { get; set; }

    /// <summary>The identity of the snippet or action.</summary>
    public string Uid { get; set; } = "";

    public Dictionary<string, long> Version { get; set; } = new();

    public bool Deleted { get; set; }

    /// <summary>The item as JSON text; null when deleted. Holds nothing that only makes sense on one computer.</summary>
    public string? Payload { get; set; }

    /// <summary>Name of the computer that made this version (for the user, never for decisions).</summary>
    public string ChangedBy { get; set; } = "";

    /// <summary>The computers the item is for (ids); null is every computer.</summary>
    public List<string>? Devices { get; set; }
}

/// <summary>The file each computer writes: everything it knows, including what was deleted.</summary>
public sealed class SyncDeviceFile
{
    public const int CurrentFormat = 1;

    public int Format { get; set; } = CurrentFormat;

    public string DeviceId { get; set; } = "";

    public string DeviceName { get; set; } = "";

    /// <summary>Identities found to be the same item (old → kept), so that every computer converges on one.</summary>
    public Dictionary<string, string> Aliases { get; set; } = new();

    public List<SyncEntry> Items { get; set; } = new();

    /// <summary>This computer's settings and Start menu, for others to copy; null when the user does not offer them.</summary>
    public SyncProfile? Profile { get; set; }
}

/// <summary>An item as this computer remembers it, in its local folder.</summary>
public sealed class SyncRecord : SyncEntry
{
    /// <summary>What the item looked like here the last time it was in step; a difference from it is a change made here.</summary>
    public string? Applied { get; set; }

    /// <summary>
    /// Fields this computer's copy cannot have as published ("enabled" while an action waits for approval, a trigger or hotkey
    /// already taken here): field → the value it has here instead. The published value is kept.
    /// </summary>
    public Dictionary<string, string> Held { get; set; } = new();

    /// <summary>Why the item is not here as published, for the user.</summary>
    public string? Note { get; set; }

    /// <summary>
    /// Actions only: which steps the user of this computer accepted, by having them switched on here or writing them here.
    /// A received action switched on with other steps waits for approval. Never published.
    /// </summary>
    public string? Approved { get; set; }

    /// <summary>A received change still to be applied to the local data.</summary>
    public bool Pending { get; set; }

    /// <summary>The user keeps this item to this computer: what happens to it is never published.</summary>
    public bool OnlyHere { get; set; }
}

/// <summary>Another computer's version of an item that was also changed here: both are kept until the user chooses.</summary>
public sealed class SyncConflict : SyncEntry
{
    public string DeviceId { get; set; } = "";

    public string DeviceName { get; set; } = "";
}

/// <summary>A conflict, worded for the screen.</summary>
public sealed record SyncConflictInfo(
    string Id, SyncKind Kind, string Title, string OtherDevice, bool DeletedHere, bool DeletedThere, string Here, string There, bool CanKeepBoth);

/// <summary>An action received from another computer that stays off until the user approves it here.</summary>
public sealed record SyncApproval(string Uid, long ActionId, string Name, string From, string Steps);

public enum SyncOutcome
{
    /// <summary>No folder.</summary>
    Off,
    Synced,
    /// <summary>The folder has data of other computers and the user has not agreed to combine it with this one's.</summary>
    NeedsJoin,
    NeedsPassword,
    /// <summary>The cloud service no longer accepts this computer: the user has to connect again.</summary>
    NeedsSignIn,
    /// <summary>Many items vanished from this computer at once: deleting them everywhere takes a confirmation.</summary>
    MassDeletion,
    Failed,
}

public sealed record SyncReport(SyncOutcome Outcome)
{
    /// <summary>How many items were changed here by what came from other computers.</summary>
    public int Received { get; init; }

    public IReadOnlyList<SyncConflictInfo> Conflicts { get; init; } = Array.Empty<SyncConflictInfo>();

    public IReadOnlyList<SyncApproval> Approvals { get; init; } = Array.Empty<SyncApproval>();

    /// <summary>Things the user should know that do not stop the sync.</summary>
    public IReadOnlyList<string> Notices { get; init; } = Array.Empty<string>();

    /// <summary>Names of the other computers found in the folder.</summary>
    public IReadOnlyList<string> Devices { get; init; } = Array.Empty<string>();

    public int Vanished { get; init; }

    /// <summary>Computers whose settings can be copied.</summary>
    public IReadOnlyList<SyncDevice> Profiles { get; init; } = Array.Empty<SyncDevice>();
}
