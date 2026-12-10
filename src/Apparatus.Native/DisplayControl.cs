using System.Runtime.InteropServices;
using Apparatus.Core;
using Apparatus.Core.Actions;

namespace Apparatus.Native;

/// <summary>
/// Changes the resolution and the scale (DPI) of a monitor. The resolution goes through the documented API. Windows has none for
/// the scale: the two requests used here (-3 to read, -4 to write) are the ones its own Settings page makes, so an update of
/// Windows could break the scale without touching the resolution.
/// </summary>
public static unsafe class DisplayControl
{
    private const uint ActivePathsOnly = 2;
    private const int PathSize = 72, ModeSize = 64;
    private const int GetSourceName = 1, GetDpiScale = -3, SetDpiScale = -4;
    private const int CurrentSettings = -1;
    private const uint DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000;
    private const int SettleMs = 700;   // the scales on offer follow the resolution a moment after it changes

    public static void Apply(DisplayRequest request)
    {
        var monitors = Monitors();
        if (request.Monitor < 1 || request.Monitor > monitors.Count)
            throw new InvalidOperationException($"O monitor {request.Monitor} não está conectado.");
        var monitor = monitors[request.Monitor - 1];

        // Resolution first: it decides which scales exist.
        if (request.ChangesResolution)
        {
            SetResolution(monitor.Device, request);
            if (request.ChangesScale) Thread.Sleep(SettleMs);
        }
        if (request.ChangesScale) SetScale(monitor, request);
    }

    private static void SetResolution(string device, DisplayRequest request)
    {
        int result;
        if (request.Size is not { } size)
        {
            // No mode given: Windows goes back to the one saved in its settings.
            result = ResetDisplaySettings(device, 0, 0, 0, 0);
        }
        else
        {
            var current = Current(device);
            if (current.Width == size.Width && current.Height == size.Height) return;
            var mode = DisplayMode.Pick(Modes(device), size.Width, size.Height, (int)current.Frequency)
                       ?? throw new InvalidOperationException($"O monitor {request.Monitor} não aceita a resolução {size.Width} × {size.Height}.");
            var wanted = new DevMode
            {
                Size = (ushort)sizeof(DevMode),
                Fields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY,
                Width = (uint)mode.Width,
                Height = (uint)mode.Height,
                Frequency = (uint)mode.Frequency,
            };
            // No flags: it applies now and is not saved, so a restart brings the usual resolution back.
            result = ChangeDisplaySettingsExW(device, ref wanted, 0, 0, 0);
        }
        if (result != 0) throw new InvalidOperationException($"O Windows não aceitou a mudança de resolução (código {result}).");
        AppLog.Info($"Monitor {request.Monitor}: resolution set to {request.Resolution}");
    }

    private static void SetScale(Monitor monitor, DisplayRequest request)
    {
        var read = new ScaleQuery { Header = monitor.Header(GetDpiScale, sizeof(ScaleQuery)) };
        int error = DisplayConfigGetDeviceInfo(ref read);
        if (error != 0) throw new InvalidOperationException($"O Windows não informou a escala do monitor (código {error}).");
        var scale = new DisplayScale(read.Min, read.Current, read.Max);

        int step = 0;   // the recommended one
        if (request.ScalePercent is { } percent)
            step = scale.StepFor(percent) ?? throw new InvalidOperationException(
                $"O monitor {request.Monitor} não oferece a escala de {percent}% nesta resolução. Opções: " +
                string.Join(", ", scale.Offered.Select(p => p + "%")) + ".");
        if (step == scale.Current) return;

        var write = new ScaleChange { Header = monitor.Header(SetDpiScale, sizeof(ScaleChange)), Step = step };
        error = DisplayConfigSetDeviceInfo(ref write);
        if (error != 0) throw new InvalidOperationException($"O Windows não aceitou a mudança de escala (código {error}).");
        AppLog.Info($"Monitor {request.Monitor}: scale set to {request.Scale}");
    }

    /// <summary>The monitors in use, numbered like in the "open application" step.</summary>
    private static IReadOnlyList<Monitor> Monitors()
    {
        if (GetDisplayConfigBufferSizes(ActivePathsOnly, out uint pathCount, out uint modeCount) != 0) return Array.Empty<Monitor>();
        var paths = new byte[pathCount * PathSize];
        var modes = new byte[modeCount * ModeSize];
        if (QueryDisplayConfig(ActivePathsOnly, ref pathCount, paths, ref modeCount, modes, 0) != 0) return Array.Empty<Monitor>();

        var found = new List<Monitor>();
        for (int i = 0; i < pathCount; i++)
        {
            // A path begins with its source: the adapter's id (8 bytes) and the source's id.
            int at = i * PathSize;
            var monitor = new Monitor("", BitConverter.ToUInt32(paths, at), BitConverter.ToInt32(paths, at + 4), BitConverter.ToUInt32(paths, at + 8), 0, 0);

            var name = new SourceName { Header = monitor.Header(GetSourceName, sizeof(SourceName)) };
            if (DisplayConfigGetDeviceInfo(ref name) != 0) continue;
            string device = new(name.GdiName);
            if (found.Any(m => m.Device == device)) continue;   // mirrored screens share one source

            var current = Current(device);
            found.Add(monitor with { Device = device, Left = current.X, Top = current.Y });
        }
        // The primary monitor is the one at the origin of the desktop.
        return WindowPlacement.NumberMonitors(found, m => m is { Left: 0, Top: 0 }, m => m.Left, m => m.Top);
    }

    private static DevMode Current(string device)
    {
        var mode = new DevMode { Size = (ushort)sizeof(DevMode) };
        if (!EnumDisplaySettingsW(device, CurrentSettings, ref mode))
            throw new InvalidOperationException("O Windows não informou a resolução atual do monitor.");
        return mode;
    }

    private static List<DisplayMode> Modes(string device)
    {
        var list = new List<DisplayMode>();
        var mode = new DevMode { Size = (ushort)sizeof(DevMode) };
        for (int i = 0; EnumDisplaySettingsW(device, i, ref mode); i++)
            list.Add(new DisplayMode((int)mode.Width, (int)mode.Height, (int)mode.Frequency));
        return list;
    }

    private sealed record Monitor(string Device, uint AdapterLow, int AdapterHigh, uint SourceId, int Left, int Top)
    {
        public DeviceHeader Header(int type, int size) =>
            new() { Type = type, Size = (uint)size, AdapterLow = AdapterLow, AdapterHigh = AdapterHigh, Id = SourceId };
    }

    // DEVMODEW, with only the fields used here.
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct DevMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(72)] public uint Fields;
        [FieldOffset(76)] public int X;
        [FieldOffset(80)] public int Y;
        [FieldOffset(172)] public uint Width;
        [FieldOffset(176)] public uint Height;
        [FieldOffset(184)] public uint Frequency;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceHeader
    {
        public int Type;
        public uint Size;
        public uint AdapterLow;
        public int AdapterHigh;
        public uint Id;
    }

    // Unicode matters: without it the name is converted on the way back and arrives cut to its first character.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SourceName
    {
        public DeviceHeader Header;
        public fixed char GdiName[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScaleQuery
    {
        public DeviceHeader Header;
        public int Min, Current, Max;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScaleChange
    {
        public DeviceHeader Header;
        public int Step;
    }

    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, byte[] paths, ref uint modeCount, byte[] modes, nint topology);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref SourceName packet);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref ScaleQuery packet);
    [DllImport("user32.dll")] private static extern int DisplayConfigSetDeviceInfo(ref ScaleChange packet);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string device, int modeNumber, ref DevMode mode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsExW(string device, ref DevMode mode, nint hwnd, uint flags, nint parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "ChangeDisplaySettingsExW")]
    private static extern int ResetDisplaySettings(string device, nint noMode, nint hwnd, uint flags, nint parameter);
}
