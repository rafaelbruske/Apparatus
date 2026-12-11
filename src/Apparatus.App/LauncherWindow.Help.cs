using Apparatus.Core.Extensions;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;

namespace Apparatus.App;

/// <summary>A help page of an extension ("netz help", "netz versao help"), shown where the results usually are.</summary>
public sealed partial class LauncherWindow
{
    private const double HelpMaxDip = 448;   // as tall as eight results; a longer page scrolls
    private const double HelpStepDip = 48;

    private ExtensionHelpPage? _help;   // the page on screen, if any
    private double _helpDip;

    private void ShowHelp(ExtensionHelpPage page)
    {
        if (_aiMode) return;
        HideRun();
        _help = page;
        Items.Clear();
        ResultsList.Visibility = Visibility.Collapsed;
        Divider.Visibility = Footer.Visibility = HelpScroll.Visibility = Visibility.Visible;

        HelpText.Blocks.Clear();
        HelpCode.Ranges.Clear();
        int position = 0;
        foreach (var block in page.Blocks) HelpText.Blocks.Add(Draw(block, HelpCode.Ranges, ref position));

        // Collapsed elements measure zero, so this comes after making it visible.
        HelpText.Measure(new Size(WidthDip, double.PositiveInfinity));
        _helpDip = Math.Min(HelpText.DesiredSize.Height, HelpMaxDip);
        HelpScroll.ChangeView(null, 0, null, disableAnimation: true);

        HintsText.Text = "↑ ↓ Rolar     Esc Voltar";
        ResizeToContent();
    }

    private void HideHelp()
    {
        _help = null;
        HelpScroll.Visibility = Visibility.Collapsed;
    }

    /// <summary>With a help page up, the arrows scroll it and Esc goes back to the extension's results. True when the key was used.</summary>
    private bool OnHelpKeyDown(VirtualKey key)
    {
        if (_help is null) return false;
        double screen = Math.Max(HelpStepDip, HelpScroll.ViewportHeight - HelpStepDip);
        switch (key)
        {
            case VirtualKey.Down: ScrollHelp(HelpStepDip); return true;
            case VirtualKey.Up: ScrollHelp(-HelpStepDip); return true;
            case VirtualKey.PageDown: ScrollHelp(screen); return true;
            case VirtualKey.PageUp: ScrollHelp(-screen); return true;
            case VirtualKey.Enter: return true;   // there is nothing to run
            case VirtualKey.Escape:
                SearchBox.Text = _help.Back;
                SearchBox.Select(SearchBox.Text.Length, 0);
                return true;
            default: return false;
        }
    }

    private void ScrollHelp(double by) => HelpScroll.ChangeView(null, HelpScroll.VerticalOffset + by, null);

    /// <summary>
    /// One block of the page. A Run cannot have a background, so the pieces of code are painted by a highlighter, which finds them
    /// by position: <paramref name="position"/> counts the characters of every Run drawn so far, plus one for each line break
    /// (the end of a paragraph does not count).
    /// </summary>
    private static Paragraph Draw(HelpBlock block, IList<TextRange> code, ref int position)
    {
        var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 8) };
        switch (block.Kind)
        {
            case HelpBlockKind.Title:
                paragraph.FontSize = 20;
                paragraph.FontWeight = FontWeights.SemiBold;
                break;
            case HelpBlockKind.Heading:
                paragraph.FontSize = 15;
                paragraph.FontWeight = FontWeights.SemiBold;
                paragraph.Margin = new Thickness(0, 8, 0, 6);
                break;
            case HelpBlockKind.Bullet:
                paragraph.Margin = new Thickness(16, 0, 0, 4);
                paragraph.TextIndent = -12;   // the lines after the first align with the text, not with the dot
                paragraph.Inlines.Add(new Run { Text = "•  " });
                position += 3;
                break;
            case HelpBlockKind.Code:
                paragraph.Margin = new Thickness(16, 0, 0, 8);
                break;
        }

        foreach (var span in block.Spans)
        {
            var lines = span.Text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    paragraph.Inlines.Add(new LineBreak());
                    position++;
                }
                var run = new Run { Text = lines[i] };
                if (span.Bold) run.FontWeight = FontWeights.SemiBold;
                if (span.Code)
                {
                    run.FontFamily = new FontFamily("Consolas");
                    if (lines[i].Length > 0) code.Add(new TextRange { StartIndex = position, Length = lines[i].Length });
                }
                paragraph.Inlines.Add(run);
                position += lines[i].Length;
            }
        }
        return paragraph;
    }
}
