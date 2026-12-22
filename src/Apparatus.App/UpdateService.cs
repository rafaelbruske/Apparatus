using Apparatus.Core;
using Apparatus.Core.Settings;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace Apparatus.App;

/// <summary>
/// Updates from the releases of the project's GitHub repository (<see cref="UpdateSources"/>), with Velopack. GitHub is only asked
/// when the user clicks or has turned the automatic check on, and nothing is installed without the user choosing to: a check only
/// reports what is available. A program that was not installed by the installer (run from a build folder) cannot update itself and says so.
/// </summary>
public sealed class UpdateService
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromHours(1);
    private static string StampPath => Path.Combine(AppPaths.DataDirectory, "last-update-check.txt");

    private readonly AppServices _services;
    private UpdateManager? _manager;
    private Timer? _timer;
    private UpdateInfo? _pending;

    public UpdateService(AppServices services) => _services = services;

    /// <summary>
    /// The version the installer put on this computer, or null when running from a build folder. Asked to Velopack's locator (set up by
    /// <c>VelopackApp</c> in <see cref="Program"/>), so no update manager has to be created just to know it.
    /// </summary>
    public string? InstalledVersion =>
        VelopackLocator.IsCurrentSet ? VelopackLocator.Current.CurrentlyInstalledVersion?.ToString() : null;

    public bool IsInstalled => InstalledVersion is not null;

    /// <summary>The newest version found by the last check, if it is newer than this one.</summary>
    public string? AvailableVersion => _pending?.TargetFullRelease.Version.ToString();

    public string Status { get; private set; } = "";

    /// <summary>How much of the update has been downloaded, 0 to 100; null when nothing is being downloaded.</summary>
    public int? DownloadPercent { get; private set; }

    public event Action? StatusChanged;

    /// <summary>Starts or stops the automatic check to match the setting. Called at startup and when the switch changes.</summary>
    public void Start()
    {
        if (!_services.Settings.Current.CheckUpdates || !IsInstalled)
        {
            _timer?.Dispose();
            _timer = null;
            return;
        }
        _timer ??= new Timer(async _ => await CheckIfDueAsync().ConfigureAwait(false), null, TimeSpan.FromMinutes(2), LookEvery);
    }

    // Looks often and checks seldom: the period can be a month, far longer than the program stays running.
    private async Task CheckIfDueAsync()
    {
        var settings = _services.Settings.Current;
        if (!settings.CheckUpdates || !UpdateSchedule.IsDue(UpdateSchedule.ReadLast(StampPath), DateTime.UtcNow, settings.UpdateCheckFrequency)) return;
        await CheckAsync(notify: true).ConfigureAwait(false);
    }

    // The repository is asked through the GitHub API for the newest release; the comparison with the installed version happens
    // here, so the request does not carry the installed version.
    private UpdateManager Manager() =>
        _manager ??= new UpdateManager(new GithubSource(UpdateSources.OfficialGithubRepository, null, false));

    /// <summary>Looks for a newer version. Returns its number, or null when there is none (or it could not be checked: see <see cref="Status"/>).</summary>
    public async Task<string?> CheckAsync(bool notify = false)
    {
        if (DownloadPercent is not null) return null;   // one is already on its way; its progress stays on screen
        if (!IsInstalled) return Fail("Este Apparatus não foi instalado pelo instalador (está rodando de uma pasta de build), então não se atualiza sozinho.");

        try
        {
            var manager = Manager();
            _pending = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
            UpdateSchedule.WriteLast(StampPath, DateTime.UtcNow);   // only a check that got an answer counts
            if (_pending is null)
            {
                SetStatus($"Você está na versão mais recente ({manager.CurrentVersion}).");
                return null;
            }

            string version = _pending.TargetFullRelease.Version.ToString();
            SetStatus($"Versão {version} disponível.");
            if (notify)
                _services.Host.ShowBalloon("Atualização do Apparatus", $"A versão {version} está disponível. Clique para abrir Configurações → Atualizações e instalar.",
                    onClick: () => _services.ShowSettings?.Invoke("about"));   // "about" is the "Atualizações e dados" page
            return version;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Checking for updates failed: {ex.Message}");
            return Fail($"Não foi possível verificar: {ex.Message}");
        }
    }

    /// <summary>Downloads the update found by the last check and restarts into it. Settings and data stay where they are.</summary>
    public async Task<bool> InstallAndRestartAsync()
    {
        if (_pending is not { } pending || DownloadPercent is not null) return false;
        try
        {
            var manager = Manager();
            DownloadPercent = 0;
            SetStatus("Baixando a atualização…");
            await manager.DownloadUpdatesAsync(pending, percent =>
            {
                DownloadPercent = percent;
                SetStatus($"Baixando a atualização… {percent}%", log: false);
            }).ConfigureAwait(false);
            SetStatus("Reiniciando para concluir…");
            manager.ApplyUpdatesAndRestart(pending);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("Installing the update failed", ex);
            DownloadPercent = null;
            Fail($"A atualização falhou: {ex.Message}");
            return false;
        }
    }

    private string? Fail(string message)
    {
        SetStatus(message);
        return null;
    }

    private void SetStatus(string text, bool log = true)
    {
        Status = text;
        if (log) AppLog.Info("Update: " + text);
        StatusChanged?.Invoke();
    }
}
