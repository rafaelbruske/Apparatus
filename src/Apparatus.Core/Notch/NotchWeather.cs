using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Apparatus.Core.Notch;

/// <summary>The city whose weather the notch shows, as the user picked it from the search.</summary>
public sealed class WeatherPlace
{
    public string Name { get; set; } = "";
    /// <summary>State and country, to tell apart two cities of the same name.</summary>
    public string Region { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    /// <summary>"Name — Region", how a city is listed to be told apart from another of the same name. Not saved: it is made from the others.</summary>
    [JsonIgnore]
    public string Label => Region.Length == 0 ? Name : $"{Name} — {Region}";
}

public sealed record WeatherDay(DateOnly Date, int Code, double Max, double Min);

/// <summary>The weather now and in the coming days (today first).</summary>
public sealed record WeatherReading(double Temperature, int Code, bool IsDay, IReadOnlyList<WeatherDay> Days);

/// <summary>The weather codes of the World Meteorological Organization, in words and as a symbol.</summary>
public static class WeatherCodes
{
    public static (string Text, string Symbol) Describe(int code, bool isDay = true) => code switch
    {
        0 => ("Céu limpo", isDay ? "☀️" : "🌙"),
        1 => ("Quase limpo", isDay ? "🌤️" : "🌙"),
        2 => ("Parcialmente nublado", "⛅"),
        3 => ("Nublado", "☁️"),
        45 or 48 => ("Neblina", "🌫️"),
        51 or 53 or 55 => ("Garoa", "🌦️"),
        56 or 57 => ("Garoa congelante", "🌧️"),
        61 => ("Chuva fraca", "🌧️"),
        63 => ("Chuva", "🌧️"),
        65 => ("Chuva forte", "🌧️"),
        66 or 67 => ("Chuva congelante", "🌧️"),
        71 or 73 or 75 or 77 => ("Neve", "❄️"),
        80 or 81 or 82 => ("Pancadas de chuva", "🌦️"),
        85 or 86 => ("Pancadas de neve", "🌨️"),
        95 => ("Trovoada", "⛈️"),
        96 or 99 => ("Trovoada com granizo", "⛈️"),
        _ => ("Tempo indefinido", "🌡️"),
    };
}

/// <summary>
/// The weather service: Open-Meteo, free for non-commercial use and with no key (data under CC BY 4.0, so it is credited where shown).
/// Only two things ever leave the computer: the name the user searches for, and the coordinates of the city picked.
/// </summary>
public sealed class OpenMeteoClient
{
    private readonly HttpClient _http;

    public OpenMeteoClient(HttpClient http) => _http = http;

    /// <summary>The cities with a name like this one, the most likely first; empty when none.</summary>
    public async Task<IReadOnlyList<WeatherPlace>> SearchAsync(string name, CancellationToken cancel = default)
    {
        name = name.Trim();
        if (name.Length < 2) return Array.Empty<WeatherPlace>();
        string url = "https://geocoding-api.open-meteo.com/v1/search?count=6&language=pt&format=json&name=" + Uri.EscapeDataString(name);
        return ParsePlaces(await _http.GetStringAsync(url, cancel).ConfigureAwait(false));
    }

    public async Task<WeatherReading> ForecastAsync(WeatherPlace place, CancellationToken cancel = default) =>
        ParseForecast(await _http.GetStringAsync(ForecastUrl(place), cancel).ConfigureAwait(false));

    /// <summary>Two decimals of a degree are about a kilometre: enough for the weather, and no more than that is sent.</summary>
    public static string ForecastUrl(WeatherPlace place) => string.Create(CultureInfo.InvariantCulture,
        $"https://api.open-meteo.com/v1/forecast?latitude={place.Latitude:0.##}&longitude={place.Longitude:0.##}&current=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=3");

    public static IReadOnlyList<WeatherPlace> ParsePlaces(string json)
    {
        using var document = JsonDocument.Parse(json);
        // There is no "results" at all when nothing was found.
        if (!document.RootElement.TryGetProperty("results", out var results)) return Array.Empty<WeatherPlace>();
        var places = new List<WeatherPlace>();
        foreach (var item in results.EnumerateArray())
        {
            if (Text(item, "name") is not { Length: > 0 } name || !item.TryGetProperty("latitude", out var latitude) ||
                !item.TryGetProperty("longitude", out var longitude)) continue;
            var region = new[] { Text(item, "admin1"), Text(item, "country") }
                .Where(part => !string.IsNullOrWhiteSpace(part) && !string.Equals(part, name, StringComparison.OrdinalIgnoreCase));
            places.Add(new WeatherPlace { Name = name, Region = string.Join(", ", region), Latitude = latitude.GetDouble(), Longitude = longitude.GetDouble() });
        }
        // Several places of one district come with the same words, which could not be told apart: the first (the largest) stays.
        return places.DistinctBy(p => (p.Name, p.Region)).ToList();
    }

    public static WeatherReading ParseForecast(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var current = root.GetProperty("current");
        var daily = root.GetProperty("daily");
        var dates = daily.GetProperty("time").EnumerateArray().ToList();
        var codes = daily.GetProperty("weather_code").EnumerateArray().ToList();
        var max = daily.GetProperty("temperature_2m_max").EnumerateArray().ToList();
        var min = daily.GetProperty("temperature_2m_min").EnumerateArray().ToList();
        var days = new List<WeatherDay>();
        for (int i = 0; i < Math.Min(Math.Min(dates.Count, codes.Count), Math.Min(max.Count, min.Count)); i++)
        {
            if (codes[i].ValueKind != JsonValueKind.Number || max[i].ValueKind != JsonValueKind.Number || min[i].ValueKind != JsonValueKind.Number) continue;
            days.Add(new WeatherDay(DateOnly.ParseExact(dates[i].GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                codes[i].GetInt32(), max[i].GetDouble(), min[i].GetDouble()));
        }
        return new WeatherReading(current.GetProperty("temperature_2m").GetDouble(), current.GetProperty("weather_code").GetInt32(),
            current.GetProperty("is_day").GetInt32() == 1, days);
    }

    private static string? Text(JsonElement item, string property) =>
        item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>
/// Keeps the last answer so that opening the panel does not ask the service every time. The card asks every second while on show: a
/// failure is not tried again for a while, and the last good answer stays up in the meantime.
/// </summary>
public sealed class WeatherCache
{
    public static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(30), RetryAfter = TimeSpan.FromMinutes(2), UsableFor = TimeSpan.FromHours(3);

    private readonly Func<WeatherPlace, Task<WeatherReading>> _fetch;
    private readonly Func<DateTime> _now;
    private string _place = "";
    private WeatherReading? _reading;
    private DateTime _readAt, _triedAt;
    private Task<WeatherReading?>? _asking;

    public WeatherCache(Func<WeatherPlace, Task<WeatherReading>> fetch, Func<DateTime> utcNow)
    {
        _fetch = fetch;
        _now = utcNow;
    }

    /// <summary>Null when there is nothing recent enough to show. Call it from one thread.</summary>
    public Task<WeatherReading?> GetAsync(WeatherPlace place)
    {
        string key = OpenMeteoClient.ForecastUrl(place);
        if (key != _place)
        {
            (_place, _reading, _readAt, _triedAt, _asking) = (key, null, default, default, null);
        }
        if (_asking is { IsCompleted: false }) return _asking;

        var now = _now();
        bool fresh = _reading is not null && now - _readAt < FreshFor;
        bool tooSoon = _triedAt != default && now - _triedAt < RetryAfter;
        if (fresh || tooSoon) return Task.FromResult(Usable(now));
        _triedAt = now;
        return _asking = AskAsync(place, key);
    }

    private async Task<WeatherReading?> AskAsync(WeatherPlace place, string key)
    {
        try
        {
            var reading = await _fetch(place);
            if (key != _place) return null;   // another city was picked while waiting
            (_reading, _readAt) = (reading, _now());
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Notch: reading the weather failed: {ex.Message}");
        }
        return key == _place ? Usable(_now()) : null;
    }

    private WeatherReading? Usable(DateTime now) => _reading is not null && now - _readAt < UsableFor ? _reading : null;
}
