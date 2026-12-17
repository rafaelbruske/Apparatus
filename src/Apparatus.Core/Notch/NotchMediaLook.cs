namespace Apparatus.Core.Notch;

/// <summary>
/// How blurred the cover behind a media card is (the cover always fills the card), kept in the argument of the card: "" is the usual
/// level and "cover:80" is 80 %. A card saved before the level could be chosen has "cover", which is the usual level too.
/// </summary>
public readonly record struct NotchMediaLook(int Blur)
{
    public const int DefaultBlur = 20;

    /// <summary>The levels offered, in percent.</summary>
    public static readonly int[] BlurLevels = { 20, 40, 60, 80, 100 };

    private const int SharpWidth = 160, SoftestWidth = 8;

    public static NotchMediaLook Parse(string? arg)
    {
        string prefix = NotchCatalog.MediaCover + ":";
        string text = (arg ?? "").Trim();
        return text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && int.TryParse(text[prefix.Length..], out int blur)
            ? new(Math.Clamp(blur, 0, 100))
            : new(DefaultBlur);
    }

    public static string Format(int blur) => blur == DefaultBlur ? "" : $"{NotchCatalog.MediaCover}:{Math.Clamp(blur, 0, 100)}";

    /// <summary>
    /// The width, in pixels, the cover is decoded at before it is stretched over the card: the fewer the pixels, the softer the result.
    /// It falls evenly (by a constant factor per step) from 160 at 0 % to 8 at 100 %, since the eye takes the blur from the ratio, not the difference.
    /// </summary>
    public int DecodeWidth => (int)Math.Round(SharpWidth * Math.Pow((double)SoftestWidth / SharpWidth, Math.Clamp(Blur, 0, 100) / 100.0));
}
