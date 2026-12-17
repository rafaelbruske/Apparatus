using System.Net;
using Apparatus.Core.Notch;
using Xunit;

namespace Apparatus.Core.Tests;

public class NotchWeatherTests
{
    private const string Places = """
        {"results":[
          {"name":"São Paulo","latitude":-23.5475,"longitude":-46.63611,"admin1":"São Paulo","country":"Brasil"},
          {"name":"São Paulo","latitude":16.60249,"longitude":-22.90311,"admin1":"Concelho do Sal","country":"Cabo Verde"},
          {"name":"sem coordenadas"}
        ],"generationtime_ms":0.1}
        """;

    private const string Forecast = """
        {"current":{"time":"2026-12-16T15:15","temperature_2m":24.7,"weather_code":95,"is_day":1},
         "daily":{"time":["2026-12-16","2026-12-17","2026-12-18"],"weather_code":[95,80,null],
                  "temperature_2m_max":[28.8,25.3,28.6],"temperature_2m_min":[20.2,19.1,18.3]}}
        """;

    private sealed class Answer : HttpMessageHandler
    {
        private readonly string _body;
        public List<Uri> Asked { get; } = new();
        public Answer(string body) => _body = body;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_body) });
        }
    }

    [Fact]
    public async Task Search_SendsTheNameAndReadsTheCities()
    {
        var answer = new Answer(Places);

        var found = await new OpenMeteoClient(new HttpClient(answer)).SearchAsync("  São Paulo ");

        Assert.Equal(2, found.Count);
        Assert.Equal(("São Paulo", "Brasil"), (found[0].Name, found[0].Region));   // the state has the city's name
        Assert.Equal("Concelho do Sal, Cabo Verde", found[1].Region);
        Assert.EndsWith("name=S%C3%A3o%20Paulo", Assert.Single(answer.Asked).AbsoluteUri);
    }

    [Fact]
    public void Search_PlacesThatReadTheSameAreListedOnce()
    {
        const string same = """
            {"results":[
              {"name":"São Paulo","latitude":40.1,"longitude":-8.1,"admin1":"Distrito de Coimbra","country":"Portugal"},
              {"name":"São Paulo","latitude":40.2,"longitude":-8.2,"admin1":"Distrito de Coimbra","country":"Portugal"}
            ]}
            """;

        Assert.Equal(40.1, Assert.Single(OpenMeteoClient.ParsePlaces(same)).Latitude);
    }

    [Fact]
    public async Task Search_AsksNothingForLessThanTwoLetters_AndGivesNoneWhenNothingIsFound()
    {
        var answer = new Answer("""{"generationtime_ms":0.1}""");
        var client = new OpenMeteoClient(new HttpClient(answer));

        Assert.Empty(await client.SearchAsync(" a "));
        Assert.Empty(answer.Asked);
        Assert.Empty(await client.SearchAsync("zzzz"));
    }

    [Fact]
    public async Task Forecast_SendsOnlyRoundedCoordinates_AndSkipsADayWithAGap()
    {
        var answer = new Answer(Forecast);

        var reading = await new OpenMeteoClient(new HttpClient(answer))
            .ForecastAsync(new WeatherPlace { Name = "São Paulo", Latitude = -23.5475, Longitude = -46.63611 });

        var url = Assert.Single(answer.Asked).AbsoluteUri;
        Assert.Contains("latitude=-23.55&longitude=-46.64", url);
        Assert.DoesNotContain("Paulo", url);
        Assert.Equal((24.7, 95, true), (reading.Temperature, reading.Code, reading.IsDay));
        Assert.Equal(2, reading.Days.Count);
        Assert.Equal(new WeatherDay(new DateOnly(2026, 12, 17), 80, 25.3, 19.1), reading.Days[1]);
    }

    [Theory]
    [InlineData(0, true, "Céu limpo", "☀️")]
    [InlineData(0, false, "Céu limpo", "🌙")]
    [InlineData(65, true, "Chuva forte", "🌧️")]
    [InlineData(96, true, "Trovoada com granizo", "⛈️")]
    [InlineData(1234, true, "Tempo indefinido", "🌡️")]
    public void Codes_AreSaidInWords(int code, bool day, string text, string symbol) =>
        Assert.Equal((text, symbol), WeatherCodes.Describe(code, day));

    [Fact]
    public void ACity_IsListedWithItsRegion_AndOnlyTheDataIsSaved()
    {
        var place = new WeatherPlace { Name = "Coimbra", Region = "Minas Gerais, Brasil", Latitude = -20.85, Longitude = -42.8 };

        Assert.Equal("Coimbra — Minas Gerais, Brasil", place.Label);
        Assert.Equal("Coimbra", new WeatherPlace { Name = "Coimbra" }.Label);
        Assert.DoesNotContain("Label", System.Text.Json.JsonSerializer.Serialize(place));
    }

    private static readonly WeatherPlace City = new() { Name = "a", Latitude = 1, Longitude = 2 };

    private static WeatherReading Reading(double temperature) => new(temperature, 0, true, Array.Empty<WeatherDay>());

    [Fact]
    public async Task Cache_AsksAgainOnlyAfterHalfAnHour_OrForAnotherCity()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        int asked = 0;
        var cache = new WeatherCache(_ => Task.FromResult(Reading(++asked)), () => now);

        Assert.Equal(1, (await cache.GetAsync(City))!.Temperature);
        now += WeatherCache.FreshFor - TimeSpan.FromSeconds(1);
        Assert.Equal(1, (await cache.GetAsync(City))!.Temperature);
        now += TimeSpan.FromSeconds(2);
        Assert.Equal(2, (await cache.GetAsync(City))!.Temperature);
        Assert.Equal(3, (await cache.GetAsync(new WeatherPlace { Name = "b", Latitude = 3, Longitude = 4 }))!.Temperature);
    }

    [Fact]
    public async Task Cache_AfterAFailure_WaitsAndKeepsTheLastAnswerForAWhile()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        int asked = 0;
        bool down = false;
        var cache = new WeatherCache(_ =>
        {
            asked++;
            return down ? throw new HttpRequestException("no network") : Task.FromResult(Reading(20));
        }, () => now);
        await cache.GetAsync(City);

        down = true;
        now += WeatherCache.FreshFor + TimeSpan.FromSeconds(1);
        Assert.Equal(20, (await cache.GetAsync(City))!.Temperature);
        Assert.Equal(20, (await cache.GetAsync(City))!.Temperature);
        Assert.Equal(2, asked);   // not again right away

        now += WeatherCache.UsableFor;
        Assert.Null(await cache.GetAsync(City));
    }
}
