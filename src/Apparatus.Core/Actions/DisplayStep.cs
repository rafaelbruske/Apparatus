namespace Apparatus.Core.Actions;

/// <summary>What a "monitor resolution" step asks for.</summary>
/// <param name="Monitor">Numbered as in <see cref="WindowPlacement"/>: 1 is the primary monitor.</param>
/// <param name="Resolution">"1024x768", <see cref="Normal"/> or <see cref="Keep"/>.</param>
/// <param name="Scale">A percentage ("125"), <see cref="Recommended"/> or <see cref="Keep"/>.</param>
public sealed record DisplayRequest(int Monitor, string Resolution, string Scale)
{
    public const string Keep = "keep";
    public const string Normal = "normal";             // the resolution set in the Windows settings
    public const string Recommended = "recommended";   // the scale Windows recommends for the screen

    public static DisplayRequest Of(ActionStep step) =>
        new(step.GetInt("monitor", 1), step.Get("resolution", Normal), step.Get("scale", Keep));

    public bool ChangesResolution => Resolution != Keep;

    public bool ChangesScale => Scale != Keep;

    /// <summary>The width and height asked for, or null for <see cref="Normal"/> and <see cref="Keep"/>.</summary>
    public (int Width, int Height)? Size =>
        Resolution.Split('x') is [var w, var h] && int.TryParse(w, out int width) && int.TryParse(h, out int height) ? (width, height) : null;

    public int? ScalePercent => int.TryParse(Scale, out int percent) ? percent : null;
}

/// <summary>A resolution and refresh rate a monitor accepts.</summary>
public sealed record DisplayMode(int Width, int Height, int Frequency)
{
    /// <summary>The mode for a resolution: at the refresh rate in use if there is one, otherwise at the highest. Null if not accepted.</summary>
    public static DisplayMode? Pick(IEnumerable<DisplayMode> accepted, int width, int height, int currentFrequency) =>
        accepted.Where(m => m.Width == width && m.Height == height)
            .OrderByDescending(m => m.Frequency == currentFrequency)
            .ThenByDescending(m => m.Frequency)
            .FirstOrDefault();
}

/// <summary>
/// The scale (DPI) of a monitor the way Windows describes it: steps counted from the one it recommends, which is 0.
/// </summary>
/// <param name="Min">The step of 100%: zero or negative.</param>
public sealed record DisplayScale(int Min, int Current, int Max)
{
    private static readonly int[] Percentages = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

    public int CurrentPercent => PercentAt(Current);

    /// <summary>The percentages this monitor offers at its present resolution.</summary>
    public IReadOnlyList<int> Offered => Enumerable.Range(Min, Math.Max(0, Max - Min + 1)).Select(PercentAt).ToList();

    /// <summary>The step of a percentage, or null when the monitor does not offer it.</summary>
    public int? StepFor(int percent)
    {
        int index = Array.IndexOf(Percentages, percent);
        return index >= 0 && Min + index <= Max ? Min + index : null;
    }

    private int PercentAt(int step) => Percentages[Math.Clamp(step - Min, 0, Percentages.Length - 1)];
}
