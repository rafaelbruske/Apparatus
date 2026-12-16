namespace Apparatus.Core.Icons;

/// <summary>Icon pixels as the interface draws them: BGRA with the color already multiplied by the opacity ("premultiplied").</summary>
public static class IconAlpha
{
    // Premultiplied colors never pass their alpha; this much is let through as rounding.
    private const int Tolerance = 2;

    /// <summary>
    /// The shell hands some icons over with the color untouched and others already multiplied, without saying which. Drawn as they are,
    /// the first kind gets light, ragged edges. A color above its alpha gives that kind away, and only then are the pixels multiplied:
    /// doing it to the other kind would darken its edges. Returns true when the pixels were changed.
    /// </summary>
    public static bool EnsurePremultiplied(byte[] bgra)
    {
        if (!HasColorAboveAlpha(bgra)) return false;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            int alpha = bgra[i + 3];
            for (int c = i; c < i + 3; c++) bgra[c] = (byte)((bgra[c] * alpha + 127) / 255);
        }
        return true;
    }

    private static bool HasColorAboveAlpha(byte[] bgra)
    {
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            int limit = bgra[i + 3] + Tolerance;
            if (bgra[i] > limit || bgra[i + 1] > limit || bgra[i + 2] > limit) return true;
        }
        return false;
    }
}
