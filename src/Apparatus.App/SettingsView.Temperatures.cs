using Apparatus.Core.Sensors;
using Microsoft.UI.Xaml;

namespace Apparatus.App;

/// <summary>Settings → Notch → temperatures: the switch, and the state of the service that reads them.</summary>
public sealed partial class SettingsView
{
    private bool _temperaturesBusy;

    private void ShowNotchTemperatures(string? problem = null)
    {
        bool on = _services.Settings.Current.NotchTemperatures;
        var state = NotchTemperatures.State();
        bool installed = state is SensorState.Installed or SensorState.Outdated;

        _temperaturesBusy = true;   // setting the switch here is not the user asking for anything
        NotchTempSwitch.IsOn = on;
        _temperaturesBusy = false;
        NotchTempSwitch.IsEnabled = on || state != SensorState.NotShipped;

        NotchTempStatus.Text = problem ?? state switch
        {
            SensorState.NotShipped => "Esta cópia do Apparatus não traz o serviço de temperaturas.",
            SensorState.NotInstalled => on ? "O serviço não está instalado neste computador." : "O serviço não está instalado.",
            SensorState.Outdated => "Há uma versão nova do serviço. Atualizar pede a permissão de administrador mais uma vez.",
            _ => on ? "Serviço instalado. As temperaturas aparecem no cartão “Desempenho do PC”." : "O serviço continua instalado.",
        };

        NotchTempInstallButton.Content = state == SensorState.Outdated ? "Atualizar o serviço" : "Instalar o serviço";
        NotchTempInstallButton.Visibility = Show(on && state is SensorState.Outdated or SensorState.NotInstalled);
        NotchTempRemoveButton.Visibility = Show(!on && installed);
        NotchTempDriver.Visibility = Show(on && !NotchTemperatures.ProcessorDriverInstalled);

        static Visibility Show(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnNotchTemperaturesToggled(object sender, RoutedEventArgs e)
    {
        // Only a change from what is saved is the user asking: showing the saved state must never bring up the prompt of Windows.
        if (_loading || _temperaturesBusy || NotchTempSwitch.IsOn == _services.Settings.Current.NotchTemperatures) return;
        if (NotchTempSwitch.IsOn)
        {
            if (NotchTemperatures.State() == SensorState.Installed) SetTemperatures(true);
            else await InstallTemperatureServiceAsync();
        }
        else
        {
            SetTemperatures(false);
            if (NotchTemperatures.State() is SensorState.Installed or SensorState.Outdated) await RemoveTemperatureServiceAsync();
        }
        ShowNotchTemperaturesAfterSetup();
    }

    private async void OnNotchTemperaturesInstall(object sender, RoutedEventArgs e)
    {
        await InstallTemperatureServiceAsync();
        ShowNotchTemperaturesAfterSetup();
    }

    private async void OnNotchTemperaturesRemove(object sender, RoutedEventArgs e)
    {
        await RemoveTemperatureServiceAsync();
        ShowNotchTemperaturesAfterSetup();
    }

    private async void OnNotchTemperaturesDriver(object sender, RoutedEventArgs e) =>
        await Windows.System.Launcher.LaunchUriAsync(new Uri("https://pawnio.eu/"));

    private string? _temperaturesProblem;

    private async Task InstallTemperatureServiceAsync()
    {
        BeginTemperatureSetup();
        var result = await NotchTemperatures.InstallAsync();
        if (result == SensorSetupResult.Done) SetTemperatures(true);
        else _temperaturesProblem = result == SensorSetupResult.Cancelled
            ? "Sem a permissão de administrador, nada foi instalado."
            : "Não foi possível instalar o serviço. Veja o log do Apparatus.";
    }

    private async Task RemoveTemperatureServiceAsync()
    {
        BeginTemperatureSetup();
        var result = await NotchTemperatures.RemoveAsync();
        if (result != SensorSetupResult.Done) _temperaturesProblem = result == SensorSetupResult.Cancelled
            ? "Sem a permissão de administrador, o serviço continua instalado."
            : "Não foi possível remover o serviço. Veja o log do Apparatus.";
    }

    private void BeginTemperatureSetup()
    {
        _temperaturesProblem = null;
        NotchTempSwitch.IsEnabled = NotchTempInstallButton.IsEnabled = NotchTempRemoveButton.IsEnabled = false;
        NotchTempStatus.Text = "Aguardando a permissão do Windows…";
    }

    private void ShowNotchTemperaturesAfterSetup()
    {
        NotchTempInstallButton.IsEnabled = NotchTempRemoveButton.IsEnabled = true;
        ShowNotchTemperatures(_temperaturesProblem);
        _temperaturesProblem = null;
    }

    private void SetTemperatures(bool on) => _services.ApplySettings(s => s.NotchTemperatures = on);
}
