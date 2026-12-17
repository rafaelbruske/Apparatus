using Apparatus.Core;
using Apparatus.Core.Notch;
using Apparatus.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Apparatus.App;

/// <summary>The "Notch" page of the settings window: switching it on, how it opens, and the pages and cards it shows.</summary>
public sealed partial class SettingsView
{
    private List<NotchPage> _shownNotchPages = new();   // what the list of cards on this page was drawn from

    /// <summary>The panel edits the same cards: the list follows them, or the next change made here would start from the old ones and undo that edit.</summary>
    private void OnSettingsChangedForNotch(object? sender, AppSettings settings) => DispatcherQueue.TryEnqueue(() =>
    {
        if (!NotchLayout.Same(NotchWorkingCopy(), _shownNotchPages)) BuildNotchCards();
        ShowNotchCity();
    });

    private void LoadNotch()
    {
        var s = _services.Settings.Current;
        NotchSwitch.IsOn = s.NotchEnabled;
        NotchDelayBox.Value = NotchOptions.OpenDelayMs(s);
        NotchZoneBox.Value = NotchOptions.ZoneWidthDip(s);
        Select(NotchScreensBox, NotchOptions.AllScreens(s) ? "all" : "primary");
        NotchAddBox.ItemsSource = NotchCatalog.Kinds.Select(k => k.Name).ToList();
        NotchAddBox.SelectedIndex = 0;
        BuildNotchCards();
        ShowNotchCity();
        ShowNotchTemperatures();
    }

    private void OnNotchToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _services.ApplySettings(s => s.NotchEnabled = NotchSwitch.IsOn);
    }

    private void OnNotchNumberChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading || double.IsNaN(args.NewValue)) return;
        int delay = (int)NotchDelayBox.Value, zone = (int)NotchZoneBox.Value;
        _services.ApplySettings(s =>
        {
            if (!double.IsNaN(NotchDelayBox.Value)) s.NotchOpenDelayMs = Math.Clamp(delay, NotchOptions.MinDelayMs, NotchOptions.MaxDelayMs);
            if (!double.IsNaN(NotchZoneBox.Value)) s.NotchZoneWidth = Math.Clamp(zone, NotchOptions.MinZoneWidth, NotchOptions.MaxZoneWidth);
        });
    }

    private void OnNotchScreensChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        string tag = TagOf(NotchScreensBox);
        if (tag.Length > 0) _services.ApplySettings(s => s.NotchScreens = tag);
    }

    private void OnNotchPreview(object sender, RoutedEventArgs e) => _services.NotchHost?.Preview();

    // ------------------------------------------------------------ the city of the weather card

    private void ShowNotchCity()
    {
        var place = _services.Settings.Current.NotchWeatherPlace;
        NotchCityCurrent.Text = place is null ? "Nenhuma cidade escolhida."
            : place.Region.Length == 0 ? $"Cidade: {place.Name}" : $"Cidade: {place.Name} ({place.Region})";
        NotchCityForgetButton.IsEnabled = place is not null;
    }

    private void OnNotchCityKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        OnNotchCitySearch(sender, e);
    }

    private async void OnNotchCitySearch(object sender, RoutedEventArgs e)
    {
        if (!NotchCitySearchButton.IsEnabled) return;
        NotchCitySearchButton.IsEnabled = false;
        NotchCityResults.Children.Clear();
        try
        {
            var found = await NotchWeatherWeb.Client.SearchAsync(NotchCityBox.Text);
            if (found.Count == 0) NotchCityResults.Children.Add(new TextBlock { Text = "Nenhuma cidade encontrada.", FontSize = 12, Opacity = 0.75 });
            foreach (var place in found)
            {
                var pick = new Button { Content = place.Label };
                pick.Click += (_, _) =>
                {
                    NotchCityResults.Children.Clear();
                    NotchCityBox.Text = "";
                    _services.ApplySettings(s => s.NotchWeatherPlace = place);
                    ShowNotchCity();
                };
                NotchCityResults.Children.Add(pick);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Notch: searching for a city failed: {ex.Message}");
            NotchCityResults.Children.Add(new TextBlock { Text = "Não foi possível buscar. Verifique a internet.", FontSize = 12, Opacity = 0.75 });
        }
        finally { NotchCitySearchButton.IsEnabled = true; }
    }

    private void OnNotchCityForget(object sender, RoutedEventArgs e)
    {
        NotchCityResults.Children.Clear();
        _services.ApplySettings(s => s.NotchWeatherPlace = null);
        ShowNotchCity();
    }

    // ------------------------------------------------------------ the cards

    /// <summary>A copy of the saved pages that is safe to edit and that every edit below is applied to before it is saved.</summary>
    private List<NotchPage> NotchWorkingCopy() => NotchLayout.Normalize(_services.Settings.Current.NotchPages).ToList();

    private void SaveNotchPages(List<NotchPage> pages, string? status = null)
    {
        _services.ApplySettings(s => s.NotchPages = pages);
        BuildNotchCards();
        NotchCardsStatus.Text = status ?? "";
    }

    private void BuildNotchCards()
    {
        NotchCardsHost.Children.Clear();
        var pages = _shownNotchPages = NotchWorkingCopy();
        var actions = _services.Actions.All.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var drives = DriveInfo.GetDrives().Select(d => d.Name.TrimEnd('\\')).ToList();

        for (int p = 0; p < pages.Count; p++)
        {
            int page = p;
            var header = new Grid { Margin = new Thickness(0, p == 0 ? 0 : 10, 0, 2) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(new TextBlock { Text = $"Página {p + 1}", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            if (pages.Count > 1)
            {
                var removePage = new Button { Content = "Remover a página", Padding = new Thickness(10, 3, 10, 3) };
                removePage.Click += (_, _) =>
                {
                    var copy = NotchWorkingCopy();
                    if (page < copy.Count) copy.RemoveAt(page);
                    SaveNotchPages(copy);
                };
                Grid.SetColumn(removePage, 1);
                header.Children.Add(removePage);
            }
            NotchCardsHost.Children.Add(header);

            if (pages[p].Cards.Count == 0)
                NotchCardsHost.Children.Add(new TextBlock { Text = "Nenhum cartão nesta página.", FontSize = 12, Opacity = 0.65 });

            for (int c = 0; c < pages[p].Cards.Count; c++)
                NotchCardsHost.Children.Add(BuildNotchRow(page, c, pages[p].Cards[c], pages[p].Cards.Count, actions, drives));
        }
    }

    private UIElement BuildNotchRow(int page, int index, NotchCard card, int count, IReadOnlyList<Apparatus.Core.Actions.ActionDefinition> actions, IReadOnlyList<string> drives)
    {
        var kind = NotchCatalog.Find(card.Kind)!;
        var row = new Grid { ColumnSpacing = 8, Padding = new Thickness(8, 4, 8, 4), CornerRadius = new CornerRadius(6) };
        row.Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["ControlFillColorDefaultBrush"];
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });

        var icon = new FontIcon { Glyph = kind.Glyph, FontSize = 16, Width = 24 };
        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(new TextBlock { Text = kind.Name });
        row.Children.Add(icon);
        Grid.SetColumn(title, 1);
        row.Children.Add(title);

        // What the kind needs to know.
        if (kind.Id == NotchCatalog.App)
        {
            var apps = _services.Apps.All;
            var box = new AutoSuggestBox { MinWidth = 260, PlaceholderText = "Nome do aplicativo", Text = card.Arg.Length == 0 ? "" : Apparatus.Core.Actions.AppSuggestions.NameOf(apps, card.Arg) ?? card.Arg };
            box.TextChanged += (_, e) =>
            {
                if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput) box.ItemsSource = Apparatus.Core.Actions.AppSuggestions.Find(_services.Apps.All, box.Text).ToList();
            };
            box.SuggestionChosen += (_, e) => box.Text = ((Apparatus.Core.Actions.AppChoice)e.SelectedItem).Name;
            box.QuerySubmitted += (_, e) =>
            {
                string typed = box.Text.Trim().Trim('"');
                string? target = e.ChosenSuggestion is Apparatus.Core.Actions.AppChoice choice ? choice.Target
                    : Apparatus.Core.Actions.AppSuggestions.Find(_services.Apps.All, typed, 1) is { Count: > 0 } found ? found[0].Target
                    : NotchApps.IsLocalFile(typed) ? typed : null;
                if (target is not null) EditNotchCard(page, index, c => c.Arg = target);
                else NotchCardsStatus.Text = "Não achei esse aplicativo.";
            };
            Grid.SetColumn(box, 2);
            row.Children.Add(box);
        }
        else if (kind.ArgLabel is not null)
        {
            var pick = new ComboBox { MinWidth = 170, PlaceholderText = kind.ArgLabel };
            if (kind.Id == NotchCatalog.Action)
            {
                pick.ItemsSource = actions.Select(a => a.Name).ToList();
                pick.SelectedIndex = actions.ToList().FindIndex(a => string.Equals(a.Uid, card.Arg, StringComparison.OrdinalIgnoreCase));
                pick.SelectionChanged += (_, _) => { if (!_loading && pick.SelectedIndex >= 0) EditNotchCard(page, index, c => c.Arg = actions[pick.SelectedIndex].Uid); };
            }
            else
            {
                string current = string.IsNullOrWhiteSpace(card.Arg) ? "C:" : card.Arg;
                var list = drives.ToList();
                if (!list.Contains(current, StringComparer.OrdinalIgnoreCase)) list.Insert(0, current);
                pick.ItemsSource = list;
                pick.SelectedItem = list.First(d => string.Equals(d, current, StringComparison.OrdinalIgnoreCase));
                pick.SelectionChanged += (_, _) => { if (!_loading && pick.SelectedItem is string d) EditNotchCard(page, index, c => c.Arg = d); };
            }
            Grid.SetColumn(pick, 2);
            row.Children.Add(pick);
        }

        if (kind.Sizes.Count > 1)
        {
            var sizes = new ComboBox { MinWidth = 90 };
            sizes.ItemsSource = kind.Sizes.Select(z => $"{z.Cols} × {z.Rows}").ToList();
            sizes.SelectedIndex = kind.Sizes.ToList().FindIndex(z => z.Cols == card.Cols && z.Rows == card.Rows);
            ToolTipService.SetToolTip(sizes, "Tamanho em colunas × linhas");
            sizes.SelectionChanged += (_, _) =>
            {
                if (_loading || sizes.SelectedIndex < 0) return;
                var pages = NotchWorkingCopy();
                if (NotchLayout.Resize(pages, page, index, kind.Sizes[sizes.SelectedIndex])) SaveNotchPages(pages);
                else SaveNotchPages(pages, "Esse tamanho não cabe na página. Mude os outros cartões ou use uma página nova.");
            };
            Grid.SetColumn(sizes, 3);
            row.Children.Add(sizes);
        }
        else
        {
            var fixedSize = new TextBlock { Text = $"{card.Cols} × {card.Rows}", Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, MinWidth = 90 };
            Grid.SetColumn(fixedSize, 3);
            row.Children.Add(fixedSize);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        buttons.Children.Add(NotchRowButton("", "Subir", index > 0, () => MoveNotchCard(page, index, index - 1)));
        buttons.Children.Add(NotchRowButton("", "Descer", index < count - 1, () => MoveNotchCard(page, index, index + 1)));
        buttons.Children.Add(NotchRowButton("", "Remover", true, () =>
        {
            var pages = NotchWorkingCopy();
            NotchLayout.Remove(pages, page, index);
            SaveNotchPages(pages);
        }));
        Grid.SetColumn(buttons, 4);
        row.Children.Add(buttons);
        return row;
    }

    private static Button NotchRowButton(string glyph, string tip, bool enabled, Action click)
    {
        var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 12 }, Width = 32, Height = 30, Padding = new Thickness(0), IsEnabled = enabled };
        ToolTipService.SetToolTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    private void EditNotchCard(int page, int index, Action<NotchCard> edit)
    {
        var pages = NotchWorkingCopy();
        if (page >= pages.Count || index >= pages[page].Cards.Count) return;
        edit(pages[page].Cards[index]);
        _shownNotchPages = pages;
        _services.ApplySettings(s => s.NotchPages = pages);   // the list on screen already shows this change: no rebuild, or the pick would close
    }

    private void MoveNotchCard(int page, int from, int to)
    {
        var pages = NotchWorkingCopy();
        NotchLayout.Move(pages, page, from, to);
        SaveNotchPages(pages);
    }

    private void OnNotchAddCard(object sender, RoutedEventArgs e) => AddNotchCard(NotchLayout.Add);

    private void OnNotchAddOnNewPage(object sender, RoutedEventArgs e) => AddNotchCard(NotchLayout.AddOnNewPage);

    private void AddNotchCard(Func<List<NotchPage>, NotchCard, bool> add)
    {
        if (NotchAddBox.SelectedIndex < 0) return;
        var kind = NotchCatalog.Kinds[NotchAddBox.SelectedIndex];
        string arg = kind.Id == NotchCatalog.Disk ? "C:" : "";
        var pages = NotchWorkingCopy();
        bool added = add(pages, NotchCatalog.NewCard(kind.Id, arg));
        SaveNotchPages(pages, added ? null : $"Não há mais espaço: o notch tem no máximo {NotchLayout.MaxPages} páginas.");
    }

    private void OnNotchRestore(object sender, RoutedEventArgs e) => SaveNotchPages(NotchLayout.CreateDefault(), "Os cartões voltaram ao padrão.");
}
