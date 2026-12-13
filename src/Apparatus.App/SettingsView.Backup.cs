using Apparatus.Core;
using Apparatus.Core.Backup;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Apparatus.App;

/// <summary>The backup and sync-folder card of the settings window.</summary>
public sealed partial class SettingsView
{
    private bool _syncHooked;

    private void LoadBackup()
    {
        RefreshSyncCard();
        if (_syncHooked) return;
        _syncHooked = true;
        _services.Sync.StatusChanged += OnSyncStatusChanged;
        Closed += (_, _) => _services.Sync.StatusChanged -= OnSyncStatusChanged;
    }

    private void OnSyncStatusChanged() => DispatcherQueue.TryEnqueue(RefreshSyncCard);

    private async void RefreshSyncCard()
    {
        string? folder = _services.Sync.Folder;
        SyncFolderText.Text = folder ?? "Desligada.";
        SyncOffButton.IsEnabled = folder is not null;
        SyncNowButton.IsEnabled = folder is not null;
        SyncStatusText.Text = _services.Sync.Status;
        try
        {
            // Opening an encrypted file derives a key, which is slow on purpose: not on the UI thread.
            var file = await Task.Run(_services.Sync.PeekFolderFile);
            ShowFolderFile(folder, file);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Reading the sync folder failed: {ex.Message}");
        }
    }

    private void ShowFolderFile(string? folder, FolderFile file)
    {
        bool on = _services.Sync.EncryptionEnabled;
        bool locked = file.State is FolderFileState.NeedsPassword or FolderFileState.WrongPassword;
        SyncImportButton.IsEnabled = folder is not null && file.State == FolderFileState.Readable;
        SyncPasswordButton.Content = locked ? "Digitar senha…" : on ? "Trocar senha…" : "Definir senha…";
        SyncPasswordOffButton.IsEnabled = on;
        SyncCryptoText.Text = file.State switch
        {
            FolderFileState.NeedsPassword => "O arquivo da pasta é criptografado. Digite a senha para importar e voltar a gravar.",
            FolderFileState.WrongPassword => "A senha deste computador não abre o arquivo da pasta (talvez tenha sido trocada em outro). Digite a senha atual.",
            FolderFileState.Unreadable => $"O arquivo que está na pasta não pôde ser lido: {file.Problem}",
            FolderFileState.Readable when on && !file.Encrypted =>
                $"Atenção: o arquivo que está na pasta (de {file.Manifest!.Machine}) NÃO está criptografado. Ele passa a ser na próxima gravação deste computador.",
            _ => on
                ? "Ligada: o arquivo da pasta é gravado criptografado. O backup que você exporta à mão não é."
                : "Desligada: o arquivo da pasta pode ser lido por quem tiver acesso a ela ou à conta de nuvem.",
        };
    }

    private void ShowBackup(string title, string message, InfoBarSeverity severity)
    {
        BackupInfo.Severity = severity;
        BackupInfo.Title = title;
        BackupInfo.Message = message;
        BackupInfo.IsOpen = true;
    }

    // ------------------------------------------------------------- export

    private async void OnExportBackup(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileSavePicker { SuggestedFileName = $"apparatus-{DateTime.Now:yyyy-MM-dd}" };
            InitializeWithWindow.Initialize(picker, _hwnd);
            picker.FileTypeChoices.Add("Backup do Apparatus", new List<string> { BackupBundle.Extension });
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;

            using (var stream = File.Create(file.Path)) _services.Backup.Export(stream);
            ShowBackup("Backup gravado", file.Path, InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowBackup("Não foi possível gravar o backup", ex.Message, InfoBarSeverity.Error);
        }
    }

    // ------------------------------------------------------------- import

    private async void OnImportBackup(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            InitializeWithWindow.Initialize(picker, _hwnd);
            picker.FileTypeFilter.Add(BackupBundle.Extension);
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;

            byte[] data = await File.ReadAllBytesAsync(file.Path);
            if (BackupCipher.IsEncrypted(data))
            {
                if (await DecryptWithPasswordAsync(data) is not { } plain) return;
                data = plain;
            }
            BackupContent content;
            using (var stream = new MemoryStream(data)) content = BackupBundle.Read(stream);
            await ConfirmAndImportAsync(content, afterImport: null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BackupFormatException)
        {
            ShowBackup("Não foi possível ler o backup", ex.Message, InfoBarSeverity.Error);
        }
    }

    /// <summary>Asks for the password of an encrypted file chosen by hand (a copy of the sync file, for instance). Null: cancelled.</summary>
    private async Task<byte[]?> DecryptWithPasswordAsync(byte[] data)
    {
        byte[]? plain = null;
        var password = new PasswordBox { Header = "Senha do arquivo" };
        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        var body = new StackPanel { Spacing = 8, Children = { password, problem } };
        var dialog = new ContentDialog
        {
            Title = "Este backup é criptografado",
            Content = body,
            PrimaryButtonText = "Abrir",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                string typed = password.Password;
                if (typed.Length == 0) { problem.Text = "Digite a senha."; args.Cancel = true; return; }
                problem.Text = "Abrindo…";
                plain = await Task.Run(() => new BackupCipher(typed).Decrypt(data));
            }
            catch (Exception ex) when (ex is BackupPasswordException or BackupFormatException)
            {
                problem.Text = ex.Message;
                args.Cancel = true;
            }
            finally { deferral.Complete(); }
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? plain : null;
    }

    /// <summary>Shows what the file holds, lets the user pick the parts, and applies them.</summary>
    private async Task ConfirmAndImportAsync(BackupContent content, Func<BackupParts, BackupImportResult?>? afterImport, string? warning = null)
    {
        var m = content.Manifest;
        var settings = new CheckBox { Content = "Configurações (aparência, buscas na web, menu Iniciar…)", IsChecked = content.SettingsJson is not null, IsEnabled = content.SettingsJson is not null };
        var snippets = new CheckBox { Content = $"Snippets ({m.Snippets})", IsChecked = content.SnippetsJson is not null, IsEnabled = content.SnippetsJson is not null };
        var actions = new CheckBox { Content = $"Ações e macros ({m.Actions})", IsChecked = content.ActionsJson is not null, IsEnabled = content.ActionsJson is not null };
        var start = new CheckBox { Content = $"Menu Iniciar — substitui os fixados atuais ({m.PinnedItems})", IsChecked = content.StartJson is not null, IsEnabled = content.StartJson is not null };

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock { Text = $"Feito em {m.Machine}, {m.CreatedUtc.ToLocalTime():dd/MM/yyyy HH:mm}.", Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
        if (warning is not null) body.Children.Add(new InfoBar { IsOpen = true, IsClosable = false, Severity = InfoBarSeverity.Warning, Message = warning });
        body.Children.Add(settings);
        body.Children.Add(snippets);
        body.Children.Add(actions);
        body.Children.Add(start);
        body.Children.Add(new TextBlock
        {
            Text = "Snippets e ações que já existem aqui (o mesmo item, ou um com o mesmo nome) são atualizados; os demais são mantidos. Ações podem executar programas e scripts: importe apenas backups seus ou de fonte confiável.",
            FontSize = 12, Opacity = 0.65, TextWrapping = TextWrapping.Wrap,
        });

        var dialog = new ContentDialog
        {
            Title = "Importar backup",
            Content = body,
            PrimaryButtonText = "Importar",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        var parts = BackupParts.None;
        if (settings.IsChecked == true) parts |= BackupParts.Settings;
        if (snippets.IsChecked == true) parts |= BackupParts.Snippets;
        if (actions.IsChecked == true) parts |= BackupParts.Actions;
        if (start.IsChecked == true) parts |= BackupParts.StartLayout;
        if (parts == BackupParts.None) return;

        var result = afterImport is not null ? afterImport(parts) : _services.Backup.Import(content, parts);
        if (result is null)
        {
            ShowBackup("Nada importado", "O arquivo não está mais disponível.", InfoBarSeverity.Warning);
            return;
        }
        ReportImport(result);
        LoadFromSettings();
    }

    private void ReportImport(BackupImportResult r)
    {
        var parts = new List<string>();
        if (r.SettingsApplied) parts.Add("configurações aplicadas");
        if (r.Snippets is { } s) parts.Add($"snippets: {s.Imported} novo(s), {s.Updated} atualizado(s)");
        if (r.Actions is { } a) parts.Add($"ações: {a.Imported} nova(s), {a.Updated} atualizada(s)");
        if (r.PinnedItems > 0) parts.Add($"{r.PinnedItems} item(ns) fixado(s) no Iniciar");

        var skipped = (r.Snippets?.Skipped.Count ?? 0) + (r.Actions?.Skipped.Count ?? 0);
        string message = parts.Count == 0 ? "Nada foi alterado." : string.Join("; ", parts) + ".";
        if (skipped > 0) message += $" {skipped} item(ns) ignorado(s) por conflito ou erro.";
        foreach (var p in r.Problems) message += " " + p;

        ShowBackup(r.Problems.Count > 0 ? "Importação parcial" : "Backup importado", message,
            r.Problems.Count > 0 || skipped > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
    }

    // ---------------------------------------------------------- sync folder

    private async void OnChooseSyncFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FolderPicker();
            InitializeWithWindow.Initialize(picker, _hwnd);
            picker.FileTypeFilter.Add("*");
            var folder = await picker.PickSingleFolderAsync();
            if (folder is null) return;

            // Asked before anything is written: a cloud service may keep old versions of a clear-text file.
            string? password = null;
            if (!_services.Sync.EncryptionEnabled && !File.Exists(Path.Combine(folder.Path, SyncPolicy.FileName)))
            {
                var ask = new ContentDialog
                {
                    Title = "Proteger o arquivo com uma senha?",
                    Content = new TextBlock
                    {
                        Text = "Com senha, o arquivo da pasta é criptografado: quem tiver acesso à pasta ou à conta de nuvem não lê seus snippets e ações. Você digita a mesma senha nos outros computadores.",
                        TextWrapping = TextWrapping.Wrap,
                    },
                    PrimaryButtonText = "Definir senha…",
                    SecondaryButtonText = "Sem criptografia",
                    CloseButtonText = "Cancelar",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = Content.XamlRoot,
                };
                var choice = await ask.ShowAsync();
                if (choice == ContentDialogResult.None) return;
                if (choice == ContentDialogResult.Primary)
                {
                    password = await AskNewPasswordAsync(confirm: true, apply: null);
                    if (password is null) return;
                }
            }

            if (password is not null)
            {
                // The password is saved with no folder set: if saving fails, nothing is ever written in clear text.
                _services.ApplySettings(s => s.SyncFolder = "");
                _services.Sync.SetPassword(password);
            }
            _services.ApplySettings(s => s.SyncFolder = folder.Path);
            var file = await Task.Run(_services.Sync.PeekFolderFile);
            if (file.State is FolderFileState.NeedsPassword or FolderFileState.WrongPassword)
                ShowBackup("A pasta tem um backup criptografado", "Use “Digitar senha…” com a senha definida no outro computador.", InfoBarSeverity.Informational);
            else if (await Task.Run(_services.Sync.HasUnseenChanges))
                ShowBackup("A pasta já tem um backup de outro computador", "Use “Importar da pasta…” para trazê-lo; depois o Apparatus passa a gravar por cima.", InfoBarSeverity.Informational);
            else
                await Task.Run(() => _services.Sync.WriteNow(requested: true));
            RefreshSyncCard();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowBackup("Não foi possível usar a pasta", ex.Message, InfoBarSeverity.Error);
        }
    }

    private void OnSyncOff(object sender, RoutedEventArgs e)
    {
        _services.ApplySettings(s => s.SyncFolder = "");
        RefreshSyncCard();
    }

    private async void OnSyncNow(object sender, RoutedEventArgs e)
    {
        var result = await Task.Run(() => _services.Sync.WriteNow(requested: true));
        if (result?.Decision == SyncDecision.HoldBackSkipped && await ConfirmReplaceSkippedAsync())
            await Task.Run(() => _services.Sync.WriteNow(requested: true, replaceSkipped: true));
        RefreshSyncCard();
    }

    private async Task<bool> ConfirmReplaceSkippedAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "Substituir o arquivo da pasta?",
            Content = new TextBlock
            {
                Text = "Você alterou aqui algo que não importou da pasta. Gravar agora substitui essa parte no arquivo pela deste computador; o outro computador continua com a dele.",
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = "Substituir",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private async void OnSyncImport(object sender, RoutedEventArgs e)
    {
        try
        {
            var file = await Task.Run(_services.Sync.PeekFolderFile);
            if (file.Content is not { } content) { RefreshSyncCard(); return; }
            string? warning = _services.Sync.EncryptionEnabled && !file.Encrypted
                ? "Este arquivo não está criptografado, embora a criptografia esteja ligada aqui: ele pode ter sido gravado ou alterado sem a sua senha."
                : null;
            await ConfirmAndImportAsync(content, parts => _services.Sync.ImportFromFolder(parts), warning);
            RefreshSyncCard();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BackupFormatException)
        {
            ShowBackup("Não foi possível ler o arquivo da pasta", ex.Message, InfoBarSeverity.Error);
        }
    }

    // ----------------------------------------------------------- encryption

    private async void OnSyncPassword(object sender, RoutedEventArgs e)
    {
        try
        {
            var file = await Task.Run(_services.Sync.PeekFolderFile);
            bool locked = file.State is FolderFileState.NeedsPassword or FolderFileState.WrongPassword;
            SyncPasswordResult? result = null;
            // A password that already exists is typed once; a new one twice.
            await AskNewPasswordAsync(confirm: !locked, apply: async typed =>
            {
                result = await Task.Run(() => _services.Sync.SetPassword(typed));
                return result.Accepted ? null : result.Message;
            });
            if (result is { Accepted: true }) ShowBackup("Criptografia", result.Message, InfoBarSeverity.Success);
            RefreshSyncCard();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowBackup("Não foi possível concluir", ex.Message, InfoBarSeverity.Error);
        }
    }

    /// <summary>The password dialog. <paramref name="apply"/> returns why the password was refused, or null when it was accepted.</summary>
    private async Task<string?> AskNewPasswordAsync(bool confirm, Func<string, Task<string?>>? apply)
    {
        var password = new PasswordBox { Header = "Senha" };
        var again = new PasswordBox { Header = "Repita a senha", Visibility = confirm ? Visibility.Visible : Visibility.Collapsed };
        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock
        {
            Text = confirm
                ? $"Pelo menos {BackupCipher.MinPasswordLength} caracteres; uma frase longa é melhor. Se você esquecê-la, não há como abrir o arquivo da pasta (o que está neste computador não é afetado). Ela fica guardada aqui, protegida pelo Windows. Atualize antes o Apparatus dos outros computadores: uma versão anterior substituiria o arquivo criptografado por um sem senha."
                : "A mesma senha definida no outro computador.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75,
        });
        body.Children.Add(password);
        body.Children.Add(again);
        body.Children.Add(problem);

        string? accepted = null;
        var dialog = new ContentDialog
        {
            Title = confirm ? "Senha da pasta de sincronização" : "Digitar a senha da pasta",
            Content = body,
            PrimaryButtonText = "Confirmar",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                string typed = password.Password;
                string? refused =
                    typed.Length < BackupCipher.MinPasswordLength ? $"A senha precisa ter ao menos {BackupCipher.MinPasswordLength} caracteres."
                    : confirm && typed != again.Password ? "As duas senhas são diferentes."
                    : null;
                if (refused is null && apply is not null)
                {
                    problem.Text = "Verificando…";
                    refused = await apply(typed);
                }
                if (refused is null) { accepted = typed; return; }
                problem.Text = refused;
                args.Cancel = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problem.Text = ex.Message;
                args.Cancel = true;
            }
            finally { deferral.Complete(); }
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? accepted : null;
    }

    private async void OnSyncPasswordOff(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new ContentDialog
            {
                Title = "Desligar a criptografia?",
                Content = new TextBlock
                {
                    Text = "O arquivo da pasta passa a ser gravado sem senha: quem tiver acesso à pasta ou à conta de nuvem poderá ler seus snippets e ações.",
                    TextWrapping = TextWrapping.Wrap,
                },
                PrimaryButtonText = "Desligar",
                CloseButtonText = "Cancelar",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = Content.XamlRoot,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

            var result = await Task.Run(_services.Sync.RemovePassword);
            ShowBackup("Criptografia", result.Message, result.Accepted ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
            RefreshSyncCard();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowBackup("Não foi possível concluir", ex.Message, InfoBarSeverity.Error);
        }
    }
}
