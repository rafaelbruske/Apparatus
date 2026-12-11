using Apparatus.Core.Extensions;
using Apparatus.Native;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;

namespace Apparatus.App;

/// <summary>
/// The small always-on-top window behind an extension's "form" action. It stays open while the extension checks what was
/// typed: an error is shown here, to try again; a success closes it. Enter confirms, Esc cancels. Nothing typed is kept.
/// </summary>
public sealed class ExtensionFormWindow : Window
{
    private const double WidthDip = 460;
    private const int MinWaitMs = 200;
    private const int SuccessMs = 1200;

    private readonly ExtForm _form;
    private readonly Func<IReadOnlyDictionary<string, string>, Task<ExtOutcome>> _submit;
    private readonly Action<string, ExtOutcome> _report;
    private readonly List<(ExtField Field, Control Input)> _inputs = new();
    private readonly Button _confirm;
    private readonly ProgressRing _spinner;
    private readonly TextBlock _status;
    private bool _busy;
    private bool _closed;

    /// <param name="submit">Sends the values to the extension.</param>
    /// <param name="report">Used when the window was closed before the extension answered.</param>
    public ExtensionFormWindow(ExtForm form, Func<IReadOnlyDictionary<string, string>, Task<ExtOutcome>> submit, Action<string, ExtOutcome> report)
    {
        _form = form;
        _submit = submit;
        _report = report;
        Title = form.Title;
        SystemBackdrop = new DesktopAcrylicBackdrop();

        var panel = new StackPanel { Spacing = 12, Padding = new Thickness(24, 20, 24, 20) };
        panel.Children.Add(new TextBlock { Text = form.Title, Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"], TextTrimming = TextTrimming.CharacterEllipsis });

        foreach (var field in form.Fields)
        {
            Control input;
            if (field.Type == "password")
            {
                input = new PasswordBox { Header = field.Label, Password = field.Default };
            }
            else if (field.Type == "choice")
            {
                var combo = new ComboBox { Header = field.Label, HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = field.Options };
                combo.SelectedItem = field.Default;
                if (combo.SelectedIndex < 0) combo.SelectedIndex = 0;
                input = combo;
            }
            else
            {
                input = new TextBox { Header = field.Label, Text = field.Default };
            }
            _inputs.Add((field, input));
            panel.Children.Add(input);
        }

        _spinner = new ProgressRing { Width = 18, Height = 18, MinWidth = 18, MinHeight = 18, IsActive = false, Visibility = Visibility.Collapsed };
        _status = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
        var statusRow = new Grid { ColumnSpacing = 8, Height = 48 };
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusRow.ColumnDefinitions.Add(new ColumnDefinition());
        _spinner.VerticalAlignment = _status.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_status, 1);
        statusRow.Children.Add(_spinner);
        statusRow.Children.Add(_status);
        panel.Children.Add(statusRow);

        _confirm = new Button { Content = form.Button, Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        _confirm.Click += (_, _) => Confirm();
        var cancel = new Button { Content = "Cancelar" };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_confirm);
        panel.Children.Add(buttons);
        panel.KeyDown += OnKeyDown;
        // Asking for the focus before the boxes are on screen is silently ignored.
        panel.Loaded += (_, _) => DispatcherQueue.TryEnqueue(() => FirstToFill().Focus(FocusState.Programmatic));
        Content = panel;

        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsMinimizable = false;
        presenter.IsMaximizable = false;
        presenter.IsAlwaysOnTop = true;
        AppWindow.IsShownInSwitchers = false;
        WindowHelpers.UseRoundedCorners(WindowNative.GetWindowHandle(this));

        Closed += (_, _) => _closed = true;
    }

    public void Open()
    {
        Place();
        BringForward();
    }

    public void BringForward()
    {
        Activate();
        WindowHelpers.BringToForeground(WindowNative.GetWindowHandle(this));
    }

    /// <summary>The first empty box, so a field that came filled in (a user name) does not have to be tabbed past.</summary>
    private Control FirstToFill() =>
        _inputs.FirstOrDefault(i => i.Input is TextBox { Text.Length: 0 } or PasswordBox { Password.Length: 0 }).Input ?? _inputs[0].Input;

    private void Place()
    {
        var hwnd = WindowNative.GetWindowHandle(this);
        var (cx, cy) = WindowHelpers.CursorPosition();
        var area = DisplayArea.GetFromPoint(new PointInt32(cx, cy), DisplayAreaFallback.Nearest).WorkArea;
        AppWindow.Move(new PointInt32(area.X + 40, area.Y + 40));
        double scale = WindowHelpers.GetScale(hwnd);

        double height = 52 + _inputs.Count * 76 + 120;
        int w = (int)(WidthDip * scale), h = (int)(height * scale);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (int)(area.Height * 0.25), w, Math.Min(h, area.Height)));
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter) { Confirm(); e.Handled = true; }
        else if (e.Key == VirtualKey.Escape) { Close(); e.Handled = true; }
    }

    private async void Confirm()
    {
        if (_busy) return;
        _busy = true;
        var values = _inputs.ToDictionary(i => i.Field.Id, i => i.Input switch
        {
            TextBox t => t.Text,
            PasswordBox p => p.Password,
            ComboBox c => c.SelectedItem as string ?? "",
            _ => "",
        });
        SetEnabled(false);
        Say("Aguarde…", brush: null, waiting: true);

        var shortest = Task.Delay(MinWaitMs);
        var outcome = await _submit(values);
        await shortest;

        if (_closed)
        {
            _report(_form.Title, outcome);
            return;
        }
        if (outcome.Ok)
        {
            Say("✓ " + (outcome.Message.Length > 0 ? outcome.Message : "Pronto"), "SystemFillColorSuccessBrush", waiting: false);
            await Task.Delay(SuccessMs);
            if (!_closed) Close();
            return;
        }

        _busy = false;
        SetEnabled(true);
        Say(outcome.Message.Length > 0 ? outcome.Message : "Não deu certo.", "SystemFillColorCriticalBrush", waiting: false);
        // A refused password is typed again.
        if (_inputs.FirstOrDefault(i => i.Input is PasswordBox).Input is PasswordBox password)
        {
            password.Focus(FocusState.Programmatic);
            password.SelectAll();
        }
        else _inputs[0].Input.Focus(FocusState.Programmatic);
    }

    private void SetEnabled(bool enabled)
    {
        foreach (var (_, input) in _inputs) input.IsEnabled = enabled;
        _confirm.IsEnabled = enabled;
    }

    private void Say(string text, string? brush, bool waiting)
    {
        _spinner.IsActive = waiting;
        _spinner.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        _status.Text = text;
        if (brush is null) _status.ClearValue(TextBlock.ForegroundProperty);
        else _status.Foreground = (Brush)Application.Current.Resources[brush];
    }
}
