using System.Text.Json;
using System.Text.Json.Serialization;

namespace Apparatus.Core.Sync;

/// <summary>What this computer remembers about the sync (in its local folder, never synced).</summary>
internal sealed class SyncState
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    public string DeviceId { get; set; } = "";

    public string Machine { get; set; } = "";

    public string Folder { get; set; } = "";

    /// <summary>The user agreed to combine this computer's data with the folder's.</summary>
    public bool Joined { get; set; }

    public Dictionary<string, string> Aliases { get; set; } = new();

    public List<SyncConflict> Conflicts { get; set; } = new();

    /// <summary>Hash of what was last written to this computer's file.</summary>
    public string Published { get; set; } = "";

    [JsonIgnore]
    public Dictionary<(SyncKind, string), SyncRecord> Records { get; private set; } = new();

    public List<SyncRecord> Items
    {
        get => Records.Values.ToList();
        set => Records = (value ?? new()).ToDictionary(r => (r.Kind, r.Uid));
    }

    public static SyncState Load(string file, string machine)
    {
        SyncState? state = null;
        try
        {
            if (File.Exists(file)) state = JsonSerializer.Deserialize<SyncState>(File.ReadAllText(file), Json);
        }
        catch (Exception ex) when (ex is IOException or JsonException or ArgumentException)
        {
            AppLog.Warn($"Reading the sync state failed: {ex.Message}");
        }
        state ??= new SyncState();
        // A profile copied to another computer must not write over the file of the one it came from.
        if (state.DeviceId.Length == 0 || !state.Machine.Equals(machine, StringComparison.OrdinalIgnoreCase))
        {
            state.DeviceId = Guid.NewGuid().ToString("N");
            state.Machine = machine;
            state.Published = "";
        }
        return state;
    }

    public void Save(string file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(this, Json));
            File.Move(file + ".tmp", file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Saving the sync state failed: {ex.Message}");
        }
    }
}
