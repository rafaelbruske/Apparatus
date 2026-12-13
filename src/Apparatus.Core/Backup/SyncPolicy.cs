namespace Apparatus.Core.Backup;

public enum SyncDecision
{
    /// <summary>Safe to replace the file in the sync folder with this computer's backup.</summary>
    Write,

    /// <summary>The file holds changes from another computer that this one has not seen; overwriting would lose them.</summary>
    HoldBackConflict,

    /// <summary>The file is encrypted and this computer cannot open it (no password, or another one).</summary>
    HoldBackPassword,

    /// <summary>There is a file, but it cannot be read (still arriving, damaged, or from a newer version). It is not ours to replace.</summary>
    HoldBackUnreadable,

    /// <summary>This computer has nothing to add to the file in the folder.</summary>
    UpToDate,

    /// <summary>Something left out of an import was changed here; writing would replace the file's version. Only the user may decide that.</summary>
    HoldBackSkipped,
}

public enum FolderFileState
{
    Absent,
    Readable,
    NeedsPassword,
    WrongPassword,
    Unreadable,
}

/// <summary>What is in the sync folder, as far as this computer can tell.</summary>
public sealed record FolderFile(FolderFileState State, BackupContent? Content = null, bool Encrypted = false, string Problem = "")
{
    public BackupManifest? Manifest => Content?.Manifest;
}

/// <summary>
/// The rules of the "sync folder" (a folder kept in sync by OneDrive, Google Drive, Dropbox or similar): one backup file, last writer
/// wins except that a computer never overwrites a newer file written by another computer before having seen it, nor a file it
/// cannot read.
/// </summary>
public static class SyncPolicy
{
    public const string FileName = "Apparatus.apparatus";

    /// <param name="existing">The manifest of the file now in the folder, or null when there is none.</param>
    /// <param name="thisMachine">Name of this computer.</param>
    /// <param name="seenUtc">Creation time of the newest file from another computer that this one has imported or already overwritten knowingly.</param>
    public static SyncDecision BeforeWrite(BackupManifest? existing, string thisMachine, DateTime seenUtc)
    {
        if (existing is null) return SyncDecision.Write;
        return IsUnseenFromElsewhere(existing, thisMachine, seenUtc) ? SyncDecision.HoldBackConflict : SyncDecision.Write;
    }

    public static SyncDecision BeforeWriteOver(FolderFile file, string thisMachine, DateTime seenUtc) => file.State switch
    {
        FolderFileState.Absent => SyncDecision.Write,
        FolderFileState.Readable => BeforeWrite(file.Manifest, thisMachine, seenUtc),
        FolderFileState.NeedsPassword or FolderFileState.WrongPassword => SyncDecision.HoldBackPassword,
        _ => SyncDecision.HoldBackUnreadable,
    };

    /// <summary>True when the file was written by another computer after the last one this computer has seen.</summary>
    public static bool IsUnseenFromElsewhere(BackupManifest existing, string thisMachine, DateTime seenUtc) =>
        !string.Equals(existing.Machine, thisMachine, StringComparison.OrdinalIgnoreCase) && existing.CreatedUtc > seenUtc;
}
