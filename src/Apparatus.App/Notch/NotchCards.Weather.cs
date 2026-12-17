using Apparatus.Core.Notch;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Apparatus.App;

/// <summary>The one connection to the weather service, used by the card and by the city search of the settings.</summary>
internal static class NotchWeatherWeb
{
    public static readonly OpenMeteoClient Client = new(Create());

    private static HttpClient Create()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Apparatus");
        return http;
    }
}

/// <summary>The weather of the city picked in the settings: now on the small card, and two more days on the tall one.</summary>
public sealed class WeatherCardView : NotchCardView
{
    private readonly TextBlock _symbol, _temperature, _sky, _city;
    private readonly StackPanel _days = new() { Spacing = 2 };

    public WeatherCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        bool tall = card.Rows >= 2;
        _symbol = Text("", tall ? 28 : 26);
        _temperature = Text("", tall ? 28 : 22, bold: true);
        _sky = Text("", 12);
        _city = Text("", 11, opacity: 0.7);

        var now = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        now.Children.Add(_symbol);
        now.Children.Add(_temperature);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = tall ? 3 : 0 };
        stack.Children.Add(now);
        if (tall)
        {
            _sky.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(_sky);
        }
        _city.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(_city);
        if (tall)
        {
            _days.Margin = new Thickness(0, 8, 0, 0);
            stack.Children.Add(_days);
        }
        var shell = Shell(stack, new Thickness(8, 4, 8, 4));
        shell.Tapped += (_, _) => { if (Place is null) Owner.OpenSettings(); };
        Element = shell;
        Hint(Element, "Previsão do tempo", "Dados de Open-Meteo.com. A cidade se escolhe no lápis (editar o painel) ou em Configurações → Notch.");
        Apply(null);
    }

    private WeatherPlace? Place => Owner.PlaceInUse;

    public override async Task RefreshAsync()
    {
        if (Place is not { } place)
        {
            Apply(null);
            return;
        }
        Apply(await Owner.Weather.GetAsync(place));
    }

    private void Apply(WeatherReading? reading)
    {
        var place = Place;
        _city.Text = place?.Name ?? "Clique para escolher a cidade";
        _days.Children.Clear();
        if (reading is null)
        {
            _symbol.Text = "🌡️";
            _temperature.Text = "–°";
            _sky.Text = place is null ? "" : "Sem dados agora";
            return;
        }
        var (text, symbol) = WeatherCodes.Describe(reading.Code, reading.IsDay);
        _symbol.Text = symbol;
        _temperature.Text = $"{Math.Round(reading.Temperature):0}°";
        _sky.Text = text;
        if (Card.Rows < 2) return;
        foreach (var day in reading.Days.Skip(1).Take(2))
        {
            var name = day.Date == DateOnly.FromDateTime(DateTime.Today).AddDays(1) ? "Amanhã" : day.Date.ToString("dddd", Pt).Split('-')[0];
            var line = new Grid();
            line.Children.Add(Text(char.ToUpper(name[0], Pt) + name[1..], 11, opacity: 0.7));
            var value = Text($"{WeatherCodes.Describe(day.Code).Symbol} {Math.Round(day.Max):0}° / {Math.Round(day.Min):0}°", 11);
            value.HorizontalAlignment = HorizontalAlignment.Right;
            line.Children.Add(value);
            _days.Children.Add(line);
        }
    }
}
