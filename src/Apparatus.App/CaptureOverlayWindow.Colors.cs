using Apparatus.Core;
using Apparatus.Core.Capture;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Apparatus.App;

/// <summary>
/// The eyedropper: a magnifier follows the mouse and a click takes the colour under it, either to draw with or to show its codes
/// in a card. The colour comes from the grabbed picture, without the darkening and the drawings.
/// </summary>
public sealed partial class CaptureOverlayWindow
{
    /// <summary>The magnifier shows 11 x 11 pixels of the screen, each as a square of 11.</summary>
    private const int LoupeRadius = 5, LoupeZoom = 11;

    private readonly Border _loupe = new();
    private readonly Image _loupeImage = new();
    private readonly TextBlock _loupeText = new()
    {
        Foreground = new SolidColorBrush(Colors.White), FontSize = 12, FontFamily = new FontFamily("Consolas"),
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    private readonly Border _colorCard = new();
    private readonly Rectangle _cardSwatch = new() { Width = 56, Height = 56, RadiusX = 6, RadiusY = 6, Stroke = new SolidColorBrush(Colors.Gray), StrokeThickness = 1 };
    private readonly TextBlock _cardTitle = new() { Foreground = new SolidColorBrush(Colors.White), FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly List<TextBlock> _cardValues = new();
    private Rgb _cardColor;

    private Rgb CustomColor =>
        Rgb.TryParse(_session.Services.Settings.Current.CaptureCustomColor, out var color) ? color : new Rgb(0xFF, 0x4F, 0xA3);

    /// <summary>Keeps the colour in the custom circle of the palette and draws with it.</summary>
    private void UseCustomColor(Rgb color)
    {
        _session.Services.ApplySettings(s => s.CaptureCustomColor = color.Hex);
        ApplyColor(color.Hex);
    }

    /// <summary>
    /// The user's own colour, next to the fixed ones. A click draws with it and opens a picker to change it; the colours taken from
    /// the screen for drawing are kept there too.
    /// </summary>
    private Button BuildCustomSwatch(Flyout palette)
    {
        var pencil = new FontIcon { Glyph = "\uE70F", FontSize = 13 };
        var swatch = new Button
        {
            Width = 30, Height = 30, Padding = new Thickness(0), CornerRadius = new CornerRadius(15), Content = pencil,
            BorderBrush = new SolidColorBrush(Colors.Gray), BorderThickness = new Thickness(1),
        };
        ToolTipService.SetToolTip(swatch, "Cor personalizada");
        void Show(Rgb color)
        {
            swatch.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, color.R, color.G, color.B));
            pencil.Foreground = new SolidColorBrush(color.IsLight ? Colors.Black : Colors.White);
        }

        var picker = new ColorPicker
        {
            IsAlphaEnabled = false, IsMoreButtonVisible = false, IsColorChannelTextInputVisible = false, IsHexInputVisible = true,
        };
        var done = new Button { Content = "Usar esta cor", HorizontalAlignment = HorizontalAlignment.Stretch };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(picker);
        panel.Children.Add(done);
        var editor = new Flyout { Content = panel };
        swatch.Flyout = editor;

        Rgb Chosen() => new(picker.Color.R, picker.Color.G, picker.Color.B);
        var opened = default(Rgb);
        // Read each time the palette opens: the colour may have changed in the other bar or on another monitor.
        palette.Opening += (_, _) => Show(CustomColor);
        swatch.Click += (_, _) => ApplyColor(CustomColor.Hex);
        editor.Opening += (_, _) =>
        {
            opened = CustomColor;
            picker.Color = Windows.UI.Color.FromArgb(0xFF, opened.R, opened.G, opened.B);
        };
        picker.ColorChanged += (_, _) => Show(Chosen());
        // Saved once, when the picker closes, not at every step of a drag over the colours.
        editor.Closed += (_, _) =>
        {
            if (Chosen() != opened) UseCustomColor(Chosen());
            FocusAfterToolbar();
        };
        done.Click += (_, _) =>
        {
            editor.Hide();
            palette.Hide();
        };
        return swatch;
    }

    private void BuildColorTools()
    {
        double side = (2 * LoupeRadius + 1) * LoupeZoom / _scale;   // one pixel of the magnifier is one pixel of the screen
        _loupeImage.Width = _loupeImage.Height = side;
        var middle = new Rectangle
        {
            Width = LoupeZoom / _scale + 2, Height = LoupeZoom / _scale + 2, Stroke = new SolidColorBrush(Colors.White), StrokeThickness = 1,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var view = new Grid { Width = side, Height = side };
        view.Children.Add(_loupeImage);
        view.Children.Add(middle);
        var content = new StackPanel { Spacing = 4 };
        content.Children.Add(view);
        content.Children.Add(_loupeText);
        StylePanel(_loupe, new Thickness(5));
        _loupe.Child = content;
        _loupe.IsHitTestVisible = false;
        _loupe.Visibility = Visibility.Collapsed;
        _chrome.Children.Add(_loupe);

        BuildColorCard();
        _chrome.Children.Add(_colorCard);
    }

    private static void StylePanel(Border panel, Thickness padding)
    {
        panel.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xF2, 0x2B, 0x2B, 0x2B));
        panel.BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x55, 0x55, 0x55));
        panel.BorderThickness = new Thickness(1);
        panel.CornerRadius = new CornerRadius(8);
        panel.Padding = padding;
    }

    private void BuildColorCard()
    {
        var card = new StackPanel { Spacing = 6 };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 0, 0, 4) };
        header.Children.Add(_cardSwatch);
        _cardTitle.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(_cardTitle);
        card.Children.Add(header);

        var codes = ColorCodes.All(default);
        for (int i = 0; i < codes.Count; i++)
        {
            int index = i;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new TextBlock
            {
                Text = codes[i].Name, Width = 44, FontSize = 12, Opacity = 0.75, Foreground = new SolidColorBrush(Colors.White),
                VerticalAlignment = VerticalAlignment.Center,
            });
            var value = new TextBlock
            {
                Width = 200, FontFamily = new FontFamily("Consolas"), FontSize = 13, Foreground = new SolidColorBrush(Colors.White),
                VerticalAlignment = VerticalAlignment.Center,
            };
            _cardValues.Add(value);
            row.Children.Add(value);
            var copy = PlainButton("", $"Copiar o código {codes[i].Name}", async (_, _) => await CopyColorCodeAsync(index));
            copy.Width = copy.Height = 30;
            row.Children.Add(copy);
            card.Children.Add(row);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };
        var use = new Button { Content = "Usar para desenhar" };
        use.Click += (_, _) =>
        {
            UseCustomColor(_cardColor);
            HideColorCard();
            FocusAfterToolbar();
        };
        var another = new Button { Content = "Pegar outra" };
        another.Click += (_, _) => StartColorPick(forDrawing: false);
        var close = new Button { Content = "Fechar" };
        close.Click += (_, _) =>
        {
            HideColorCard();
            FocusAfterToolbar();
        };
        buttons.Children.Add(use);
        buttons.Children.Add(another);
        buttons.Children.Add(close);
        card.Children.Add(buttons);

        StylePanel(_colorCard, new Thickness(14));
        _colorCard.RequestedTheme = ElementTheme.Dark;
        _colorCard.Child = card;
        _colorCard.Visibility = Visibility.Collapsed;
    }

    private void StartColorPick(bool forDrawing)
    {
        CommitText();
        HideColorCard();
        HideTip();
        _session.StartColorPick(this, forDrawing);
        ShowNotice("Clique num ponto da tela para pegar a cor. Esc cancela.", autoHide: false);
        _root.Focus(FocusState.Programmatic);
    }

    /// <summary>A colour is being picked, here or on another monitor: the frames get out of the way.</summary>
    public void ColorPickStarted()
    {
        Hover(null);
        UpdateItemFrames();
        _root.SetCursor(InputSystemCursorShape.Cross);
    }

    public void ColorPickEnded()
    {
        HideLoupe();
        HideNotice();
        UpdateItemFrames();
    }

    /// <summary>The colour asked for from this window. <paramref name="at"/> is where it was taken, when that was on this monitor.</summary>
    public void ColorPicked(Rgb color, bool forDrawing, Point? at)
    {
        if (forDrawing)
        {
            UseCustomColor(color);
            ShowNotice($"Cor {color.Hex} escolhida para os desenhos.", autoHide: true);
        }
        else
        {
            // Taken on another monitor: the card goes to the top corner of the area, away from the toolbar under it.
            ShowColorCard(color, at ?? new Point(_selection.X, _selection.Y));
        }
    }

    private (int X, int Y) PixelAt(Point p) => ((int)Math.Floor(p.X * _scale), (int)Math.Floor(p.Y * _scale));

    private void ShowLoupeAt(Point p)
    {
        _session.LoupeOn(this);
        var (x, y) = PixelAt(p);
        int side = (2 * LoupeRadius + 1) * LoupeZoom;
        _loupeImage.Source = BitmapOf(ScreenColor.Magnify(_pixels, _pixelWidth, _pixelHeight, x, y, LoupeRadius, LoupeZoom), side, side);
        _loupeText.Text = ScreenColor.At(_pixels, _pixelWidth, _pixelHeight, x, y).Hex;
        _loupe.Visibility = Visibility.Visible;
        PlaceNear(_loupe, p, 22);
    }

    public void HideLoupe() => _loupe.Visibility = Visibility.Collapsed;

    private void ShowColorCard(Rgb color, Point near)
    {
        _cardColor = color;
        _cardSwatch.Fill = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, color.R, color.G, color.B));
        _cardTitle.Text = color.Hex;
        var codes = ColorCodes.All(color);
        for (int i = 0; i < codes.Count; i++) _cardValues[i].Text = codes[i].Value;
        _colorCard.Visibility = Visibility.Visible;
        PlaceNear(_colorCard, near, 16);
        _root.SetCursor(InputSystemCursorShape.Arrow);
    }

    private void HideColorCard()
    {
        if (_colorCard.Visibility == Visibility.Collapsed) return;
        HideTip();
        _colorCard.Visibility = Visibility.Collapsed;
    }

    /// <summary>Below and to the right of the point; on the other side of it where the screen ends.</summary>
    private void PlaceNear(Border panel, Point p, double gap)
    {
        panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = panel.DesiredSize;
        double x = p.X + gap + size.Width <= _bounds.Width ? p.X + gap : p.X - gap - size.Width;
        double y = p.Y + gap + size.Height <= _bounds.Height ? p.Y + gap : p.Y - gap - size.Height;
        Canvas.SetLeft(panel, Math.Max(4, x));
        Canvas.SetTop(panel, Math.Max(4, y));
    }

    private async Task CopyColorCodeAsync(int index)
    {
        string value = ColorCodes.All(_cardColor)[index].Value;
        try
        {
            await ClipboardWriter.CopyTextAsync(value);
            ShowNotice($"{value} copiado.", autoHide: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("Copying a colour code failed", ex);
            ShowNotice("Não foi possível copiar: " + ex.Message, autoHide: true);
        }
        FocusAfterToolbar();
    }
}
