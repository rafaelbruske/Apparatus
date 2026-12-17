// Also compiled into Apparatus.Sensors, which runs elevated and takes nothing else from the Core: keep this file free of dependencies.
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Apparatus.Core.Sensors;

/// <summary>Degrees Celsius; null for what could not be read.</summary>
public sealed record TemperatureReading(double? Cpu, double? Gpu);

/// <summary>
/// What the app and the temperature service agree on. The service only talks: whoever connects to its pipe gets one line with the
/// temperatures and nothing sent to it is ever read, so there is no command an ordinary program could give to something elevated.
/// </summary>
public static class SensorProtocol
{
    public const string ServiceName = "ApparatusSensors";
    public const string PipeName = "Apparatus.Sensors";
    public const string FolderName = "Apparatus Sensors";
    public const string ExecutableName = "Apparatus.Sensors.exe";
    public const int MaxBytes = 512;

    /// <summary>
    /// The revision of the service. Raise it whenever Apparatus.Sensors changes: the app compares it with the installed copy and offers
    /// to update it, which asks for administrator rights again. It does not follow the version of the app on purpose.
    /// </summary>
    public const string Revision = "1.0.0.0";

    public static string Write(TemperatureReading reading) =>
        "{\"cpu\":" + Number(reading.Cpu) + ",\"gpu\":" + Number(reading.Gpu) + "}\n";

    /// <summary>Null when the text is not a reading. Anything could be listening on a pipe name: a figure out of range is dropped.</summary>
    public static TemperatureReading? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxBytes) return null;
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            return new TemperatureReading(Degrees(root, "cpu"), Degrees(root, "gpu"));
        }
        catch (JsonException) { return null; }
    }

    /// <summary>A temperature a chip can have; sensors that are not there tend to say 0 or something absurd.</summary>
    public static bool IsPlausible(double degrees) => degrees > 0 && degrees < 150;

    private static string Number(double? value) =>
        value is { } v && IsPlausible(v) ? Math.Round(v, 1).ToString(CultureInfo.InvariantCulture) : "null";

    private static double? Degrees(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && IsPlausible(value.GetDouble())
            ? value.GetDouble() : null;

    // ------------------------------------------------------------------------ installing

    /// <summary>The identifier of a person's account (local, domain or Microsoft/Entra), and nothing else: it goes into a command line.</summary>
    /// <summary>
    /// The uninstaller runs the removal from a copy of the program in a folder of its own in the temporary folder (the app's folder is
    /// deleted right after, and the installed copy cannot delete itself). This is how such a folder is named, and how the copy knows
    /// to clear it away when it is done.
    /// </summary>
    public const string RemovalFolderPrefix = "ApparatusSensorsRemoval-";

    public static string NewRemovalFolderName() => RemovalFolderPrefix + Guid.NewGuid().ToString("N");

    /// <summary>True only for a folder named like <see cref="NewRemovalFolderName"/>: that is the one folder this ever deletes by itself.</summary>
    public static bool IsRemovalFolder(string? path)
    {
        string? name = string.IsNullOrEmpty(path) ? null : Path.GetFileName(path.TrimEnd('\\', '/'));
        return name is { Length: > 0 } && System.Text.RegularExpressions.Regex.IsMatch(name, "^" + RemovalFolderPrefix + "[0-9a-f]{32}$");
    }

    public static bool IsUserSid(string? sid) => sid is not null && Regex.IsMatch(sid, @"\AS-1-(5-21|12-1)(-[0-9]{1,10}){4}\z");

    /// <summary>
    /// Who may do what with the service: the defaults of Windows (the system and administrators manage it) plus, for the one person who
    /// installed it, asking for its state and starting it — not stopping, changing or removing it.
    /// </summary>
    public static string ServiceSecurity(string userSid)
    {
        if (!IsUserSid(userSid)) throw new ArgumentException("Not a user account identifier", nameof(userSid));
        return "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)(A;;LCRP;;;" + userSid + ")";
    }
}

/// <summary>Which of the many temperature sensors of a chip is "the temperature".</summary>
public static class TemperaturePick
{
    // Intel's package and AMD's control temperature are what the makers and the usual monitors show.
    private static readonly string[] CpuFirst = { "CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "Core Max", "CCDs Max (Tdie)" };
    private static readonly string[] GpuFirst = { "GPU Core", "GPU VR SoC" };

    public static double? Cpu(IEnumerable<(string Name, float? Value)> sensors) => Pick(sensors, CpuFirst);

    public static double? Gpu(IEnumerable<(string Name, float? Value)> sensors) => Pick(sensors, GpuFirst);

    /// <summary>The first of the preferred sensors that has a value; else the hottest of the others.</summary>
    private static double? Pick(IEnumerable<(string Name, float? Value)> sensors, string[] preferred)
    {
        var usable = sensors
            // "Distance to TjMax" is how far from the limit, not a temperature.
            .Where(s => s.Value is { } v && SensorProtocol.IsPlausible(v) && !s.Name.Contains("Distance", StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var name in preferred)
        {
            var found = usable.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (found.Value is { } value) return value;
        }
        return usable.Count == 0 ? null : usable.Max(s => s.Value!.Value);
    }
}
