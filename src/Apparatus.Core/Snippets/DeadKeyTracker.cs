namespace Apparatus.Core.Snippets;

/// <summary>
/// Remembers that a dead key (the accent keys of a layout such as pt-BR ABNT2: ^ ~ ´ ` ¨) was pressed and has not been combined with
/// a letter yet. While it is pending, the program that has the focus holds the accent too: if the next key never reaches it, the
/// accent stays pending there and swallows the first Backspace that comes after.
/// Platform-neutral: the keyboard hook reports key presses; not thread-safe, use it from the hook thread.
/// </summary>
public sealed class DeadKeyTracker
{
    /// <summary>True between a dead key and the key that completes (or breaks) the accent.</summary>
    public bool Pending { get; private set; }

    /// <summary>A dead key went down.</summary>
    public void DeadKeyPressed() => Pending = true;

    /// <summary>
    /// A key that types text went down. Returns true when it completed an accent that was pending (ê, Ã...); the accent is no longer
    /// pending afterwards.
    /// </summary>
    public bool TextTyped()
    {
        bool completed = Pending;
        Pending = false;
        return completed;
    }

    /// <summary>The typing context is gone (another window, Backspace, Enter, a shortcut...).</summary>
    public void Clear() => Pending = false;
}
