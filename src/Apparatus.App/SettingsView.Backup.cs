using Apparatus.Core;
using Apparatus.Core.Backup;
using Apparatus.Core.Sync;
using Apparatus.Core.Sync.Google;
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
        var report = sync.IsActive ? sync.Report : new SyncReport(SyncOutcome.Off);
        SyncFolderText.Text = folder
            ?? (sync.UsesGoogle ? sync.GoogleEmail.Length > 0 ? $"Google Drive ({sync.GoogleEmail})" : "Google Drive" : "Desligada.");
        SyncGoogleButton.Content = report.Outcome == SyncOutcome.NeedsSignIn ? "Reconectar ao Google Drive…" : "Google Drive…";
        SyncGoogleButton.IsEnabled = !sync.UsesGoogle || report.Outcome == SyncOutcome.NeedsSignIn;
        SyncOffButton.IsEnabled = sync.IsActive;
        SyncNowButton.IsEnabled = sync.IsActive;
        SyncStatusText.Text = sync.IsActive ? sync.Status : "";

        SyncJoinPanel.Visibility = Show(report.Outcome == SyncOutcome.NeedsJoin);
        SyncDeletionPanel.Visibility = Show(report.Outcome == SyncOutcome.MassDeletion);
        SyncDeletionText.Text = $"{report.Vanished} itens que já foram sincronizados não estão mais neste computador. Se você os apagou, eles serão apagados nos outros também.";
        SyncNoticesText.Text = string.Join("\n", report.Notices);
        SyncNoticesText.Visibility = Show(report.Notices.Count > 0);
        ShowApprovals(report.Approvals);
        ShowConflicts(report.Conflicts);
        ShowElsewhere(sync.IsActive ? sync.Elsewhere() : Array.Empty<SyncElsewhere>());
        SyncShareProfile.IsChecked = sync.ShareProfile;
        SyncCopyButton.IsEnabled = report.Profiles.Count > 0;

        bool on = sync.EncryptionEnabled;
        bool locked = report.Outcome == SyncOutcome.NeedsPassword;
        SyncPasswordButton.Content = locked ? "Digitar senha…" : on ? "Trocar senha…" : "Definir senha…";
        SyncPasswordOffButton.IsEnabled = on;
        SyncCryptoText.Text = locked
            ? "Os arquivos da sincronização são criptografados. Digite a senha usada nos outros computadores."
            : on
                ? "Ligada: o arquivo deste computador é gravado criptografado, e arquivos sem criptografia são ignorados. O backup que você exporta à mão não é criptografado."
                : "Desligada: os arquivos da sincronização podem ser lidos por quem tiver acesso à pasta ou à conta de nuvem.";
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

    private void ShowElsewhere(IReadOnlyList<SyncElsewhere> items)
    {
        SyncElsewhere.Children.Clear();
        SyncElsewhere.Visibility = Show(items.Count > 0);
        if (items.Count == 0) return;
        SyncElsewhere.Children.Add(Line("Itens que não estão neste computador", 1, bold: true));
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            string kind = item.Kind == SyncKind.Snippet ? "Snippet" : "Ação";
            SyncElsewhere.Children.Add(Line($"{kind} “{item.Name}” — em {string.Join(", ", item.On)}"));
            SyncElsewhere.Children.Add(Choice("Trazer para cá", $"SyncBring{i}", () => _services.Sync.BringHereAsync(item.Kind, item.Uid)));
        }
    }

    // ------------------------------------------------------- copying settings

    private void OnSyncShareProfile(object sender, RoutedEventArgs e) => _services.Sync.ShareProfile = SyncShareProfile.IsChecked == true;

    private async void OnSyncCopyProfile(object sender, RoutedEventArgs e)
    {
        var computers = _services.Sync.Report.Profiles;
        if (computers.Count == 0) return;

        var from = new ComboBox { Header = "Copiar de", ItemsSource = computers.Select(c => c.Name).ToList(), Width = 320 };
        AutomationProperties.SetAutomationId(from, "ProfileFrom");
        var groups = new StackPanel { Spacing = 4 };
        var chosen = new List<(CheckBox Box, string Group)>();
        var body = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock
                {
                    Text = "Marque o que trazer. A cópia é feita uma vez: depois, cada computador continua com os seus ajustes. Pastas e o que é próprio desta máquina não são copiados.",
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75,
                },
                from, groups,
            },
        };
        var dialog = new ContentDialog
        {
            Title = "Copiar ajustes de outro computador",
            Content = new ScrollViewer { Content = body, MaxHeight = 440 },
            PrimaryButtonText = "Copiar",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot,
        };
        SyncProfile? profile = null;

        void List()
        {
            groups.Children.Clear();
            chosen.Clear();
            profile = from.SelectedIndex >= 0 ? _services.Sync.ProfileOf(computers[from.SelectedIndex].Id) : null;
            var differences = profile is null ? Array.Empty<ProfileDifference>() : _services.Sync.Differences(profile);
            foreach (var group in SyncProfiles.Groups)
            {
                var mine = differences.Where(d => d.GroupId == group.Id).ToList();
                if (mine.Count == 0) continue;
                var box = new CheckBox { Content = group.Title };
                AutomationProperties.SetAutomationId(box, $"ProfileGroup_{group.Id}");
                box.Click += (_, _) => dialog.IsPrimaryButtonEnabled = chosen.Any(c => c.Box.IsChecked == true);
                chosen.Add((box, group.Id));
                groups.Children.Add(box);
                foreach (var d in mine) groups.Children.Add(Line($"{d.Label}: {d.Here} → {d.There}"));
            }
            if (chosen.Count == 0) groups.Children.Add(Line("Não há diferenças para copiar."));
            dialog.IsPrimaryButtonEnabled = false;
        }

        from.SelectionChanged += (_, _) => List();
        from.SelectedIndex = 0;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || profile is null) return;

        try
        {
            var problems = _services.Sync.CopyProfile(profile, chosen.Where(c => c.Box.IsChecked == true).Select(c => c.Group).ToHashSet());
            ShowBackup("Ajustes copiados", problems.Count == 0 ? "Pronto. Uma cópia de segurança do estado anterior foi gravada." : string.Join(" ", problems),
                problems.Count == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowBackup("Não foi possível copiar", ex.Message, InfoBarSeverity.Error);
        }
        LoadFromSettings();
        RefreshSyncCard();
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
            var existing = Path.Combine(folder.Path, SyncEngine.FolderName);
            bool empty = !Directory.Exists(existing) || Directory.GetFiles(existing, "*" + SyncEngine.Extension).Length == 0;
            var (proceed, password) = await OfferPasswordAsync(empty);
            if (!proceed) return;

            if (password is not null)
            {
                // The password is saved with sync off: if saving fails, nothing is ever written in clear text.
                _services.Sync.TurnOff();
                await Task.Run(() => _services.Sync.SetPassword(password));
            }
            _services.Sync.UseFolder(folder.Path);
            await StartSyncAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowBackup("Não foi possível usar a pasta", ex.Message, InfoBarSeverity.Error);
        }
    }

    /// <summary>For a place nobody wrote to yet: with a password or not? Proceed is false when the user gave up.</summary>
    private async Task<(bool Proceed, string? Password)> OfferPasswordAsync(bool empty)
    {
        if (_services.Sync.EncryptionEnabled || !empty) return (true, null);
        var ask = new ContentDialog
        {
            Title = "Proteger os arquivos com uma senha?",
            Content = new TextBlock
            {
                Text = "Com senha, os arquivos são criptografados: quem tiver acesso à pasta ou à conta de nuvem não lê seus snippets e ações. Você digita a mesma senha nos outros computadores.",
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = "Definir senha…",
            SecondaryButtonText = "Sem criptografia",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };
        var choice = await ask.ShowAsync();
        if (choice == ContentDialogResult.None) return (false, null);
        if (choice == ContentDialogResult.Secondary) return (true, null);
        var password = await AskNewPasswordAsync(confirm: true, apply: null);
        return (password is not null, password);
    }

    private async Task StartSyncAsync()
    {
        await _services.Sync.SyncNowAsync();
        if (_services.Sync.Report.Outcome == SyncOutcome.NeedsJoin) await ConfirmJoinAsync();
        RefreshSyncCard();
    }

    // ---------------------------------------------------------- Google Drive

    private async void OnSyncGoogle(object sender, RoutedEventArgs e)
    {
        try
        {
            if (await ChooseGoogleClientAsync() is not { } client) return;
            if (await SignInWithGoogleAsync(client) is not { } account) return;

            bool empty = !await _services.Sync.GoogleHasDataAsync(account);
            var (proceed, password) = await OfferPasswordAsync(empty);
            if (!proceed) return;
            if (password is not null)
            {
                _services.Sync.TurnOff();
                await Task.Run(() => _services.Sync.SetPassword(password));
            }
            _services.Sync.UseGoogle(account);
            await StartSyncAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            ShowBackup("Não foi possível conectar ao Google Drive", ex.Message, InfoBarSeverity.Error);
            RefreshSyncCard();
        }
    }

    /// <summary>The application's identity: the one kept, or the file downloaded from Google Cloud. Null: cancelled.</summary>
    private async Task<GoogleClient?> ChooseGoogleClientAsync()
    {
        var saved = _services.Sync.SavedGoogleClient;
        var dialog = new ContentDialog
        {
            Title = "Conectar ao Google Drive",
            Content = new TextBlock
            {
                Text = "O Apparatus guarda os dados da sincronização numa pasta própria e oculta do seu Drive; ele não enxerga os seus outros arquivos. "
                    + "O navegador abre para você entrar e permitir o acesso.\n\n"
                    + (saved is null
                        ? "É preciso o arquivo de credenciais (client_secret_….json) de um “App para computador” criado no Google Cloud Console. O passo a passo está em docs/SINCRONIZACAO.md."
                        : "A credencial do aplicativo escolhida antes continua guardada neste computador."),
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = saved is null ? "Escolher arquivo…" : "Entrar com o Google",
            SecondaryButtonText = saved is null ? "" : "Outro arquivo…",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };
        var choice = await dialog.ShowAsync();
        if (choice == ContentDialogResult.None) return null;
        if (choice == ContentDialogResult.Primary && saved is not null) return saved;

        var picker = new FileOpenPicker();
        InitializeWithWindow.Initialize(picker, _hwnd);
        picker.FileTypeFilter.Add(".json");
        var file = await picker.PickSingleFileAsync();
        return file is null ? null : GoogleClient.Parse(await File.ReadAllTextAsync(file.Path));
    }

    /// <summary>Waits for the browser behind a dialog that can be cancelled. Null: cancelled or no answer.</summary>
    private async Task<GoogleAccount?> SignInWithGoogleAsync(GoogleClient client)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var waiting = new ContentDialog
        {
            Title = "Aguardando o navegador…",
            Content = new TextBlock { Text = "Entre na sua conta do Google e permita o acesso. Depois volte aqui.", TextWrapping = TextWrapping.Wrap },
            CloseButtonText = "Cancelar",
            XamlRoot = Content.XamlRoot,
        };
        var shown = waiting.ShowAsync();
        try
        {
            var signIn = _services.Sync.SignInGoogleAsync(client, cancel.Token);
            if (await Task.WhenAny(signIn, shown.AsTask()) != signIn) cancel.Cancel();
            return await signIn;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            waiting.Hide();
            try { await shown; }
            catch (OperationCanceledException) { }
        }
    }

    private async Task ConfirmJoinAsync()
    {
        var share = new CheckBox { Content = "Compartilhar os snippets e ações que já estão neste computador", IsChecked = true };
        AutomationProperties.SetAutomationId(share, "SyncShareLocal");
        var devices = _services.Sync.Report.Devices;
        var text = new TextBlock
        {
            Text = (devices.Count > 0 ? $"{_services.Sync.Place} tem dados de {string.Join(", ", devices)}. " : "")
                + "Os snippets e ações dos dois lados são juntados; onde houver diferença, você escolhe. Daí em diante as alterações "
                + "(inclusive exclusões) passam de um computador para o outro sozinhas. Uma cópia de segurança deste computador é feita antes. "
                + "Os ajustes e o menu Iniciar continuam sendo os deste computador.",
            TextWrapping = TextWrapping.Wrap,
        };
        var dialog = new ContentDialog
        {
            Title = "Combinar com os dados que já existem?",
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    text, share,
                    new TextBlock
                    {
                        Text = "Desmarque num computador de trabalho: o que só existe aqui fica “Só neste computador”.",
                        TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75,
                    },
                },
            },
            PrimaryButtonText = "Combinar",
            CloseButtonText = "Agora não",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        await _services.Sync.SyncNowAsync(join: true, shareLocal: share.IsChecked == true);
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
        _services.Sync.TurnOff();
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
                ? $"Pelo menos {BackupCipher.MinPasswordLength} caracteres; uma frase longa é melhor. Se você esquecê-la, não há como abrir os arquivos da sincronização (o que está neste computador não é afetado). Ela fica guardada aqui, protegida pelo Windows. Digite a mesma senha nos outros computadores."
                : "A mesma senha definida no outro computador.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75,
        });
        body.Children.Add(password);
        body.Children.Add(again);
        body.Children.Add(problem);

        string? accepted = null;
        var dialog = new ContentDialog
        {
            Title = confirm ? "Senha da sincronização" : "Digitar a senha da sincronização",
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
                    Text = "Os arquivos deste computador passam a ser gravados sem senha: quem tiver acesso à pasta ou à conta de nuvem poderá ler seus snippets e ações.",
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
