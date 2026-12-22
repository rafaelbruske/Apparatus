using Apparatus.Core.Install;
using Apparatus.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Apparatus.App;

/// <summary>
/// Opens once, after a new installation: the few choices worth making at the start. Every choice takes effect as it is made, so
/// closing the window keeps what was chosen and leaves the rest off. Switching a module on asks the app to show that module's page.
/// </summary>
public sealed partial class FirstSetupWindow : Window
{
    private readonly AppServices _services;
    private bool _loading;

    /// <summary>A module was switched on (show its page) or off (close it).</summary>
    public Action<string, bool>? ModuleChanged { get; set; }

    public FirstSetupWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        DialogWindows.Prepare(this, AppTitleBar, 560, 760);
        Load();

        // The page of a module can switch it off again: the boxes follow the settings.
        _services.Settings.Changed += OnSettingsChanged;
        Closed += (_, _) => _services.Settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, AppSettings settings) => DispatcherQueue.TryEnqueue(Load);

    private void Load()
    {
        _loading = true;
        var s = _services.Settings.Current;
        ShortcutCheck.IsChecked = DesktopShortcut.ForCurrentUser().Exists;
        UpdatesCheck.IsChecked = s.CheckUpdates;
        FrequencyBox.IsEnabled = s.CheckUpdates;
        FrequencyBox.SelectedItem = FrequencyBox.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => (string)i.Tag == s.UpdateCheckFrequency) ?? FrequencyBox.Items[0];
        ClipboardCheck.IsChecked = s.ClipboardHistory;
        CaptureCheck.IsChecked = s.CaptureEnabled;
        NotchCheck.IsChecked = s.NotchEnabled;
        StartCheck.IsChecked = s.StartMenuEnabled;
        _loading = false;
    }

    private void OnShortcutClicked(object sender, RoutedEventArgs e)
    {
        var shortcut = DesktopShortcut.ForCurrentUser();
        bool done = ShortcutCheck.IsChecked == true ? shortcut.TryCreate() : shortcut.TryRemove();
        if (done) SetupInfo.IsOpen = false;
        else Say("Não foi possível mudar o atalho da área de trabalho.", InfoBarSeverity.Error);
        Load();
    }

    private void OnUpdatesClicked(object sender, RoutedEventArgs e)
    {
        bool on = UpdatesCheck.IsChecked == true;
        _services.ApplySettings(s => s.CheckUpdates = on);
        _services.Updates.Start();
        FrequencyBox.IsEnabled = on;
    }

    private void OnFrequencyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || FrequencyBox.SelectedItem is not ComboBoxItem { Tag: string frequency }) return;
        _services.ApplySettings(s => s.UpdateCheckFrequency = frequency);
    }

    private void OnModuleClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: string page } box) return;
        bool on = box.IsChecked == true;
        SetupInfo.IsOpen = false;

        switch (page)
        {
            case "clipboard": _services.ApplySettings(s => s.ClipboardHistory = on); break;
            case "notch": _services.ApplySettings(s => s.NotchEnabled = on); break;
            case "start": _services.ApplySettings(s => s.StartMenuEnabled = on); break;
            case "capture" when _services.CaptureHost is { } capture:
                if (!on)
                {
                    capture.Disable();
                    break;
                }
                // Turning the capture on takes a key and changes a Windows option, so it has its own routine, which can refuse.
                var outcome = capture.Enable();
                if (outcome.Message.Length > 0) Say(outcome.Message, outcome.Success ? InfoBarSeverity.Warning : InfoBarSeverity.Error);
                if (!outcome.Success)
                {
                    Load();
                    return;
                }
                break;
        }
        ModuleChanged?.Invoke(page, on);
    }

    private void Say(string message, InfoBarSeverity severity)
    {
        SetupInfo.Severity = severity;
        SetupInfo.Message = message;
        SetupInfo.IsOpen = true;
    }

    private void OnDone(object sender, RoutedEventArgs e) => Close();
}
