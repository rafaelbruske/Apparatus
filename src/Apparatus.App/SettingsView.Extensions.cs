using Apparatus.Core;
using Apparatus.Core.Extensions;
using Apparatus.Native;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Apparatus.App;

/// <summary>Adding, sharing, deleting, importing and creating extensions. The list of installed ones is in the main file.</summary>
public sealed partial class SettingsView
{
    private Border BundledBadge(bool changed) => new()
    {
        Style = (Style)Page_extensions.Resources["ExtensionBadge"],
        Child = new TextBlock
        {
            Text = changed ? "Exemplo do Apparatus  ·  alterada" : "Exemplo do Apparatus",
            Style = (Style)Page_extensions.Resources["ExtensionBadgeText"],
        },
    };

    /// <summary>The card of an extension that ships with the app and is not in the user's folder: never added, or deleted.</summary>
    private Border NotAddedCard(ExtensionManifest bundled)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var text = new StackPanel { Spacing = 2 };
        text.Children.Add(new TextBlock { Text = bundled.Name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        text.Children.Add(BundledBadge(changed: false));
        text.Children.Add(new TextBlock { Text = bundled.Description, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75 });
        grid.Children.Add(text);

        var add = new Button { Content = "Adicionar", VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(add, $"Adicionar: {bundled.Name}");
        add.Click += async (_, _) => await AddBundledAsync(bundled, restore: false);
        Grid.SetColumn(add, 1);
        grid.Children.Add(add);
        return ExtensionCard(grid);
    }

    private async Task AddBundledAsync(ExtensionManifest bundled, bool restore)
    {
        if (restore && !await ConfirmExtensionsAsync($"Restaurar “{bundled.Name}”?",
                "Os arquivos dela voltam ao original. Alterações que você tenha feito neles são perdidas.", "Restaurar")) return;
        try
        {
            if (!restore) SwitchExtensionOff(bundled.Id);
            ExtensionFiles.Install(bundled, _services.Extensions.Folder);
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            ShowExtensions("Não foi possível adicionar a extensão", ex.Message, InfoBarSeverity.Error);
            return;
        }
        ReloadExtensions();
        ShowExtensions(restore ? $"“{bundled.Name}” restaurada" : $"“{bundled.Name}” adicionada",
            restore ? "" : "Ative-a na lista abaixo para usar.", InfoBarSeverity.Success);
    }

    // ------------------------------------------------------------- share

    private async Task CopyExtensionFileAsync(ExtensionManifest extension)
    {
        try
        {
            // The file stays there after the copy: whatever receives the paste reads it from this path.
            string path = Path.Combine(AppPaths.DataDirectory, "shared", extension.Id + ExtensionFiles.PackageExtension);
            ExtensionFiles.Export(extension, path);
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            package.SetStorageItems(new[] { await StorageFile.GetFileFromPathAsync(path) });
            await ClipboardWriter.CopyAsync(package);
            ShowExtensions($"Arquivo {Path.GetFileName(path)} copiado",
                "Cole (Ctrl+V) numa pasta, num e-mail ou numa conversa. Ele leva tudo o que está na pasta da extensão: confira se não há senhas lá.",
                InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            AppLog.Error("Sharing an extension failed", ex);
            ShowExtensions("Não foi possível copiar o arquivo", ex.Message, InfoBarSeverity.Error);
        }
    }

    // ------------------------------------------------------------- delete

    private async Task DeleteExtensionAsync(ExtensionManifest extension, bool included)
    {
        string message = "A extensão é desativada e a pasta dela, com tudo o que há dentro, vai para a Lixeira."
                         + (included ? " Como ela é um exemplo do Apparatus, você pode adicioná-la de novo depois." : "");
        if (!await ConfirmExtensionsAsync($"Excluir “{extension.Name}”?", message, "Excluir")) return;
        try
        {
            // Switching it off also ends its process, which holds the folder open for a moment more.
            SwitchExtensionOff(extension.Id);
            _services.Extensions.Stop(extension.Id);
            bool gone = false;
            for (int attempt = 0; attempt < 5 && !gone; attempt++)
            {
                if (attempt > 0) await Task.Delay(300);
                gone = RecycleBin.TrySend(extension.Folder, _hwnd);
            }
            ReloadExtensions();
            if (gone) ShowExtensions($"“{extension.Name}” excluída", "A pasta dela está na Lixeira.", InfoBarSeverity.Success);
            else ShowExtensions("Não foi possível excluir a extensão",
                "Algum programa pode estar usando a pasta dela. Feche-o e tente de novo.", InfoBarSeverity.Error);
        }
        catch (Exception ex)
        {
            AppLog.Error("Deleting an extension failed", ex);
            ShowExtensions("Não foi possível excluir a extensão", ex.Message, InfoBarSeverity.Error);
        }
    }

    // ------------------------------------------------------------- import

    private async void OnImportExtensions(object sender, RoutedEventArgs e)
    {
        var bundles = new List<ExtensionBundle>();
        try
        {
            var picker = new FileOpenPicker();
            InitializeWithWindow.Initialize(picker, _hwnd);
            picker.FileTypeFilter.Add(ExtensionFiles.PackageExtension);
            var files = await picker.PickMultipleFilesAsync();
            if (files.Count == 0) return;

            var problems = new List<string>();
            foreach (var file in files)
            {
                try { bundles.Add(ExtensionFiles.Open(file.Path)); }
                catch (Exception ex) when (IsFileProblem(ex)) { problems.Add($"{file.Name}: {ex.Message}"); }
            }

            // The same extension in two of the files: the last one wins.
            var incoming = bundles.SelectMany(b => b.Extensions).GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()).ToList();
            var existing = ExtensionFiles.Find(_services.Extensions.Folder).Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var replaced = incoming.Where(m => existing.Contains(m.Id)).Select(m => $"“{m.Name}”").ToList();
            if (replaced.Count > 0 && !await ConfirmExtensionsAsync("Substituir extensões?",
                    $"Você já tem {string.Join(", ", replaced)}. Os arquivos serão substituídos pelos que você escolheu, e a extensão fica desativada até você ativá-la de novo.",
                    "Substituir")) return;

            var imported = new List<string>();
            foreach (var extension in incoming)
            {
                try
                {
                    // What arrives in a file never runs on its own, even under the id of one that was switched on.
                    SwitchExtensionOff(extension.Id);
                    ExtensionFiles.Install(extension, _services.Extensions.Folder);
                    imported.Add(extension.Name);
                }
                catch (Exception ex) when (IsFileProblem(ex)) { problems.Add($"{extension.Name}: {ex.Message}"); }
            }
            ReloadExtensions();

            var lines = new List<string>();
            if (imported.Count > 0) lines.Add($"{string.Join(", ", imported)}. Chegam desativadas: ative na lista abaixo as que for usar.");
            lines.AddRange(problems);
            ShowExtensions(
                imported.Count == 0 ? "Nada foi importado" : imported.Count == 1 ? "1 extensão importada" : $"{imported.Count} extensões importadas",
                string.Join("\n", lines),
                imported.Count == 0 ? InfoBarSeverity.Error : problems.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            AppLog.Error("Importing extensions failed", ex);
            ShowExtensions("Não foi possível importar", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            foreach (var bundle in bundles) bundle.Dispose();
        }
    }

    // ------------------------------------------------------------- create

    private async void OnCreateExtension(object sender, RoutedEventArgs e)
    {
        var intro = new TextBlock
        {
            Text = "O Apparatus cria um exemplo em PowerShell que já funciona, com comentários explicando o que mudar.",
            TextWrapping = TextWrapping.Wrap,
        };
        var name = new TextBox { Header = "Nome da extensão", PlaceholderText = "Conversor de texto" };
        var keyword = new TextBox { Header = "Palavra que a chama no launcher", PlaceholderText = "texto", MaxLength = 16 };
        var problem = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Visibility = Visibility.Collapsed,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
        };
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = "Criar extensão",
            Content = new StackPanel { Spacing = 12, Children = { intro, name, keyword, problem } },
            PrimaryButtonText = "Criar",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
        };
        ExtensionManifest? created = null;
        dialog.PrimaryButtonClick += (_, args) =>
        {
            try { created = ExtensionFiles.Create(_services.Extensions.Folder, name.Text, keyword.Text); }
            catch (Exception ex) when (IsFileProblem(ex))
            {
                problem.Text = ex.Message;
                problem.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || created is null) return;

        SwitchExtensionOff(created.Id);
        ReloadExtensions();
        ShellLauncher.Open(created.Folder);
        ShowExtensions($"“{created.Name}” criada",
            $"A pasta dela foi aberta: edite o main.ps1 para mudar o que ela faz. Para testar, ative-a na lista abaixo e digite “{created.Keyword}” no launcher.",
            InfoBarSeverity.Success);
    }

    // ------------------------------------------------------------- helpers

    private Border ExtensionCard(UIElement content) => new() { Style = (Style)Page_extensions.Resources["ExtensionCard"], Child = content };

    private void SwitchExtensionOff(string id) => _services.ApplySettings(s =>
    {
        s.EnabledExtensions.RemoveAll(x => x.Equals(id, StringComparison.OrdinalIgnoreCase));
        s.GlobalExtensions.RemoveAll(x => x.Equals(id, StringComparison.OrdinalIgnoreCase));
    });

    private void ReloadExtensions()
    {
        _services.Extensions.Reload();
        RebuildExtensions();
    }

    private void ShowExtensions(string title, string message, InfoBarSeverity severity)
    {
        ExtensionsInfo.Title = title;
        ExtensionsInfo.Message = message;
        ExtensionsInfo.Severity = severity;
        ExtensionsInfo.IsOpen = true;
        // It sits at the top of the page, and the button pressed may be far below it.
        ExtensionsInfo.UpdateLayout();
        ExtensionsInfo.StartBringIntoView();
    }

    private async Task<bool> ConfirmExtensionsAsync(string title, string message, string confirm)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = confirm,
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private static bool IsFileProblem(Exception ex) => ex is IOException or UnauthorizedAccessException or ExtensionManifestException;
}
