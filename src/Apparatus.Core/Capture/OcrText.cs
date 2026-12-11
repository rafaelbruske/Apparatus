using System.Text;

namespace Apparatus.Core.Capture;

/// <summary>
/// The parts of "copy the text of the picture" that do not depend on the Windows recognition engine: how much to enlarge a small
/// area before reading it, and how to turn the lines the engine returns into the text that goes to the clipboard.
/// </summary>
public static class OcrText
{
    /// <summary>The engine refuses an image with a side shorter than this many pixels.</summary>
    public const int MinSide = 40;

    /// <summary>
    /// How many times to enlarge the area (1 = as it is). Only an area with a side under <see cref="MinSide"/> is enlarged, and
    /// never beyond <paramref name="maxDimension"/> (the biggest side the engine accepts).
    /// </summary>
    public static int UpscaleFactor(int width, int height, int maxDimension)
    {
        int smaller = Math.Min(width, height);
        if (smaller <= 0 || smaller >= MinSide) return 1;
        int wanted = (MinSide + smaller - 1) / smaller;
        int allowed = Math.Max(1, maxDimension / Math.Max(width, height));
        return Math.Min(wanted, allowed);
    }

    /// <summary>
    /// The language to read with: the saved tag, as the engine spells it, when its recognition is still installed; otherwise ""
    /// ("automatic": the user's Windows languages).
    /// </summary>
    public static string PickLanguage(string? saved, IEnumerable<string> installedTags) =>
        installedTags.FirstOrDefault(t => string.Equals(t, saved?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "";

    /// <summary>A word the engine found and where it is in the picture (pixels).</summary>
    public sealed record Word(string Text, double X, double Y, double Width, double Height);

    /// <summary>Text this tall (in pixels, the height of the box the engine draws around a word) is read well as it is.</summary>
    public const double ComfortableHeight = 16;

    /// <summary>The height the text is brought to when it is enlarged to be read again.</summary>
    public const double TargetHeight = 24;

    /// <summary>The height of the middle word, or 0 when there is none.</summary>
    public static double MedianHeight(IReadOnlyCollection<Word> words)
    {
        if (words.Count == 0) return 0;
        var sorted = words.Select(w => w.Height).OrderBy(h => h).ToList();
        return sorted[sorted.Count / 2];
    }

    /// <summary>
    /// How many times to enlarge a picture whose words are <paramref name="medianHeight"/> tall to read it again (1 = no use). Small
    /// text, such as code in an editor, is misread at its size and much better read at about twice or three times it.
    /// </summary>
    public static int ReadAgainFactor(double medianHeight, int width, int height, int maxDimension)
    {
        if (medianHeight <= 0 || medianHeight >= ComfortableHeight) return 1;
        int wanted = Math.Clamp((int)Math.Round(TargetHeight / medianHeight), 2, 3);
        int allowed = Math.Max(1, maxDimension / Math.Max(1, Math.Max(width, height)));
        int factor = Math.Min(wanted, allowed);
        return factor < 2 ? 1 : factor;
    }

    /// <summary>
    /// Puts the words back in lines by where they are: the engine sometimes cuts a line in pieces and returns each piece apart (the
    /// colored word at the start of each line of code, for example, comes first, all together, and then the rest of every line).
    /// Words side by side are on the same line; a space is written only where there is a gap (the engine splits a word at a dot or a
    /// semicolon, and those pieces touch); a very wide gap, as between two columns, is written as a tab.
    /// </summary>
    public static IReadOnlyList<string> Lines(IEnumerable<Word> words)
    {
        var rows = new List<List<Word>>();
        foreach (var word in words.Where(w => !string.IsNullOrWhiteSpace(w.Text)).OrderBy(w => w.Y + w.Height / 2))
        {
            var row = rows.Count > 0 ? rows[^1] : null;
            if (row is not null)
            {
                double rowCenter = row.Average(w => w.Y + w.Height / 2);
                double rowHeight = row.Average(w => w.Height);
                if (Math.Abs(word.Y + word.Height / 2 - rowCenter) < rowHeight * 0.6) { row.Add(word); continue; }
            }
            rows.Add(new List<Word> { word });
        }

        double? charWidth = MonospaceCharWidth(rows.SelectMany(r => r));
        var lines = new List<string>(rows.Count);
        foreach (var row in rows)
        {
            var ordered = row.OrderBy(w => w.X).ToList();
            double height = row.Average(w => w.Height);
            var line = new StringBuilder(ordered[0].Text.Trim());
            for (int i = 1; i < ordered.Count; i++)
            {
                double gap = ordered[i].X - (ordered[i - 1].X + ordered[i - 1].Width);
                // in a monospaced font a space is a whole letter wide; a piece cut at a dot or a semicolon is a lot closer than that
                double spaceFrom = charWidth is { } cw ? 0.5 * cw : double.NegativeInfinity;
                line.Append(gap > 2.5 * height ? "\t" : gap > spaceFrom ? " " : "");
                line.Append(ordered[i].Text.Trim());
            }
            lines.Add(line.ToString());
        }
        return lines;
    }

    /// <summary>
    /// The width of a letter when the text is in a monospaced font (code, a terminal): the words of four letters or more all have
    /// about the same width per letter. Null for any other text.
    /// </summary>
    public static double? MonospaceCharWidth(IEnumerable<Word> words)
    {
        var perChar = words.Where(w => w.Text.Trim().Length >= 4).Select(w => w.Width / w.Text.Trim().Length).OrderBy(x => x).ToList();
        if (perChar.Count < 4) return null;
        double median = perChar[perChar.Count / 2];
        int close = perChar.Count(x => Math.Abs(x - median) <= 0.15 * median);
        return close >= 0.8 * perChar.Count ? median : null;
    }

    /// <summary>
    /// One line per line the engine found, without the blank ones and without spaces at the ends. Between two Chinese or Japanese
    /// characters the engine puts a space that the text does not have; it is taken out.
    /// </summary>
    public static string Join(IEnumerable<string?> lines)
    {
        var text = new StringBuilder();
        foreach (var line in lines)
        {
            string clean = RemoveSpacesBetweenCjk(line?.Trim() ?? "");
            if (clean.Length == 0) continue;
            if (text.Length > 0) text.Append("\r\n");
            text.Append(clean);
        }
        return text.ToString();
    }

    private static string RemoveSpacesBetweenCjk(string line)
    {
        if (!line.Any(IsCjk)) return line;
        var result = new StringBuilder(line.Length);
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == ' ' && result.Length > 0 && IsCjk(result[^1]))
            {
                int next = i;
                while (next < line.Length && line[next] == ' ') next++;
                if (next < line.Length && IsCjk(line[next])) { i = next - 1; continue; }
            }
            result.Append(line[i]);
        }
        return result.ToString();
    }

    // Kana, the CJK punctuation block and the ideographs. Hangul is left out: Korean writes spaces between words.
    private static bool IsCjk(char c) =>
        c is >= '　' and <= 'ヿ' or >= '㐀' and <= '䶿' or >= '一' and <= '鿿' or >= '＀' and <= '￯';
}
