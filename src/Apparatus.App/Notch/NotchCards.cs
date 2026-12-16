using System.Globalization;
using Apparatus.Core;
using Apparatus.Core.Notch;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace Apparatus.App;

/// <summary>One card of the open notch: what it shows and what it does when clicked. Built each time the layout changes, never kept while the notch is closed.</summary>
public abstract class NotchCardView
{
    protected static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    protected static readonly FontFamily Icons = new("Segoe Fluent Icons");

    protected NotchCardView(NotchService owner, NotchCard card)
    {
        Owner = owner;
        Card = card;
    }

    protected NotchService Owner { get; }

    protected NotchCard Card { get; }

    public FrameworkElement Element { get; protected set; } = null!;

    /// <summary>Called several times a second while the notch is open: only cheap work.</summary>
    public virtual void Tick(DateTime now) { }

    /// <summary>Called about once a second while open, and when it opens: what has to be asked of the system.</summary>
    public virtual Task RefreshAsync() => Task.CompletedTask;

    // ---------------------------------------------------------------- building blocks

    /// <summary>
    /// What to show in the strip at the bottom of the panel while the pointer is over an element: its name and a short line on what it does.
    /// Used instead of tooltips, which would pop up over the cards (or outside the panel).
    /// </summary>
    protected void Hint(UIElement element, string title, string summary)
    {
        element.PointerEntered += (_, _) => Owner.ShowHint(title, summary);
        element.PointerExited += (_, _) => Owner.ShowHint(null, null);
    }

    protected static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    protected static Border Shell(UIElement content, Thickness? padding = null) => new()
    {
        Background = Res("CardBackgroundFillColorDefaultBrush"),
        BorderBrush = Res("CardStrokeColorDefaultBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(14),
        Padding = padding ?? new Thickness(10),
        Child = content,
    };

    protected static TextBlock Text(string text, double size = 13, bool bold = false, double opacity = 1) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Opacity = opacity,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    protected static FontIcon Icon(string glyph, double size = 16) => new() { Glyph = glyph, FontFamily = Icons, FontSize = size };

    /// <summary>A flat round-ish icon button that does not take the focus (the notch never does).</summary>
    protected Button IconButton(string glyph, Action click, string title, string summary, double size = 30, double glyphSize = 14)
    {
        var b = new Button
        {
            Content = Icon(glyph, glyphSize),
            Width = size, Height = size, Padding = new Thickness(0),
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0),
            IsTabStop = false, AllowFocusOnInteraction = false,
        };
        Hint(b, title, summary);
        b.Click += (_, _) => click();
        return b;
    }
}

// ============================================================================ clock

public sealed class ClockCardView : NotchCardView
{
    private readonly TextBlock? _digital;
    private readonly Line? _hour, _minute, _second;
    private const double Face = 116;

    public ClockCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        if (card.Cols == 2 && card.Rows == 2)
        {
            var canvas = new Canvas { Width = Face, Height = Face, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            canvas.Children.Add(new Ellipse { Width = Face, Height = Face, Stroke = Res("TextFillColorTertiaryBrush"), StrokeThickness = 2 });
            for (int i = 0; i < 12; i++)
            {
                double a = i * Math.PI / 6, r1 = i % 3 == 0 ? Face / 2 - 12 : Face / 2 - 8, r2 = Face / 2 - 4;
                canvas.Children.Add(new Line
                {
                    X1 = Face / 2 + Math.Sin(a) * r1, Y1 = Face / 2 - Math.Cos(a) * r1, X2 = Face / 2 + Math.Sin(a) * r2, Y2 = Face / 2 - Math.Cos(a) * r2,
                    Stroke = Res("TextFillColorSecondaryBrush"), StrokeThickness = i % 3 == 0 ? 2 : 1,
                });
            }
            _hour = Hand(canvas, "TextFillColorPrimaryBrush", 4);
            _minute = Hand(canvas, "TextFillColorPrimaryBrush", 3);
            _second = Hand(canvas, "AccentFillColorDefaultBrush", 1.5);
            Element = Shell(canvas, new Thickness(4));
        }
        else
        {
            bool wide = card.Cols >= 2;
            _digital = Text("", wide ? 30 : 22, bold: true);
            _digital.HorizontalAlignment = HorizontalAlignment.Center;
            _digital.VerticalAlignment = VerticalAlignment.Center;
            Element = Shell(_digital);
        }
        Tick(DateTime.Now);
    }

    private static Line Hand(Canvas canvas, string brush, double thickness)
    {
        var line = new Line { Stroke = Res(brush), StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        canvas.Children.Add(line);
        return line;
    }

    private static void Point(Line l, double angleDeg, double length)
    {
        double a = angleDeg * Math.PI / 180, c = Face / 2;
        l.X1 = c; l.Y1 = c; l.X2 = c + Math.Sin(a) * length; l.Y2 = c - Math.Cos(a) * length;
    }

    public override void Tick(DateTime now)
    {
        if (_digital is not null)
        {
            _digital.Text = Card.Cols >= 2 ? now.ToString("HH:mm:ss", Pt) : now.ToString("HH:mm", Pt);
            return;
        }
        var a = ClockAngles.At(now);
        Point(_hour!, a.Hour, Face / 2 - 30);
        Point(_minute!, a.Minute, Face / 2 - 16);
        Point(_second!, a.Second, Face / 2 - 10);
    }
}

// ============================================================================ date

public sealed class DateCardView : NotchCardView
{
    private readonly TextBlock _top, _middle, _bottom;

    public DateCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        _top = Text("", 11, opacity: 0.7);
        _middle = Text("", card.Cols >= 2 ? 18 : 28, bold: true);   // "30 de setembro" has to fit the wide card
        _bottom = Text("", 11, opacity: 0.7);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(_top);
        stack.Children.Add(_middle);
        stack.Children.Add(_bottom);
        foreach (TextBlock t in stack.Children) t.HorizontalAlignment = HorizontalAlignment.Center;
        Element = Shell(stack);
        Tick(DateTime.Now);
    }

    public override void Tick(DateTime now)
    {
        if (Card.Cols >= 2)
        {
            _top.Text = Capitalize(now.ToString("dddd", Pt));
            _middle.Text = now.ToString("d 'de' MMMM", Pt);
            _bottom.Text = now.ToString("yyyy", Pt);
        }
        else
        {
            _top.Text = Capitalize(now.ToString("ddd", Pt)).TrimEnd('.');
            _middle.Text = now.Day.ToString(Pt);
            _bottom.Text = Capitalize(now.ToString("MMM", Pt)).TrimEnd('.');
        }
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0], Pt) + s[1..];
}

// ============================================================================ timer

public sealed class TimerCardView : NotchCardView
{
    private readonly TextBlock _time;
    private readonly FontIcon _toggleIcon;

    public TimerCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        _time = Text("", 26, bold: true);
        _time.HorizontalAlignment = HorizontalAlignment.Left;
        var toggle = IconButton("\uE768", () => { Owner.Timer.Toggle(DateTime.UtcNow); Tick(DateTime.Now); }, "Iniciar ou pausar", "Liga ou pausa a contagem regressiva.", 28, 13);
        _toggleIcon = (FontIcon)toggle.Content;
        var less = IconButton("\uE738", () => { Owner.Timer.AdjustMinutes(-5, DateTime.UtcNow); Tick(DateTime.Now); }, "Menos 5 minutos", "Diminui em 5 minutos o tempo do timer.", 28, 11);
        var more = IconButton("\uE710", () => { Owner.Timer.AdjustMinutes(+5, DateTime.UtcNow); Tick(DateTime.Now); }, "Mais 5 minutos", "Aumenta em 5 minutos o tempo do timer.", 28, 11);
        var reset = IconButton("\uE72C", () => { Owner.Timer.Reset(); Tick(DateTime.Now); }, "Zerar o timer", "Para a contagem e volta ao tempo escolhido.", 28, 11);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-6, 0, 0, 0) };
        buttons.Children.Add(toggle);
        buttons.Children.Add(reset);
        buttons.Children.Add(less);
        buttons.Children.Add(more);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 0 };
        stack.Children.Add(_time);
        stack.Children.Add(buttons);
        Element = Shell(stack, new Thickness(12, 4, 8, 4));
        Tick(DateTime.Now);
    }

    public override void Tick(DateTime now)
    {
        var t = Owner.Timer;
        _time.Text = t.Text(DateTime.UtcNow);
        _toggleIcon.Glyph = t.IsRunning ? "\uE769" : "\uE768";
    }
}

// ============================================================================ counter

public sealed class CounterCardView : NotchCardView
{
    private readonly TextBlock _value;

    public CounterCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        _value = Text("", 24, bold: true);
        _value.HorizontalAlignment = HorizontalAlignment.Center;
        _value.Tapped += (_, _) => { Owner.Counter = 0; Tick(DateTime.Now); };
        Hint(_value, "Contador", "Clique no número para voltar a zero.");
        var buttons = new Grid { ColumnSpacing = 2 };
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        var minus = IconButton("", () => { Owner.Counter--; Tick(DateTime.Now); }, "Menos um", "Diminui o contador em um.", 28, 11);
        var plus = IconButton("", () => { Owner.Counter++; Tick(DateTime.Now); }, "Mais um", "Aumenta o contador em um.", 28, 11);
        minus.HorizontalAlignment = HorizontalAlignment.Center;
        plus.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetColumn(plus, 1);
        buttons.Children.Add(minus);
        buttons.Children.Add(plus);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        stack.Children.Add(_value);
        stack.Children.Add(buttons);
        Element = Shell(stack, new Thickness(4));
        Tick(DateTime.Now);
    }

    public override void Tick(DateTime now) => _value.Text = Owner.Counter.ToString(Pt);
}

// ============================================================================ disk

public sealed class DiskCardView : NotchCardView
{
    private readonly TextBlock _title, _free;
    private readonly ProgressBar _bar = new() { Minimum = 0, Maximum = 100, Height = 4 };
    private long _lastRead;

    public DiskCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        _title = Text(DriveName(card.Arg), 13, bold: true);
        _free = Text("", 11, opacity: 0.7);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 3 };
        stack.Children.Add(_title);
        stack.Children.Add(_bar);
        stack.Children.Add(_free);
        Element = Shell(stack);
    }

    private static string DriveName(string arg)
    {
        string d = (arg ?? "").Trim().TrimEnd('\\', '/');
        return d.Length == 0 ? "C:" : d.Length == 1 ? d.ToUpperInvariant() + ":" : d;
    }

    public override Task RefreshAsync()
    {
        // Asking a drive for its size can wait on a sleeping disk or an unplugged network share: not on the UI thread, and not every second.
        if (Environment.TickCount64 - _lastRead < 15_000 && _lastRead != 0) return Task.CompletedTask;
        _lastRead = Environment.TickCount64;
        string name = DriveName(Card.Arg);
        return Task.Run(() =>
        {
            long total = 0, free = 0;
            try
            {
                var info = new DriveInfo(name);
                if (info.IsReady) { total = info.TotalSize; free = info.AvailableFreeSpace; }
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
            Element.DispatcherQueue.TryEnqueue(() =>
            {
                if (total <= 0) { _free.Text = "Indisponível"; _bar.Value = 0; return; }
                _bar.Value = (total - free) * 100.0 / total;
                _free.Text = Card.Cols >= 2 ? $"{NotchFormat.Bytes(free)} livres de {NotchFormat.Bytes(total)}" : $"{NotchFormat.Bytes(free)} livres";
            });
        });
    }
}

// ============================================================================ clipboard

public sealed class ClipboardCardView : NotchCardView
{
    private readonly StackPanel _items = new() { Spacing = 4 };
    private readonly TextBlock _header = Text("Área de transferência", 11, opacity: 0.7);
    private string _lastKey = "";

    public ClipboardCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(_header);
        stack.Children.Add(_items);
        Element = Shell(stack);
    }

    public override Task RefreshAsync()
    {
        var store = Owner.Services.ClipboardStore;
        int wanted = Card.Rows >= 2 ? 3 : 1;
        var entries = store.IsAvailable ? store.All.Take(wanted).ToList() : new List<Apparatus.Core.Clipboard.ClipEntry>();
        string key = string.Join("|", entries.Select(e => e.Id));
        if (key == _lastKey && (entries.Count > 0 || _items.Children.Count > 0)) return Task.CompletedTask;
        _lastKey = key;

        _items.Children.Clear();
        if (entries.Count == 0)
        {
            _items.Children.Add(Text(store.IsAvailable ? "Nada copiado ainda" : "Histórico indisponível", 12, opacity: 0.6));
            return Task.CompletedTask;
        }
        foreach (var entry in entries)
        {
            var line = Text(NotchFormat.OneLine(entry.Text, Card.Cols >= 3 ? 70 : 34), 12);
            var row = new Border
            {
                Child = line, CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 3, 6, 3),
                Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
            };
            Hint(row, "Copiar de novo", "Coloca este item de volta na área de transferência.");
            string text = entry.Text;
            row.Tapped += async (_, _) =>
            {
                try
                {
                    await ClipboardWriter.CopyTextAsync(text);
                    line.Text = "Copiado";
                }
                catch (Exception ex)
                {
                    AppLog.Warn($"Notch: copying from the history failed: {ex.Message}");
                    line.Text = "Não foi possível copiar";
                }
            };
            _items.Children.Add(row);
        }
        return Task.CompletedTask;
    }
}

// ============================================================================ media

public sealed class MediaCardView : NotchCardView
{
    private readonly Image _cover = new() { Stretch = Stretch.UniformToFill };
    private readonly Border _coverBox;
    private readonly TextBlock _title, _artist, _time;
    private readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 1, Height = 4 };
    private readonly Button _play;
    private readonly FontIcon _playIcon;
    private MediaSnapshot? _last;

    public MediaCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        bool tall = card.Rows >= 2;
        double coverSize = tall ? 56 : 58;
        _coverBox = new Border
        {
            Width = coverSize, Height = coverSize, CornerRadius = new CornerRadius(8), Child = _cover,
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
        };
        _title = Text("Nada tocando", 13, bold: true);
        _artist = Text("", 11, opacity: 0.7);
        _time = Text("", 10, opacity: 0.6);
        _play = IconButton("", () => _ = Act(Owner.Media.ToggleAsync), "Tocar ou pausar", "Controla a mídia que está tocando no Windows.", 34, 16);
        _playIcon = (FontIcon)_play.Content;
        var prev = IconButton("", () => _ = Act(Owner.Media.PreviousAsync), "Faixa anterior", "Volta para a faixa anterior da mídia que está tocando.", 30, 13);
        var next = IconButton("", () => _ = Act(Owner.Media.NextAsync), "Próxima faixa", "Pula para a próxima faixa da mídia que está tocando.", 30, 13);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        controls.Children.Add(prev);
        controls.Children.Add(_play);
        controls.Children.Add(next);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        texts.Children.Add(_title);
        texts.Children.Add(_artist);

        if (tall)
        {
            var top = new Grid { ColumnSpacing = 8 };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.Children.Add(_coverBox);
            Grid.SetColumn(texts, 1);
            top.Children.Add(texts);
            var stack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(top);
            stack.Children.Add(_progress);
            stack.Children.Add(controls);
            Element = Shell(stack, new Thickness(10, 8, 10, 4));
        }
        else
        {
            var middle = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
            middle.Children.Add(texts);
            middle.Children.Add(_progress);
            middle.Children.Add(_time);
            var grid = new Grid { ColumnSpacing = 10 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(_coverBox);
            Grid.SetColumn(middle, 1);
            grid.Children.Add(middle);
            controls.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(controls, 2);
            grid.Children.Add(controls);
            Element = Shell(grid, new Thickness(10, 6, 8, 6));
        }
        Apply(null);
    }

    private async Task Act(Func<Task> command)
    {
        await command();
        await Task.Delay(250);   // the session takes a moment to report its new state
        await RefreshAsync();
    }

    public override async Task RefreshAsync()
    {
        var snapshot = await Owner.Media.ReadAsync();
        Apply(snapshot);
    }

    public override void Tick(DateTime now)
    {
        // Between two readings the bar keeps moving by itself.
        if (_last is { Playing: true } m && m.Duration > TimeSpan.Zero)
        {
            var advanced = m.Position + (DateTime.UtcNow - _readAt);
            if (advanced > m.Duration) advanced = m.Duration;
            _progress.Value = advanced / m.Duration;
            _time.Text = $"{NotchFormat.Position(advanced)} / {NotchFormat.Position(m.Duration)}";
        }
    }

    private DateTime _readAt = DateTime.UtcNow;

    private void Apply(MediaSnapshot? m)
    {
        _last = m;
        _readAt = DateTime.UtcNow;
        if (m is null || (m.Title.Length == 0 && m.Artist.Length == 0))
        {
            _title.Text = "Nada tocando";
            _artist.Text = "";
            _time.Text = "";
            _progress.Value = 0;
            _cover.Source = null;
            _playIcon.Glyph = "";
            return;
        }
        _title.Text = m.Title;
        _artist.Text = m.Artist;
        _playIcon.Glyph = m.Playing ? "" : "";
        _cover.Source = Owner.Media.Thumbnail;
        _progress.Value = m.Duration > TimeSpan.Zero ? m.Position / m.Duration : 0;
        _time.Text = m.Duration > TimeSpan.Zero ? $"{NotchFormat.Position(m.Position)} / {NotchFormat.Position(m.Duration)}" : "";
    }
}

// ============================================================================ shortcuts

/// <summary>Search, capture, settings and the user's own actions: a glyph and a name that run something when clicked.</summary>
public sealed class ShortcutCardView : NotchCardView
{
    public ShortcutCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        var kind = NotchCatalog.Find(card.Kind)!;
        string label = kind.ShortName();
        string glyph = kind.Glyph;
        if (card.Kind == NotchCatalog.Action)
        {
            var action = owner.FindAction(card.Arg);
            label = action?.Name ?? "Ação removida";
            glyph = "";
        }
        // The name and what the card does are shown in the strip at the bottom of the panel when the pointer is over it.
        string summary = card.Kind switch
        {
            NotchCatalog.Launcher => "Abre a busca do Apparatus (apps, arquivos, snippets, ações e mais).",
            NotchCatalog.Capture => "Congela a tela para escolher uma área, anotar, copiar ou salvar.",
            NotchCatalog.Settings => "Abre as configurações do Apparatus.",
            _ => card.Kind == NotchCatalog.Action && owner.FindAction(card.Arg) is null
                ? "Esta ação não existe mais; troque-a em Configurações → Notch."
                : "Roda esta ação salva no Apparatus.",
        };
        string title = card.Kind switch
        {
            NotchCatalog.Launcher => "Busca",
            NotchCatalog.Capture => "Captura de tela",
            NotchCatalog.Settings => "Configurações",
            _ => label,
        };
        bool wide = card.Cols >= 2;
        var icon = Icon(glyph, wide ? 20 : 28);
        var name = Text(label, 11, opacity: 0.85);
        name.TextAlignment = TextAlignment.Center;
        name.TextWrapping = TextWrapping.NoWrap;

        UIElement content;
        if (wide)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(icon);
            name.FontSize = 13;
            name.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(name);
            content = row;
        }
        else
        {
            // A small card is just its icon: the hint says what it is.
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            content = icon;
        }
        var shell = Shell(content, new Thickness(4));
        Hint(shell, title, summary);
        shell.PointerEntered += (_, _) => shell.Background = Res("ControlFillColorSecondaryBrush");
        shell.PointerExited += (_, _) => shell.Background = Res("CardBackgroundFillColorDefaultBrush");
        shell.Tapped += (_, _) => Owner.RunShortcut(card);
        Element = shell;
    }
}

internal static class NotchKindNames
{
    /// <summary>The short name a shortcut card shows under its icon.</summary>
    public static string ShortName(this NotchCardKind kind) => kind.Id switch
    {
        NotchCatalog.Launcher => "Buscar",
        NotchCatalog.Capture => "Capturar",
        NotchCatalog.Settings => "Ajustes",
        _ => kind.Name,
    };
}
