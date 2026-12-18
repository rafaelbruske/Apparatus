using Apparatus.Core;
using Apparatus.Core.Notch;
using Apparatus.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Apparatus.App;

/// <summary>The "Notch" page of the settings window: switching it on and how it opens. The cards are arranged on the panel itself.</summary>
public sealed partial class SettingsView
{
    /// <summary>The city can also be chosen on the panel.</summary>
    private void OnSettingsChangedForNotch(object? sender, AppSettings settings) => DispatcherQueue.TryEnqueue(ShowNotchCity);

    private void LoadNotch()
    {
        var s = _services.Settings.Current;
        NotchSwitch.IsOn = s.NotchEnabled;
        NotchDelayBox.Value = NotchOptions.OpenDelayMs(s);
        NotchZoneBox.Value = NotchOptions.ZoneWidthDip(s);
        Select(NotchScreensBox, NotchOptions.AllScreens(s) ? "all" : "primary");
        ShowNotchCity();
        ShowNotchTemperatures();
    }

    private void OnNotchToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _services.ApplySettings(s => s.NotchEnabled = NotchSwitch.IsOn);
    }

    private void OnNotchNumberChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading || double.IsNaN(args.NewValue)) return;
        int delay = (int)NotchDelayBox.Value, zone = (int)NotchZoneBox.Value;
        _services.ApplySettings(s =>
        {
            if (!double.IsNaN(NotchDelayBox.Value)) s.NotchOpenDelayMs = Math.Clamp(delay, NotchOptions.MinDelayMs, NotchOptions.MaxDelayMs);
            if (!double.IsNaN(NotchZoneBox.Value)) s.NotchZoneWidth = Math.Clamp(zone, NotchOptions.MinZoneWidth, NotchOptions.MaxZoneWidth);
        });
    }

    private void OnNotchScreensChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        string tag = TagOf(NotchScreensBox);
        if (tag.Length > 0) _services.ApplySettings(s => s.NotchScreens = tag);
    }

    private void OnNotchPreview(object sender, RoutedEventArgs e) => _services.NotchHost?.Preview();

    // ------------------------------------------------------------ the city of the weather card

    private void ShowNotchCity()
    {
        var place = _services.Settings.Current.NotchWeatherPlace;
        NotchCityCurrent.Text = place is null ? "Nenhuma cidade escolhida."
            : place.Region.Length == 0 ? $"Cidade: {place.Name}" : $"Cidade: {place.Name} ({place.Region})";
        NotchCityForgetButton.IsEnabled = place is not null;
    }

    private void OnNotchCityKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        OnNotchCitySearch(sender, e);
    }

    private async void OnNotchCitySearch(object sender, RoutedEventArgs e)
    {
        if (!NotchCitySearchButton.IsEnabled) return;
        NotchCitySearchButton.IsEnabled = false;
        NotchCityResults.Children.Clear();
        try
        {
            var found = await NotchWeatherWeb.Client.SearchAsync(NotchCityBox.Text);
            if (found.Count == 0) NotchCityResults.Children.Add(new TextBlock { Text = "Nenhuma cidade encontrada.", FontSize = 12, Opacity = 0.75 });
            foreach (var place in found)
            {
                var pick = new Button { Content = place.Label };
                pick.Click += (_, _) =>
                {
                    NotchCityResults.Children.Clear();
                    NotchCityBox.Text = "";
                    _services.ApplySettings(s => s.NotchWeatherPlace = place);
                    ShowNotchCity();
                };
                NotchCityResults.Children.Add(pick);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Notch: searching for a city failed: {ex.Message}");
            NotchCityResults.Children.Add(new TextBlock { Text = "Não foi possível buscar. Verifique a internet.", FontSize = 12, Opacity = 0.75 });
        }
        finally { NotchCitySearchButton.IsEnabled = true; }
    }

    private void OnNotchCityForget(object sender, RoutedEventArgs e)
    {
        NotchCityResults.Children.Clear();
        _services.ApplySettings(s => s.NotchWeatherPlace = null);
        ShowNotchCity();
    }

}
