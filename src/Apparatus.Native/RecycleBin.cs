using System.Runtime.InteropServices;

namespace Apparatus.Native;

/// <summary>Deleting through the shell, so what the user removes can be brought back.</summary>
public static class RecycleBin
{
    private const uint FoDelete = 3;

    // FOF_SILENT, FOF_NOCONFIRMATION, FOF_ALLOWUNDO and FOF_NOERRORUI: the caller asks and reports. FOF_WANTNUKEWARNING still
    // makes Windows ask before deleting for good, which happens where there is no Recycle Bin (a network folder).
    private const ushort Flags = 0x0004 | 0x0010 | 0x0040 | 0x0400 | 0x4000;

    // SHFILEOPSTRUCTW, with the default packing of 64-bit Windows.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileOperation
    {
        public nint Window;
        public uint Function;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
        public nint NameMappings;
        public string? ProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref FileOperation operation);

    /// <summary>Moves a file or folder to the Recycle Bin. False when Windows did not, for example because it is in use.</summary>
    public static bool TrySend(string path, nint owner = 0)
    {
        // The list of paths ends with two nulls: this one and the one the marshaller adds.
        var operation = new FileOperation { Window = owner, Function = FoDelete, From = Path.GetFullPath(path) + "\0", Flags = Flags };
        return SHFileOperationW(ref operation) == 0 && !operation.Aborted;
    }
}
