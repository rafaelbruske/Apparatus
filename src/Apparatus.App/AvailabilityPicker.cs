using Apparatus.Core.Sync;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Apparatus.App;

/// <summary>
/// The "Disponível em" of the snippet and action editors: every computer, chosen computers, or only this one. It only holds the
/// choice; the editor applies it when the item is saved.
/// </summary>
internal sealed class AvailabilityPicker : StackPanel
{
    private const int Everywhere = 0, Chosen = 1, OnlyHere = 2;

    private readonly ComboBox _box = new() { Header = "Disponível em", Width = 320 };
    private readonly StackPanel _computers = new();
    private readonly TextBlock _hint = new() { FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
    private readonly ComboBoxItem _chosen = new() { Content = "Computadores escolhidos" };
    private readonly List<(CheckBox Box, string Id)> _checks = new();
    private SyncAvailability _loaded = SyncAvailability.Everywhere;
    private string _thisId = "";
    private bool _existing, _syncOn, _loading;

    public AvailabilityPicker()
    {
        Spacing = 6;
        _box.Items.Add(new ComboBoxItem { Content = "Todos os computadores" });
        _box.Items.Add(_chosen);
        _box.Items.Add(new ComboBoxItem { Content = "Só neste computador" });
        AutomationProperties.SetAutomationId(_box, "AvailabilityBox");
        AutomationProperties.SetAutomationId(_hint, "AvailabilityHint");
        _box.SelectionChanged += (_, _) => Edited();
        Children.Add(_box);
        Children.Add(_computers);
        Children.Add(_hint);
    }

    /// <summary>Raised when the user changes the choice.</summary>
    public event Action? Changed;

    /// <summary>The choice on screen; null while no computer is marked.</summary>
    public SyncAvailability? Value => _box.SelectedIndex switch
    {
        OnlyHere => SyncAvailability.Here,
        Chosen => _checks.Any(c => c.Box.IsChecked == true)
            ? SyncAvailability.On(_checks.Where(c => c.Box.IsChecked == true).Select(c => c.Id).Order(StringComparer.Ordinal))
            : null,
        _ => SyncAvailability.Everywhere,
    };

    /// <summary>A text that changes with the choice, for the editor to know there is something to save.</summary>
    public string Key => Value is { } v ? $"{v.OnlyHere}:{(v.Devices is null ? "*" : string.Join(",", v.Devices))}" : "?";

    public void Load(SyncService sync, SyncKind kind, string uid, bool existing)
    {
        _loading = true;
        _loaded = uid.Length == 0 ? SyncAvailability.Everywhere : sync.Availability(kind, uid);
        _existing = existing;
        _syncOn = sync.IsActive;

        var me = sync.ThisDevice;
        _thisId = me.Id;
        var computers = new List<SyncDevice> { new(me.Id, $"Este computador ({me.Name})") };
        computers.AddRange(sync.OtherDevices);
        // A computer the item names but nobody has heard of lately still shows, so saving does not drop it by accident.
        computers.AddRange((_loaded.Devices ?? Array.Empty<string>()).Where(d => computers.All(c => c.Id != d))
            .Select(d => new SyncDevice(d, "Outro computador")).ToList());

        _checks.Clear();
        _computers.Children.Clear();
        for (int i = 0; i < computers.Count; i++)
        {
            var check = new CheckBox { Content = computers[i].Name, IsChecked = _loaded.Devices?.Contains(computers[i].Id) ?? true };
            AutomationProperties.SetAutomationId(check, $"AvailabilityDevice{i}");
            check.Checked += (_, _) => Edited();
            check.Unchecked += (_, _) => Edited();
            _checks.Add((check, computers[i].Id));
            _computers.Children.Add(check);
        }
        _chosen.IsEnabled = computers.Count > 1;
        _box.SelectedIndex = _loaded.OnlyHere ? OnlyHere : _loaded.Devices is null ? Everywhere : Chosen;
        Describe();
        _loading = false;
    }

    private void Edited()
    {
        if (_loading) return;
        Describe();
        Changed?.Invoke();
    }

    private void Describe()
    {
        _computers.Visibility = _box.SelectedIndex == Chosen ? Visibility.Visible : Visibility.Collapsed;
        _hint.Text = _box.SelectedIndex switch
        {
            OnlyHere when _existing && !_loaded.OnlyHere && _syncOn => "Ao salvar, ele é retirado dos outros computadores. O conteúdo não sai mais daqui.",
            OnlyHere => "Não é enviado a outro computador.",
            Chosen when Value is null => "Marque ao menos um computador.",
            Chosen when _existing && _checks.Any(c => c.Id == _thisId && c.Box.IsChecked != true) =>
                "Ao salvar, o item sai deste computador e fica só nos marcados.",
            _ when !_syncOn => "Vale quando a sincronização estiver ligada (Configurações → Backup e sincronização).",
            _ when !_chosen.IsEnabled => "Para escolher computadores, o outro precisa ter sincronizado ao menos uma vez.",
            _ => "",
        };
        _hint.Visibility = _hint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
