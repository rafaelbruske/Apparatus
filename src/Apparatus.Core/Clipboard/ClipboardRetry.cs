using System.Runtime.InteropServices;

namespace Apparatus.Core.Clipboard;

/// <summary>The clipboard stayed in use by another program for as long as Apparatus kept trying.</summary>
public sealed class ClipboardBusyException : Exception
{
    public ClipboardBusyException(Exception inner)
        : base("A área de transferência está ocupada por outro programa. Tente de novo.", inner) { }
}

/// <summary>
/// Only one program at a time can have the Windows clipboard open, and clipboard histories, clipboard managers and remote
/// desktop open it right after something is copied: a write made in that instant is refused. This repeats it for about a second.
/// </summary>
public static class ClipboardRetry
{
    /// <summary>The pauses between one attempt and the next: short at first, about a second in all.</summary>
    public static IReadOnlyList<TimeSpan> Pauses { get; } =
        new[] { 20, 40, 80, 160, 250, 250, 250 }.Select(ms => TimeSpan.FromMilliseconds(ms)).ToArray();

    // CLIPBRD_E_CANT_OPEN, _CANT_EMPTY, _CANT_SET and _CANT_CLOSE. Anything else (bad data...) would only fail again.
    public static bool IsBusy(Exception ex) =>
        ex is COMException && unchecked((uint)ex.HResult) is 0x800401D0 or 0x800401D1 or 0x800401D2 or 0x800401D4;

    /// <summary>Runs <paramref name="step"/>, and again after each pause while the clipboard is busy.</summary>
    /// <returns>How many attempts were refused before it worked.</returns>
    /// <exception cref="ClipboardBusyException">It was still busy after the last pause.</exception>
    public static async Task<int> RunAsync(Action step, Func<TimeSpan, Task>? wait = null)
    {
        wait ??= Task.Delay;
        for (int refused = 0; ; refused++)
        {
            try
            {
                step();
                return refused;
            }
            catch (Exception ex) when (IsBusy(ex))
            {
                if (refused >= Pauses.Count) throw new ClipboardBusyException(ex);
            }
            // No ConfigureAwait(false): the clipboard has to be written again from the thread that called (the UI thread).
            await wait(Pauses[refused]);
        }
    }
}
