namespace Apparatus.Core.Sync;

/// <summary>One computer's file in the storage.</summary>
/// <param name="Reference">How the storage finds it again (a path, a file id).</param>
/// <param name="Version">Changes when the content does, as far as the storage can tell without reading it.</param>
public sealed record SyncStoredFile(string DeviceId, string Reference, string Version);

/// <summary>
/// Where the computers leave their files: a folder carried by a cloud program, or a cloud service the app talks to.
/// The merge does not care which. Failures to reach it are <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>.
/// </summary>
public interface ISyncStorage
{
    /// <summary>Tells one storage from another: a change means this computer has to agree to be combined again.</summary>
    string Id { get; }

    /// <summary>The device files there. May use the network.</summary>
    IReadOnlyList<SyncStoredFile> List();

    byte[] Read(SyncStoredFile file);

    /// <summary>Whether the device's file is there, as far as the last listing or write knows. Must be cheap: no network.</summary>
    bool Contains(string deviceId);

    /// <summary>Creates or replaces one device's file, never leaving half a file behind.</summary>
    void Write(string deviceId, byte[] data);

    /// <summary>A file of the single-file format is still there.</summary>
    bool HasOldFile { get; }
}

/// <summary>A folder that Google Drive, OneDrive, Dropbox or similar keeps the same on every computer.</summary>
public sealed class FolderSyncStorage : ISyncStorage
{
    private readonly string _folder;

    public FolderSyncStorage(string folder) => _folder = folder;

    public string Id => _folder;

    private string Directory_ => Path.Combine(_folder, SyncEngine.FolderName);

    private string PathOf(string deviceId) => Path.Combine(Directory_, deviceId + SyncEngine.Extension);

    public IReadOnlyList<SyncStoredFile> List()
    {
        if (!Directory.Exists(Directory_)) return Array.Empty<SyncStoredFile>();
        return Directory.GetFiles(Directory_, "*" + SyncEngine.Extension)
            .Select(p => new SyncStoredFile(Path.GetFileNameWithoutExtension(p), p, ""))
            .ToList();
    }

    public byte[] Read(SyncStoredFile file)
    {
        using var stream = new FileStream(file.Reference, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    public bool Contains(string deviceId) => File.Exists(PathOf(deviceId));

    public void Write(string deviceId, byte[] data)
    {
        Directory.CreateDirectory(Directory_);
        string path = PathOf(deviceId), temp = path + ".tmp";
        File.WriteAllBytes(temp, data);
        File.Move(temp, path, overwrite: true);
    }

    public bool HasOldFile => File.Exists(Path.Combine(_folder, SyncEngine.OldFileName));
}
