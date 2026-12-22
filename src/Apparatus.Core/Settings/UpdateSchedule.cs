using System.Globalization;

namespace Apparatus.Core.Settings;

/// <summary>
/// When the automatic check for updates is due. The time of the last check is kept in a small file of its own, so that "weekly"
/// means weekly even though the program starts every day (and writing it does not count as a change of settings).
/// </summary>
public static class UpdateSchedule
{
    public const string Daily = "daily", Weekly = "weekly", Monthly = "monthly";

    /// <summary>True when there was no check yet, when the period has passed, or when the clock was moved back past the last one.</summary>
    public static bool IsDue(DateTime? lastUtc, DateTime nowUtc, string? frequency)
    {
        if (lastUtc is not { } last || last > nowUtc) return true;
        var next = frequency switch
        {
            Weekly => last.AddDays(7),
            Monthly => last.AddMonths(1),
            _ => last.AddDays(1),
        };
        return nowUtc >= next;
    }

    /// <summary>The time written by <see cref="WriteLast"/>, or null when there is none that can be read.</summary>
    public static DateTime? ReadLast(string path)
    {
        try
        {
            return File.Exists(path)
                && DateTime.TryParse(File.ReadAllText(path).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)
                    ? time.ToUniversalTime()
                    : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void WriteLast(string path, DateTime utc)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, utc.ToString("O", CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"The time of the update check could not be saved: {ex.Message}");   // it is only checked sooner next time
        }
    }
}
