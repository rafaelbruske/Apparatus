using Apparatus.Core;
using Apparatus.Core.Backup;
using Apparatus.Core.Sync;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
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
        _services.Sync.Changed += RefreshSyncCard;
        Closed += (_, _) => _services.Sync.Changed -= RefreshSyncCard;
    }

    private void RefreshSyncCard()
    {
        var sync = _services.Sync;
        string? folder = sync.Folder;
        var report = folder is null ? new SyncReport(SyncOutcome.Off) : sync.Report;
        SyncFolderText.Text = folder ?? "Desligada.";
        SyncOffButton.IsEnabled = folder is not null;
        SyncNowButton.IsEnabled = folder is not null;
        SyncStatusText.Text = folder is null ? "" : sync.Status;

        SyncJoinPanel.Visibility = Show(report.Outcome == SyncOutcome.NeedsJoin);
        SyncDeletionPanel.Visibility = Show(report.Outcome == SyncOutcome.MassDeletion);
        SyncDeletionText.Text = $"{report.Vanished} itens que já foram sincronizados não estão mais neste computador. Se você os apagou, eles serão apagados nos outros também.";
        SyncNoticesText.Text = string.Join("\n", report.Notices);
        SyncNoticesText.Visibility = Show(report.Notices.Count > 0);
        ShowApprovals(report.Approvals);
        ShowConflicts(report.Conflicts);

        bool on = sync.EncryptionEnabled;
        bool locked = report.Outcome == SyncOutcome.NeedsPassword;
        SyncPasswordButton.Content = locked ? "Digitar senha…" : on ? "Trocar senha…" : "Definir senha…";
        SyncPasswordOffButton.IsEnabled = on;
        SyncCryptoText.Text = locked
            ? "Os arquivos da pasta são criptografados. Digite a senha usada nos outros computadores."
            : on
                ? "Ligada: o arquivo deste computador é gravado criptografado, e arquivos sem criptografia são ignorados. O backup que você exporta à mão não é criptografado."
                : "Desligada: os arquivos da pasta podem ser lidos por quem tiver acesso a ela ou à conta de nuvem.";
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private static TextBlock Line(string text, double opacity = 0.75, bool bold = false) => new()
    {
        Text = text, FontSize = 12, Opacity = opacity, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
        FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };

    private Button Choice(string label, string id, Func<Task> act)
    {
        var button = new Button { Content = label };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            await act();
            RefreshSyncCard();
        };
        return button;
    }

    private void ShowApprovals(IReadOnlyList<SyncApproval> approvals)
    {
        SyncApprovals.Children.Clear();
        SyncApprovals.Visibility = Show(approvals.Count > 0);
        if (approvals.Count == 0) return;
        SyncApprovals.Children.Add(Line("Ações recebidas esperando sua aprovação", 1, bold: true));
        SyncApprovals.Children.Add(Line("Elas estão desligadas neste computador. Aprove só o que você reconhece: ações podem executar programas e scripts."));
        for (int i = 0; i < approvals.Count; i++)
        {
            var a = approvals[i];
            SyncApprovals.Children.Add(Line($"{a.Name} (de {a.From})", 1));
            SyncApprovals.Children.Add(Line(a.Steps));
            SyncApprovals.Children.Add(Choice("Aprovar neste computador", $"SyncApprove{i}", () => _services.Sync.ApproveAsync(a.Uid)));
        }
    }

    private void ShowConflicts(IReadOnlyList<SyncConflictInfo> conflicts)
    {
        SyncConflicts.Children.Clear();
        SyncConflicts.Visibility = Show(conflicts.Count > 0);
        if (conflicts.Count == 0) return;
        SyncConflicts.Children.Add(Line("Alterado em dois computadores", 1, bold: true));
        for (int i = 0; i < conflicts.Count; i++)
        {
            var c = conflicts[i];
            SyncConflicts.Children.Add(Line(c.Title, 1));
            SyncConflicts.Children.Add(Line($"Aqui: {c.Here}"));
            SyncConflicts.Children.Add(Line($"Em {c.OtherDevice}: {c.There}"));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.Add(Choice(c.DeletedHere ? "Manter apagado" : "Manter o daqui", $"SyncKeepMine{i}",
                () => _services.Sync.ResolveAsync(c.Id, SyncChoice.KeepMine)));
            buttons.Children.Add(Choice(c.DeletedThere ? "Apagar aqui também" : $"Usar o de {c.OtherDevice}", $"SyncKeepTheirs{i}",
                () => _services.Sync.ResolveAsync(c.Id, SyncChoice.KeepTheirs)));
            if (c.CanKeepBoth) buttons.Children.Add(Choice("Manter os dois", $"SyncKeepBoth{i}", () => _services.Sync.ResolveAsync(c.Id, SyncChoice.KeepBoth)));
            SyncConflicts.Children.Add(buttons);
        }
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
            await ConfirmAndImportAsync(content);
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
    private async Task ConfirmAndImportAsync(BackupContent content)
    {
        var m = content.Manifest;
        var settings = new CheckBox { Content = "Configurações (aparência, buscas na web, menu Iniciar…)", IsChecked = content.SettingsJson is not null, IsEnabled = content.SettingsJson is not null };
        var snippets = new CheckBox { Content = $"Snippets ({m.Snippets})", IsChecked = content.SnippetsJson is not null, IsEnabled = content.SnippetsJson is not null };
        var actions = new CheckBox { Content = $"Ações e macros ({m.Actions})", IsChecked = content.ActionsJson is not null, IsEnabled = content.ActionsJson is not null };
        var start = new CheckBox { Content = $"Menu Iniciar — substitui os fixados atuais ({m.PinnedItems})", IsChecked = content.StartJson is not null, IsEnabled = content.StartJson is not null };

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock { Text = $"Feito em {m.Machine}, {m.CreatedUtc.ToLocalTime():dd/MM/yyyy HH:mm}.", Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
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

        ReportImport(_services.Backup.Import(content, parts));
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
            var existing = Path.Combine(folder.Path, SyncEngine.FolderName);
            bool empty = !Directory.Exists(existing) || Directory.GetFiles(existing, "*" + SyncEngine.Extension).Length == 0;
            if (!_services.Sync.EncryptionEnabled && empty)
            {
                var ask = new ContentDialog
                {
                    Title = "Proteger os arquivos com uma senha?",
                    Content = new TextBlock
                    {
                        Text = "Com senha, os arquivos da pasta são criptografados: quem tiver acesso à pasta ou à conta de nuvem não lê seus snippets e ações. Você digita a mesma senha nos outros computadores.",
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
                await Task.Run(() => _services.Sync.SetPassword(password));
            }
            _services.ApplySettings(s => s.SyncFolder = folder.Path);
            await _services.Sync.SyncNowAsync();
            if (_services.Sync.Report.Outcome == SyncOutcome.NeedsJoin) await ConfirmJoinAsync();
            RefreshSyncCard();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowBackup("Não foi possível usar a pasta", ex.Message, InfoBarSeverity.Error);
        }
    }

    private async Task ConfirmJoinAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "Combinar com os dados da pasta?",
            Content = new TextBlock
            {
                Text = $"A pasta tem dados de {string.Join(", ", _services.Sync.Report.Devices)}. Os snippets e ações dos dois lados são juntados; "
                    + "onde houver diferença, você escolhe. Daí em diante as alterações (inclusive exclusões) passam de um computador para o outro sozinhas. "
                    + "Uma cópia de segurança deste computador é feita antes.",
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = "Combinar",
            CloseButtonText = "Agora não",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        await _services.Sync.SyncNowAsync(join: true);
        LoadFromSettings();
    }

    private async void OnSyncJoin(object sender, RoutedEventArgs e)
    {
        await ConfirmJoinAsync();
        RefreshSyncCard();
    }

    private async void OnSyncRestore(object sender, RoutedEventArgs e)
    {
        await _services.Sync.RestoreVanishedAsync();
        RefreshSyncCard();
    }

    private async void OnSyncDeleteEverywhere(object sender, RoutedEventArgs e)
    {
        await _services.Sync.ConfirmDeletionAsync();
        RefreshSyncCard();
    }

    private void OnSyncOff(object sender, RoutedEventArgs e)
    {
        _services.ApplySettings(s => s.SyncFolder = "");
        RefreshSyncCard();
    }

    private async void OnSyncNow(object sender, RoutedEventArgs e)
    {
        await _services.Sync.SyncNowAsync();
        RefreshSyncCard();
    }

    private async void OnSyncPassword(object sender, RoutedEventArgs e)
    {
        try
        {
            bool locked = _services.Sync.Report.Outcome == SyncOutcome.NeedsPassword;
            SyncPasswordResult? result = null;
            // A password that already exists is typed once; a new one twice.
            await AskNewPasswordAsync(confirm: !locked, apply: async typed =>
            {
                result = await Task.Run(() => _services.Sync.SetPassword(typed));
                return result.Accepted ? null : result.Message;
            });
            if (result is { Accepted: true })
            {
                ShowBackup("Criptografia", result.Message, InfoBarSeverity.Success);
                await _services.Sync.SyncNowAsync();
            }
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
                ? $"Pelo menos {BackupCipher.MinPasswordLength} caracteres; uma frase longa é melhor. Se você esquecê-la, não há como abrir os arquivos da pasta (o que está neste computador não é afetado). Ela fica guardada aqui, protegida pelo Windows. Digite a mesma senha nos outros computadores."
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
                    Text = "Os arquivos deste computador na pasta passam a ser gravados sem senha: quem tiver acesso à pasta ou à conta de nuvem poderá ler seus snippets e ações.",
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
            await _services.Sync.SyncNowAsync();
            RefreshSyncCard();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowBackup("Não foi possível concluir", ex.Message, InfoBarSeverity.Error);
        }
    }
}
