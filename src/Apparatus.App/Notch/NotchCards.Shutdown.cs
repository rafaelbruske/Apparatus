using Apparatus.Core.Notch;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Apparatus.App;

/// <summary>
/// Shuts the computer down after a wait ("30", "1:30") or at a time of day ("17:30"). Windows keeps the count; the card shows what
/// is waiting and cancels it.
/// </summary>
public sealed class ShutdownCardView : TypingCardView
{
    private readonly StackPanel _idle = new() { Spacing = 5 }, _waiting = new() { Spacing = 4, Visibility = Visibility.Collapsed };
    private readonly TextBox _box;
    private readonly Button _wait, _clock;
    private readonly TextBlock _message, _when, _left;
    private readonly Button _warn;
    private readonly TextBlock _warnShown;
    private readonly StackPanel _warnLine;
    private bool _atTime, _busy;
    private int _warnMinutes;

    public ShutdownCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        _wait = Mode("Daqui a", atTime: false);
        _clock = Mode("Às", atTime: true);
        var modes = new Grid { ColumnSpacing = 4 };
        modes.ColumnDefinitions.Add(new ColumnDefinition());
        modes.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(_clock, 1);
        modes.Children.Add(_wait);
        modes.Children.Add(_clock);

        _box = Box("");
        _box.MaxLength = 12;
        _box.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Enter) return;
            e.Handled = true;
            Schedule();
        };
        var go = Wide("Agendar", Schedule);
        go.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        _message = Text("", 10.5, opacity: 0.75);
        _message.TextWrapping = TextWrapping.Wrap;
        _message.MaxLines = 2;

        _warnMinutes = Owner.Shutdown.Preferred;
        _warn = new Button
        {
            Height = 22, MinHeight = 0, MinWidth = 0, Padding = new Thickness(6, 0, 6, 0), HorizontalAlignment = HorizontalAlignment.Right,
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0),
            IsTabStop = false, AllowFocusOnInteraction = false,
        };
        _warn.Click += (_, _) =>
        {
            _warnMinutes = ShutdownPlan.NextWarn(_warnMinutes);
            Owner.Shutdown.Preferred = _warnMinutes;
            ShowWarn();
        };
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(Text("Desligar o PC", 11, opacity: 0.7));
        Grid.SetColumn(_warn, 1);
        header.Children.Add(_warn);

        _idle.Children.Add(header);
        _idle.Children.Add(modes);
        _idle.Children.Add(_box);
        _idle.Children.Add(go);
        _idle.Children.Add(_message);

        _when = Text("", 18, bold: true);
        _left = Text("", 13);
        _left.TextWrapping = TextWrapping.Wrap;
        var note = Text("Os programas abertos são fechados sem salvar.", 10.5, opacity: 0.65);
        note.TextWrapping = TextWrapping.Wrap;
        _warnShown = Text("", 10.5, opacity: 0.8);
        _warnLine = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right };
        _warnLine.Children.Add(Icon("\uEA8F", 10));
        _warnLine.Children.Add(_warnShown);
        Hint(_warnLine, "Aviso antes de desligar", "O Apparatus avisa por uma notificação do Windows alguns minutos antes de o PC desligar.");
        var waitingHeader = new Grid();
        waitingHeader.ColumnDefinitions.Add(new ColumnDefinition());
        waitingHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        waitingHeader.Children.Add(Text("O PC desliga", 11, opacity: 0.7));
        Grid.SetColumn(_warnLine, 1);
        waitingHeader.Children.Add(_warnLine);
        _waiting.Children.Add(waitingHeader);
        _waiting.Children.Add(_when);
        _waiting.Children.Add(_left);
        _waiting.Children.Add(Wide("Cancelar", CancelShutdown));
        _waiting.Children.Add(note);

        var content = new Grid { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(_idle);
        content.Children.Add(_waiting);
        Element = Shell(content, new Thickness(8, 6, 8, 6));
        KeepWheel(Element);
        Hint(Element, "Desligar o PC",
            "Agenda o desligamento do Windows: daqui a um tempo (30 ou 1:30) ou num horário (17:30). Ao chegar a hora, os programas abertos são fechados sem salvar.");
        ShowMode();
        ShowWarn();
        Tick(DateTime.Now);
    }

    private void ShowWarn()
    {
        _warn.Content = WarnContent(_warnMinutes <= 0 ? "Sem aviso" : $"{_warnMinutes} min antes", _warnMinutes > 0);
        Hint(_warn, ShutdownPlan.WarnText(_warnMinutes),
            "Escolhe se o Apparatus manda uma notificação alguns minutos antes de desligar. Clique para mudar: sem aviso, 1, 5, 10 ou 15 minutos antes.");
    }

    private StackPanel WarnContent(string text, bool on)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Opacity = on ? 1 : 0.65 };
        row.Children.Add(Icon("\uEA8F", 10));
        row.Children.Add(new TextBlock { Text = text, FontSize = 10.5 });
        return row;
    }

    private Button Mode(string text, bool atTime)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = text, FontSize = 11 }, Height = 26, MinHeight = 0, MinWidth = 0, Padding = new Thickness(4, 0, 4, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, IsTabStop = false, AllowFocusOnInteraction = false,
        };
        Hint(b, atTime ? "Num horário" : "Daqui a um tempo", atTime ? "Desliga na próxima vez que o relógio marcar o horário (17:30)." : "Desliga depois de minutos ou horas (30, 1:30).");
        b.Click += (_, _) =>
        {
            _atTime = atTime;
            _message.Text = "";
            ShowMode();
        };
        return b;
    }

    private Button Wide(string text, Action click)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = text, FontSize = 12 }, Height = 28, MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Stretch,
            IsTabStop = false, AllowFocusOnInteraction = false,
        };
        b.Click += (_, _) => click();
        return b;
    }

    private void ShowMode()
    {
        _box.PlaceholderText = _atTime ? "Ex.: 17:30" : "Ex.: 30 ou 1:30";
        foreach (var (button, selected) in new[] { (_wait, !_atTime), (_clock, _atTime) })
        {
            button.Background = selected ? Res("AccentFillColorDefaultBrush") : Res("ControlFillColorDefaultBrush");
            button.Foreground = selected ? Res("TextOnAccentFillColorPrimaryBrush") : Res("TextFillColorPrimaryBrush");
        }
    }

    public override void Tick(DateTime now)
    {
        var pending = Owner.Shutdown.Pending(DateTime.UtcNow);
        _idle.Visibility = pending is null ? Visibility.Visible : Visibility.Collapsed;
        _waiting.Visibility = pending is null ? Visibility.Collapsed : Visibility.Visible;
        if (pending is not { } at) return;
        int warn = Owner.Shutdown.Warn;
        // "Sem aviso" also when the notice asked for did not fit (a shutdown closer than it), so that is never a silent surprise.
        _warnShown.Text = warn <= 0 ? "Sem aviso" : Owner.Shutdown.WarnAt(DateTime.UtcNow) is null ? "Avisado" : $"{warn} min antes";
        var local = at.ToLocalTime();
        _when.Text = ShutdownPlan.At(local, now);
        if (!_busy) _left.Text = "faltam " + ShutdownPlan.Remaining(local - now);
    }

    private async void Schedule()
    {
        if (_busy) return;
        var now = DateTime.Now;
        DateTime at;
        if (_atTime)
        {
            if (!ShutdownPlan.TryParseClock(_box.Text, now, out at))
            {
                _message.Text = "Digite um horário, como 17:30.";
                return;
            }
        }
        else if (ShutdownPlan.TryParseDuration(_box.Text, out var wait))
        {
            at = now + wait;
        }
        else
        {
            _message.Text = "Digite 30 ou 1:30 (de 1 min a 24 h).";
            return;
        }

        _busy = true;
        _message.Text = "Agendando…";
        try
        {
            if (await NotchShutdownRunner.ScheduleAsync(ShutdownPlan.Seconds(now, at)))
            {
                int warn = ShutdownPlan.WarnThatFits(_warnMinutes, now, at);
                Owner.Shutdown.Set(at.ToUniversalTime(), warn);
                Owner.ArmShutdownWarning();
                _box.Text = "";
                _message.Text = "";
                Owner.EndTyping();
                Tick(DateTime.Now);
            }
            else
            {
                _message.Text = "O Windows não aceitou o agendamento.";
            }
        }
        finally { _busy = false; }
    }

    private async void CancelShutdown()
    {
        if (_busy) return;
        _busy = true;
        _left.Text = "Cancelando…";
        try
        {
            if (!await Owner.CancelShutdownAsync()) _left.Text = "Não foi possível cancelar.";
        }
        finally { _busy = false; }
        Tick(DateTime.Now);
    }
}
