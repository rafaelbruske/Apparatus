using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using Apparatus.Native;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Apparatus.App;

/// <summary>Loads shell icons off the UI thread and caches the resulting bitmaps.</summary>
public sealed class IconCache
{
    private const int MaxEntries = 400;

    private readonly DispatcherQueue _ui;
    private readonly Func<double> _scale;
    private readonly ConcurrentDictionary<string, Task<ImageSource?>> _cache = new();
    private readonly SemaphoreSlim _gate = new(3);

    /// <param name="ui">The thread the bitmaps are made on.</param>
    /// <param name="scale">The scale of the monitor the icons are being shown on (1 at 100 %), read on the calling thread.</param>
    public IconCache(DispatcherQueue ui, Func<double> scale)
    {
        _ui = ui;
        _scale = scale;
    }

    /// <param name="key">"shell:&lt;parsing name&gt;", "path:&lt;file path&gt;" or "res:&lt;file&gt;|&lt;icon number&gt;" (an icon inside a file).</param>
    /// <param name="size">
    /// The side the icon is drawn at, in the units of the interface. The icon is asked for at that many pixels on this monitor: scaling a
    /// bigger one while drawing leaves uneven, jagged lines.
    /// </param>
    public async Task<ImageSource?> GetAsync(string key, double size)
    {
        int pixels = Math.Max(1, (int)Math.Round(size * _scale()));
        if (_cache.Count > MaxEntries) _cache.Clear();
        string cacheKey = $"{pixels}|{key}";
        var task = _cache.GetOrAdd(cacheKey, _ => Load(key, pixels));
        var image = await task.ConfigureAwait(false);
        // A failure is not remembered: the next time the icon is wanted it is tried again.
        if (image is null) _cache.TryRemove(new KeyValuePair<string, Task<ImageSource?>>(cacheKey, task));
        return image;
    }

    private async Task<ImageSource?> Load(string key, int size)
    {
        int colon = key.IndexOf(':');
        if (colon < 0) return null;
        string parsingName = key[(colon + 1)..];

        IconBitmap? pixels;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            pixels = await Task.Run(() =>
            {
                if (key.StartsWith("res:", StringComparison.Ordinal))
                {
                    int bar = parsingName.LastIndexOf('|');
                    return bar > 0 && int.TryParse(parsingName[(bar + 1)..], out int index)
                        ? ShellIcons.TryGetFromResource(parsingName[..bar], index, size)
                        : null;
                }
                return ShellIcons.TryGet(parsingName, size);
            }).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
        if (pixels is null) return null;

        var tcs = new TaskCompletionSource<ImageSource?>();
        if (!_ui.TryEnqueue(() =>
            {
                try
                {
                    var bitmap = new WriteableBitmap(pixels.Width, pixels.Height);
                    bitmap.PixelBuffer.AsStream().Write(pixels.Bgra, 0, pixels.Bgra.Length);
                    bitmap.Invalidate();
                    tcs.SetResult(bitmap);
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }))
        {
            return null;
        }
        return await tcs.Task.ConfigureAwait(false);
    }
}
