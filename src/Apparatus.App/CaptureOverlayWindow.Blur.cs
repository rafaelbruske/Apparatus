using System.Runtime.InteropServices.WindowsRuntime;
using Apparatus.Core.Capture;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Apparatus.App;

/// <summary>The blur tool, for passwords and other things that must not appear in the picture, and its bar.</summary>
public sealed partial class CaptureOverlayWindow
{
    /// <summary>How an area was blurred, so it can be made again where it is moved to.</summary>
    private sealed record BlurLook(int Strength, bool Protect);

    private StackPanel _blurBar = null!;
    private Slider _blurSlider = null!;
    private CheckBox _blurProtectBox = null!;
    private TextBlock _blurValue = null!;
    private int _blurStrength;
    private bool _blurProtect;
    private RectD _blurArea;   // of the one being drawn

    private BlurLook CurrentBlur => new(_blurStrength, _blurProtect);

    private StackPanel BuildBlurBar()
    {
        var settings = _session.Services.Settings.Current;
        _blurStrength = Redaction.ClampStrength(settings.CaptureBlurStrength);
        _blurProtect = settings.CaptureBlurProtect;

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        bar.Children.Add(PlainButton("", "Voltar às ferramentas", (_, _) => SelectTool(AnnotationTool.None)));
        bar.Children.Add(PlainButton("", "Desfazer (Ctrl+Z)", (_, _) => Undo()));
        bar.Children.Add(Separator());
        bar.Children.Add(BarLabel("Intensidade"));

        _blurSlider = new Slider
        {
            Minimum = Redaction.MinStrength, Maximum = Redaction.MaxStrength, StepFrequency = 1, Value = _blurStrength, Width = 140,
            VerticalAlignment = VerticalAlignment.Center, IsThumbToolTipEnabled = false,
        };
        _blurSlider.ValueChanged += (_, e) =>
        {
            _blurStrength = Redaction.ClampStrength((int)Math.Round(e.NewValue));
            OnBlurChoice();
        };
        bar.Children.Add(_blurSlider);

        _blurValue = BarLabel("");
        _blurValue.Width = 38;
        bar.Children.Add(_blurValue);
        bar.Children.Add(Separator());

        _blurProtectBox = new CheckBox { Content = "Proteger senha", IsChecked = _blurProtect, MinWidth = 0, Margin = new Thickness(2, 0, 8, 0) };
        SetTip(_blurProtectBox, "Cobre a área com um padrão que não leva nada do que está embaixo: não há como recuperar");
        _blurProtectBox.Click += (_, _) =>
        {
            _blurProtect = _blurProtectBox.IsChecked == true;
            OnBlurChoice();
            RememberBlur();
        };
        bar.Children.Add(_blurProtectBox);

        ShowBlurValue();
        return bar;
    }

    private void ShowBlurValue()
    {
        _blurSlider.IsEnabled = !_blurProtect;   // the protected cover has no strength: it is always total
        _blurValue.Text = _blurProtect ? "total" : $"{_blurStrength} %";
    }

    /// <summary>A change in the bar also applies to the blurred area that is selected, so its effect is seen at once.</summary>
    private void OnBlurChoice()
    {
        ShowBlurValue();
        if (_board.Selected is not { } item || DrawnOf(item) is not { Blur: not null } drawn) return;
        drawn.Blur = CurrentBlur;
        Place(item);
    }

    private void RememberBlur()
    {
        var saved = _session.Services.Settings.Current;
        if (saved.CaptureBlurStrength == _blurStrength && saved.CaptureBlurProtect == _blurProtect) return;
        _session.Services.ApplySettings(s =>
        {
            s.CaptureBlurStrength = _blurStrength;
            s.CaptureBlurProtect = _blurProtect;
        });
    }

    /// <summary>Fills the picture element with the blurred (or covered) version of what is under <paramref name="bounds"/>.</summary>
    private void PaintBlur(Image image, RectD bounds, BlurLook look)
    {
        var area = PixelRect.Covering(bounds, _scale, _pixelWidth, _pixelHeight);
        if (area.IsEmpty)
        {
            image.Source = null;
            image.Width = image.Height = 0;
            return;
        }

        var pixels = look.Protect
            ? Redaction.Conceal(_pixels, _pixelWidth, area, Redaction.ConcealBlockSize(_scale))
            : Redaction.Blur(_pixels, _pixelWidth, area, Redaction.CellSize(look.Strength, _scale));
        image.Source = BitmapOf(pixels, area.Width, area.Height);
        var at = area.ToDips(_scale);
        Canvas.SetLeft(image, at.X);
        Canvas.SetTop(image, at.Y);
        image.Width = at.Width;
        image.Height = at.Height;
    }

    private static WriteableBitmap BitmapOf(byte[] bgra, int width, int height)
    {
        var bitmap = new WriteableBitmap(width, height);
        using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(bgra, 0, bgra.Length);
        return bitmap;
    }

    /// <summary>
    /// The grabbed picture with everything that was blurred painted flat: what the text is read from, so that "copy the text"
    /// never hands out what the user hid.
    /// </summary>
    private byte[] PictureWithoutHidden()
    {
        var hidden = _board.Items.Where(i => DrawnOf(i).Blur is not null).ToList();
        if (hidden.Count == 0) return _pixels;

        var picture = (byte[])_pixels.Clone();
        foreach (var item in hidden) Redaction.Erase(picture, _pixelWidth, PixelRect.Covering(item.Bounds, _scale, _pixelWidth, _pixelHeight));
        return picture;
    }
}
