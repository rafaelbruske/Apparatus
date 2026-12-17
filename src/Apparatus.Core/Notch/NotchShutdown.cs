using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Apparatus.Core.Notch;

/// <summary>
/// What the shutdown card is asked for, in the two ways people say it: a time to wait ("30", "1:30", "1h30") or a time of day
/// ("17:30"). Windows takes the wait in seconds and cannot be set for more than a day here, so a day is the most this accepts.
/// </summary>
public static class ShutdownPlan
{
    public static readonly TimeSpan Shortest = TimeSpan.FromMinutes(1), Longest = TimeSpan.FromHours(24);

    private static readonly Regex Minutes = new(@"^([0-9]{1,4})\s*(m|min|mins|minuto|minutos)?$", RegexOptions.CultureInvariant);
    private static readonly Regex HoursMinutes = new(@"^([0-9]{1,2})\s*(h|hora|horas)\s*(?:([0-9]{1,2})\s*(m|min|mins|minuto|minutos)?)?$", RegexOptions.CultureInvariant);
    private static readonly Regex Colon = new(@"^([0-9]{1,2}):([0-9]{2})$", RegexOptions.CultureInvariant);
    private static readonly Regex Clock = new(@"^([0-9]{1,2})(?:h([0-9]{2})?|:([0-9]{2}))?$", RegexOptions.CultureInvariant);

    /// <summary>"30" or "30 min" (minutes), "1h", "1h30" or "1:30" (hours and minutes), from a minute to a day.</summary>
    public static bool TryParseDuration(string? text, out TimeSpan duration)
    {
        duration = default;
        string t = (text ?? "").Trim().ToLowerInvariant();
        TimeSpan? found = null;
        if (Minutes.Match(t) is { Success: true } m) found = TimeSpan.FromMinutes(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        else if (HoursMinutes.Match(t) is { Success: true } h)
            found = new TimeSpan(int.Parse(h.Groups[1].Value, CultureInfo.InvariantCulture), h.Groups[3].Success ? int.Parse(h.Groups[3].Value, CultureInfo.InvariantCulture) : 0, 0);
        else if (Colon.Match(t) is { Success: true } c && int.Parse(c.Groups[2].Value, CultureInfo.InvariantCulture) < 60)
            found = new TimeSpan(int.Parse(c.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(c.Groups[2].Value, CultureInfo.InvariantCulture), 0);
        if (found is not { } span || span < Shortest || span > Longest) return false;
        duration = span;
        return true;
    }

    /// <summary>
    /// "17:30", "17h30", "17h" or "17": the next time the clock shows it, today if it has not come yet and tomorrow if it has (so never
    /// more than a day away).
    /// </summary>
    public static bool TryParseClock(string? text, DateTime now, out DateTime at)
    {
        at = default;
        if (Clock.Match((text ?? "").Trim().ToLowerInvariant()) is not { Success: true } m) return false;
        int hour = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var minutes = m.Groups[2].Success ? m.Groups[2] : m.Groups[3];
        int minute = minutes.Success ? int.Parse(minutes.Value, CultureInfo.InvariantCulture) : 0;
        if (hour > 23 || minute > 59) return false;
        var today = new DateTime(now.Year, now.Month, now.Day, hour, minute, 0, now.Kind);
        at = today > now ? today : today.AddDays(1);
        return true;
    }

    /// <summary>The seconds Windows is told to wait: whole seconds, never less than the time asked for.</summary>
    public static int Seconds(DateTime now, DateTime at) => Math.Max(1, (int)Math.Ceiling((at - now).TotalSeconds));

    /// <summary>"29 min 12 s", "1 h 05 min", "45 s".</summary>
    public static string Remaining(TimeSpan left)
    {
        int total = Math.Max(0, (int)Math.Ceiling(left.TotalSeconds));
        int hours = total / 3600, minutes = total % 3600 / 60, seconds = total % 60;
        if (hours > 0) return $"{hours} h {minutes:00} min";
        return minutes > 0 ? $"{minutes} min {seconds:00} s" : $"{seconds} s";
    }

    /// <summary>"às 17:30" or "amanhã às 17:30".</summary>
    public static string At(DateTime at, DateTime now) =>
        (at.Date > now.Date ? "amanhã às " : "às ") + at.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>The minutes before the shutdown at which a notice can be asked for; 0 is no notice.</summary>
    public static readonly int[] WarnChoices = { 0, 1, 5, 10, 15 };

    /// <summary>The next choice after <paramref name="minutes"/>, going round to "none".</summary>
    public static int NextWarn(int minutes)
    {
        int at = Array.IndexOf(WarnChoices, minutes);
        return WarnChoices[(at + 1) % WarnChoices.Length];
    }

    /// <summary>"Sem aviso" or "Aviso 5 min antes".</summary>
    public static string WarnText(int minutes) => minutes <= 0 ? "Sem aviso" : $"Aviso {minutes} min antes";

    /// <summary>
    /// The notice only makes sense while it is still ahead: asking for 15 minutes when the shutdown is in 10 gives none (the notice
    /// would come at once, when the person has just scheduled it). Returns the minutes to keep, 0 when there will be no notice.
    /// </summary>
    public static int WarnThatFits(int minutes, DateTime now, DateTime at) => minutes > 0 && at - now > TimeSpan.FromMinutes(minutes) ? minutes : 0;
}

/// <summary>
/// The shutdown the card scheduled, kept in a file: Windows does the counting and goes on if Apparatus is closed, so the card has to
/// find out again when it is reopened. Nothing is kept for a shutdown once its time has passed (the computer is off, or was started
/// again). The file also remembers how long before the shutdown the person last asked to be told, so the choice is not lost.
/// </summary>
public sealed class NotchShutdownStore
{
    private readonly string _path;
    private DateTime? _at;
    private int _warn, _preferred;
    private bool _loaded;

    public NotchShutdownStore(string path) => _path = path;

    /// <summary>When the computer is to be shut down (UTC), or null when nothing is scheduled.</summary>
    public DateTime? Pending(DateTime utcNow)
    {
        Load();
        if (_at is { } at && at <= utcNow)
        {
            (_at, _warn) = (null, 0);
            Save();
        }
        return _at;
    }

    /// <summary>The minutes before the shutdown at which the person is to be told, for the scheduled one (0: not to be told).</summary>
    public int Warn
    {
        get { Load(); return _at is null ? 0 : _warn; }
    }

    /// <summary>The choice offered next time: what was asked for the last time (0 until the person asks for a notice).</summary>
    public int Preferred
    {
        get { Load(); return _preferred; }
        set
        {
            Load();
            if (_preferred == value || !ShutdownPlan.WarnChoices.Contains(value)) return;
            _preferred = value;
            Save();
        }
    }

    /// <summary>When the notice is due (UTC), or null when nothing is scheduled, no notice was asked for or its time has passed.</summary>
    public DateTime? WarnAt(DateTime utcNow)
    {
        if (Pending(utcNow) is not { } at || _warn <= 0) return null;
        var due = at - TimeSpan.FromMinutes(_warn);
        return due > utcNow ? due : null;
    }

    public void Set(DateTime atUtc, int warnMinutes = 0)
    {
        Load();
        _at = atUtc.ToUniversalTime();
        _warn = ShutdownPlan.WarnChoices.Contains(warnMinutes) ? warnMinutes : 0;
        Save();
    }

    public void Clear()
    {
        Load();
        if (_at is null) return;
        (_at, _warn) = (null, 0);
        Save();
    }

    private void Load()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            if (!File.Exists(_path)) return;
            using var document = JsonDocument.Parse(File.ReadAllText(_path));
            var root = document.RootElement;
            if (root.TryGetProperty("at", out var value) && value.ValueKind == JsonValueKind.String && value.TryGetDateTime(out var at)) _at = at.ToUniversalTime();
            if (root.TryGetProperty("warn", out var warn) && warn.ValueKind == JsonValueKind.Number && warn.TryGetInt32(out int minutes) && ShutdownPlan.WarnChoices.Contains(minutes)) _warn = minutes;
            if (root.TryGetProperty("preferred", out var preferred) && preferred.ValueKind == JsonValueKind.Number && preferred.TryGetInt32(out int kept) && ShutdownPlan.WarnChoices.Contains(kept)) _preferred = kept;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            AppLog.Warn($"Notch: reading the scheduled shutdown failed: {ex.Message}");
        }
    }

    private void Save()
    {
        try
        {
            if (_at is null && _preferred == 0)
            {
                File.Delete(_path);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(new { at = _at, warn = _warn, preferred = _preferred }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Notch: saving the scheduled shutdown failed: {ex.Message}");
        }
    }
}
