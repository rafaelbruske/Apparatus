namespace Apparatus.Core.Text;

/// <summary>Line breaks of text that goes to the Windows clipboard.</summary>
public static class LineBreaks
{
    /// <summary>
    /// The text with every line break as CR LF. Text that already has CR LF (what the clipboard history holds, since Windows copies it
    /// that way) is left alone: replacing each LF blindly turned those into CR CR LF, which shows as a blank line between lines.
    /// </summary>
    public static string ToWindows(string text)
    {
        if (text.IndexOf('\n') < 0 && text.IndexOf('\r') < 0) return text;
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
    }
}
