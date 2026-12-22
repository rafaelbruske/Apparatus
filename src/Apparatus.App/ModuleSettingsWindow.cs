using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Apparatus.App;

/// <summary>One page of the settings in a window of its own, without the side bar: used by the first setup for the module just switched on.</summary>
public sealed class ModuleSettingsWindow : Window
{
    public ModuleSettingsWindow(AppServices services, string page)
    {
        Page = page;
        Title = "Configurações do módulo — Apparatus";
        SystemBackdrop = new MicaBackdrop();

        var titleBar = new Grid { Height = DialogWindows.TitleBarHeight, Padding = new Thickness(14, 0, 0, 0) };
        titleBar.Children.Add(new TextBlock { Text = "Apparatus", FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(titleBar);
        Content = root;
        nint hwnd = DialogWindows.Prepare(this, titleBar, 880, 760);

        var view = new SettingsView(services, hwnd);
        view.ShowPage(page);
        Grid.SetRow(view, 1);
        root.Children.Add(view);
        Closed += (_, _) =>
        {
            root.Children.Remove(view);
            view.Close();
        };
    }

    /// <summary>The settings page on show (see <see cref="SettingsView.PageIds"/>).</summary>
    public string Page { get; }
}
