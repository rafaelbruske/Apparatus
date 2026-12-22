using System.Runtime.InteropServices;
using Apparatus.Core.Capture;

namespace Apparatus.Native;

/// <summary>
/// The notch's handle on screen: a small picture with soft edges, on top of everything, that never takes the focus or the mouse (clicks go
/// through it to the program below, and the pointer on it is read by position). Use it from a thread that pumps messages (the UI thread).
/// </summary>
public sealed unsafe class NotchHandleWindow : IDisposable
{
    private const uint WS_POPUP = 0x80000000;
    private const uint WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    private const uint ULW_ALPHA = 0x2;
    private const int SW_SHOWNOACTIVATE = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowClass
    {
        public uint Size, Style;
        public nint WndProc;
        public int ClsExtra, WndExtra;
        public nint Instance, Icon, Cursor, Background, MenuName, ClassName, IconSmall;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)] private struct Extent { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential)] private struct Blend { public byte Op, Flags, Alpha, Format; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ClrUsed, ClrImportant;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern ushort RegisterClassExW(ref WindowClass wc);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, nint className, string? title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(nint hwnd, nint screenDc, ref Point position, ref Extent size, nint sourceDc, ref Point source, uint key, ref Blend blend, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, ref BitmapHeader header, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);

    private static nint s_className;
    private nint _hwnd;

    /// <param name="area">Where it goes, in screen pixels.</param>
    /// <param name="pixels">One 0xAARRGGBB value per pixel of the area, row by row from the top, with the color multiplied by the alpha.</param>
    public NotchHandleWindow(RectD area, uint[] pixels)
    {
        var size = new Extent { Width = (int)area.Width, Height = (int)area.Height };
        if (size.Width <= 0 || size.Height <= 0 || pixels.Length != size.Width * size.Height)
            throw new ArgumentException("The picture does not fit the area.", nameof(pixels));

        EnsureClass();
        _hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE, s_className, "", WS_POPUP,
            (int)area.X, (int)area.Y, size.Width, size.Height, 0, 0, GetModuleHandleW(null), 0);
        if (_hwnd == 0) throw new InvalidOperationException("Could not create the notch handle window.");
        Paint(new Point { X = (int)area.X, Y = (int)area.Y }, size, pixels);
        ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
    }

    private void Paint(Point position, Extent size, uint[] pixels)
    {
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = 0, previous = 0;
        try
        {
            // A negative height: the rows go from the top down.
            var header = new BitmapHeader { Size = (uint)sizeof(BitmapHeader), Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32 };
            bitmap = CreateDIBSection(screen, ref header, 0, out nint bits, 0, 0);
            if (bitmap == 0) throw new InvalidOperationException("Could not create the picture of the notch handle.");
            fixed (uint* source = pixels) Buffer.MemoryCopy(source, (void*)bits, pixels.Length * sizeof(uint), pixels.Length * sizeof(uint));
            previous = SelectObject(memory, bitmap);
            var origin = new Point();
            var blend = new Blend { Alpha = 255, Format = 1 };   // per-pixel alpha
            // Without this the window stays invisible while the spot would still open the panel: better to fail where it can be read.
            if (!UpdateLayeredWindow(_hwnd, screen, ref position, ref size, memory, ref origin, 0, ref blend, ULW_ALPHA))
                throw new InvalidOperationException("Could not draw the notch handle.");
        }
        finally
        {
            if (previous != 0) SelectObject(memory, previous);
            if (bitmap != 0) DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    private static void EnsureClass()
    {
        if (s_className != 0) return;
        var defaultProc = NativeLibrary.GetExport(NativeLibrary.Load("user32.dll"), "DefWindowProcW");
        var name = Marshal.StringToHGlobalUni("Apparatus.NotchHandle");   // lives as long as the class does: the whole run
        var wc = new WindowClass { Size = (uint)sizeof(WindowClass), WndProc = defaultProc, Instance = GetModuleHandleW(null), ClassName = name };
        if (RegisterClassExW(ref wc) == 0 && Marshal.GetLastWin32Error() != 1410)   // 1410: already registered
            throw new InvalidOperationException("Could not register the notch handle window class.");
        s_className = name;
    }

    public void Dispose()
    {
        if (_hwnd == 0) return;
        DestroyWindow(_hwnd);
        _hwnd = 0;
    }
}
