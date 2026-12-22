using Apparatus.Core.Install;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Apparatus.App;

/// <summary>The updates card of the settings window.</summary>
public sealed partial class SettingsView
{
    private bool _updatesHooked;

    private void LoadUpdates()
    {
        var s = _services.Settings.Current;
        UpdateAutoSwitch.IsOn = s.CheckUpdates;
        Select(UpdateFrequencyBox, s.UpdateCheckFrequency);
        UpdateFrequencyBox.IsEnabled = s.CheckUpdates;
        LoadDesktopShortcut();
        RefreshUpdates();
        if (_updatesHooked) return;
        _updatesHooked = true;
        void OnStatus() => DispatcherQueue.TryEnqueue(RefreshUpdates);
        _services.Updates.StatusChanged += OnStatus;
        Closed += (_, _) => _services.Updates.StatusChanged -= OnStatus;
    }

    private void RefreshUpdates()
    {
        var u = _services.Updates;
        string running = typeof(SettingsView).Assembly.GetName().Version?.ToString(3) ?? "?";
        VersionText.Text = u.IsInstalled ? $"Apparatus {u.InstalledVersion} (instalado)" : $"Apparatus {running} (executando de uma pasta de build, sem instalador)";
        UpdateStatusText.Text = u.Status;
        InstallUpdateButton.Visibility = u.AvailableVersion is null ? Visibility.Collapsed : Visibility.Visible;
        if (u.AvailableVersion is { } v) InstallUpdateButton.Content = $"Instalar a versão {v} e reiniciar";

        // Read from the service, so a window opened in the middle of a download shows it too.
        bool downloading = u.DownloadPercent is not null;
        UpdateProgressBar.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        UpdateProgressBar.Value = u.DownloadPercent ?? 0;
        CheckUpdatesButton.IsEnabled = !downloading;
        InstallUpdateButton.IsEnabled = !downloading;
    }

    private void OnUpdateAutoToggled(object sender, RoutedEventArgs e)
    {
        bool on = UpdateAutoSwitch.IsOn;
        UpdateFrequencyBox.IsEnabled = on;
        if (on == _services.Settings.Current.CheckUpdates) return;
        _services.ApplySettings(s => s.CheckUpdates = on);
        _services.Updates.Start();   // takes effect without a restart
    }

    private void OnUpdateFrequencyChanged(object sender, SelectionChangedEventArgs e)
    {
        string frequency = TagOf(UpdateFrequencyBox);
        if (frequency.Length == 0 || frequency == _services.Settings.Current.UpdateCheckFrequency) return;
        _services.ApplySettings(s => s.UpdateCheckFrequency = frequency);
    }

    // The shortcut is a file, not a setting: the switch shows whether it is there.
    private bool _shortcutLoading;

    private void LoadDesktopShortcut()
    {
        _shortcutLoading = true;
        DesktopShortcutSwitch.IsOn = DesktopShortcut.ForCurrentUser().Exists;
        _shortcutLoading = false;
    }

    private void OnDesktopShortcutToggled(object sender, RoutedEventArgs e)
    {
        if (_shortcutLoading) return;
        var shortcut = DesktopShortcut.ForCurrentUser();
        bool done = DesktopShortcutSwitch.IsOn ? shortcut.TryCreate() : shortcut.TryRemove();
        DesktopShortcutNote.Text = done ? "" : "Não foi possível mudar o atalho. Ele é copiado do atalho do menu Iniciar, criado pelo instalador.";
        DesktopShortcutNote.Visibility = done ? Visibility.Collapsed : Visibility.Visible;
        LoadDesktopShortcut();   // show what is really there
    }

    private async void OnCheckUpdates(object sender, RoutedEventArgs e)
    {
        UpdateStatusText.Text = "Verificando…";
        await _services.Updates.CheckAsync();
        RefreshUpdates();
    }

    private async void OnInstallUpdate(object sender, RoutedEventArgs e)
    {
        InstallUpdateButton.IsEnabled = false;   // at once, so a second click cannot land before the first progress report
        await _services.Updates.InstallAndRestartAsync();   // on success the program restarts and never returns here
        RefreshUpdates();
    }
}
