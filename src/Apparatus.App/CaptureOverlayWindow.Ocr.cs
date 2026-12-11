using Apparatus.Core.Capture;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Apparatus.App;

/// <summary>The bar of "copy the text of the picture": the language it is read in and the button that copies.</summary>
public sealed partial class CaptureOverlayWindow
{
    private StackPanel? _ocrBar;
    private ComboBox _ocrBox = null!;
    private bool _syncingOcrBox;

    private void ShowOcrBar()
    {
        SelectTool(AnnotationTool.None);
        _ocrBar ??= BuildOcrBar();
        FillOcrBox();
        ShowBar(_ocrBar);
    }

    private StackPanel BuildOcrBar()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        bar.Children.Add(PlainButton("", "Voltar às ferramentas", (_, _) => SelectTool(AnnotationTool.None)));
        bar.Children.Add(Separator());
        bar.Children.Add(BarLabel("Idioma da leitura"));

        _ocrBox = new ComboBox { Width = 270, Height = 36, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) };
        SetTip(_ocrBox, "Idiomas com o reconhecimento de texto instalado no Windows");
        _ocrBox.SelectionChanged += (_, _) =>
        {
            if (_syncingOcrBox || _ocrBox.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
            _session.Services.ApplySettings(s => s.CaptureOcrLanguage = tag);
            _root.Focus(FocusState.Programmatic);
        };
        bar.Children.Add(_ocrBox);

        var read = new Button { Content = "Copiar texto", Height = 36, VerticalAlignment = VerticalAlignment.Center };
        SetTip(read, "Copiar o texto da imagem (Ctrl+T)");
        read.Click += async (_, _) => await RunAsync(CopyTextAsync);
        bar.Children.Add(read);
        return bar;
    }

    /// <summary>Lists the installed languages again each time the bar opens, with the saved choice selected.</summary>
    private void FillOcrBox()
    {
        var options = CaptureOcr.Options();
        string chosen = OcrText.PickLanguage(_session.Services.Settings.Current.CaptureOcrLanguage, options.Select(o => o.Tag));
        _syncingOcrBox = true;
        _ocrBox.Items.Clear();
        _ocrBox.Items.Add(new ComboBoxItem { Content = "Automático (idiomas do Windows)", Tag = "" });
        foreach (var option in options) _ocrBox.Items.Add(new ComboBoxItem { Content = option.Name, Tag = option.Tag });
        _ocrBox.SelectedItem = _ocrBox.Items.OfType<ComboBoxItem>().First(i => (string)i.Tag == chosen);
        _syncingOcrBox = false;
    }

    private static TextBlock BarLabel(string text) => new()
    {
        Text = text, FontSize = 12, Foreground = new SolidColorBrush(Colors.White),
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 6, 0),
    };
}
