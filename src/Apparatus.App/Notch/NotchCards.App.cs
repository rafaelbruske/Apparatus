using Apparatus.Core.Actions;
using Apparatus.Core.Notch;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Apparatus.App;

/// <summary>An application chosen by the user: its icon (and its name, on the wide card), and a click opens it.</summary>
public sealed class AppCardView : NotchCardView
{
    private readonly Image _image;
    private readonly FontIcon _glyph;

    public AppCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        string target = card.Arg.Trim();
        var apps = owner.Services.Apps.All;
        string label = target.Length == 0 ? "Escolher aplicativo" : AppSuggestions.NameOf(apps, target) ?? NotchApps.NameOfFile(target);

        bool wide = card.Cols >= 2;
        // The icon is the whole point of the card: it takes most of the small one (84 px) and a good part of the height of the wide one.
        double size = wide ? 36 : 52;
        _glyph = Icon("\uE71D", size - 4);
        _image = new Image { Width = size, Height = size, Visibility = Visibility.Collapsed };
        var picture = new Grid { Width = size, Height = size };
        picture.Children.Add(_glyph);
        picture.Children.Add(_image);
        _glyph.HorizontalAlignment = HorizontalAlignment.Center;
        _glyph.VerticalAlignment = VerticalAlignment.Center;

        UIElement content = picture;
        if (wide)
        {
            var name = Text(label, 13);
            name.VerticalAlignment = VerticalAlignment.Center;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(picture);
            row.Children.Add(name);
            content = row;
        }
        else
        {
            picture.HorizontalAlignment = HorizontalAlignment.Center;
            picture.VerticalAlignment = VerticalAlignment.Center;
        }

        var shell = Shell(content, new Thickness(4));
        Hint(shell, label, target.Length == 0
            ? "Nenhum aplicativo escolhido. Escolha pelo lápis (editar o painel) ou em Configurações → Notch."
            : $"Abre {label}.");
        shell.PointerEntered += (_, _) => shell.Background = Res("ControlFillColorSecondaryBrush");
        shell.PointerExited += (_, _) => shell.Background = Res("CardBackgroundFillColorDefaultBrush");
        shell.Tapped += (_, _) => Owner.RunApp(card);
        Element = shell;
        if (target.Length > 0) _ = ShowIconAsync(apps, target, size);
    }

    private async Task ShowIconAsync(IReadOnlyList<Apparatus.Core.Search.Providers.AppEntry> apps, string target, double size)
    {
        try
        {
            string? key = await Task.Run(() => StepIcons.KeyFor(apps, target, File.Exists, new[] { Environment.SystemDirectory }));
            if (key is null || await Owner.Icons.GetAsync(key, size) is not { } image) return;
            _image.Source = image;
            _image.Visibility = Visibility.Visible;
            _glyph.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            Apparatus.Core.AppLog.Warn($"Notch: the icon of an application failed: {ex.Message}");
        }
    }
}

/// <summary>Small rules about the applications a card can open.</summary>
public static class NotchApps
{
    /// <summary>What to call a target that is not one of the installed applications: the file name, without the folder and the extension.</summary>
    public static string NameOfFile(string target)
    {
        string name = Path.GetFileNameWithoutExtension(target.Trim().Trim('"'));
        return name.Length > 0 ? name : target;
    }

    /// <summary>A file on a local drive ("C:\…"). Looking for any other kind of path (a share) can wait for the network.</summary>
    public static bool IsLocalFile(string? path) =>
        path is { Length: > 3 } && char.IsAsciiLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/') && File.Exists(path);
}
