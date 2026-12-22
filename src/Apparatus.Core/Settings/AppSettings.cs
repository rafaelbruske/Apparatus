using System.Text.Json;
using System.Text.Json.Serialization;
using Apparatus.Core.Notch;

namespace Apparatus.Core.Settings;

public sealed class WebSearchEngine
{
    public string Keyword { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>URL with a {query} placeholder.</summary>
    public string UrlTemplate { get; set; } = "";
}

public sealed class AppSettings
{
    /// <summary>Global hotkey that opens the launcher. Configurable in the settings window.</summary>
    public string Hotkey { get; set; } = "Alt+Space";

    public bool RunAtStartup { get; set; }

    public int MaxResults { get; set; } = 8;

    public bool IndexFiles { get; set; } = true;

    /// <summary>Folders to index. Null means automatic: user folders plus every non-system fixed drive.</summary>
    public List<string>? IndexRoots { get; set; }

    /// <summary>Directory names that are never indexed or descended into.</summary>
    public List<string> ExcludedNames { get; set; } = new()
    {
        "node_modules", ".git", ".svn", ".hg", ".vs", ".idea", "__pycache__",
        "$RECYCLE.BIN", "System Volume Information", "AppData", "Windows.old",
    };

    /// <summary>Safety valve so a huge drive cannot exhaust memory.</summary>
    public int MaxEntriesPerRoot { get; set; } = 3_000_000;

    /// <summary>Expand snippet triggers while typing, in any application.</summary>
    public bool SnippetExpansion { get; set; } = true;

    /// <summary>Process names (without .exe) in which snippets never expand: password managers, remote desktop...</summary>
    public List<string> SnippetExcludedProcesses { get; set; } = new()
    {
        "KeePass", "KeePassXC", "1Password", "Bitwarden", "Dashlane", "LastPass", "mstsc", "vmconnect",
    };

    /// <summary>Keyword of the engine used when nothing matches (see <see cref="SearchEngines"/>).</summary>
    /// <summary>Keep a history of copied text (opt-in: it records everything copied, so it starts switched off).</summary>
    public bool ClipboardHistory { get; set; }

    public int ClipboardMaxEntries { get; set; } = 500;

    public int ClipboardRetentionDays { get; set; } = 30;

    /// <summary>Copies made in these programs are never recorded.</summary>
    public List<string> ClipboardExcludedProcesses { get; set; } = new()
    {
        "KeePass", "KeePassXC", "1Password", "Bitwarden", "Dashlane", "LastPass", "mstsc",
    };

    /// <summary>Ids of the extensions the user switched on. A new extension never runs until it is listed here.</summary>
    public List<string> EnabledExtensions { get; set; } = new();

    /// <summary>Enabled extensions that also receive ordinary searches (not only their keyword).</summary>
    public List<string> GlobalExtensions { get; set; } = new();

    /// <summary>Set once the bundled sample extension has been copied to the extensions folder.</summary>
    public bool ExtensionSampleInstalled { get; set; }

    // ---- Start menu (replaces Windows' own when switched on)

    /// <summary>Tapping the Windows key opens Apparatus' Start menu instead of Windows'. Opt-in: it takes over a system key.</summary>
    public bool StartMenuEnabled { get; set; }

    /// <summary>"system", "light" or "dark".</summary>
    public string StartTheme { get; set; } = "system";

    /// <summary>"acrylic", "mica" or "none".</summary>
    public string StartBackdrop { get; set; } = "acrylic";

    /// <summary>Tiles per row in the pinned area (4 to 8).</summary>
    public int StartColumns { get; set; } = 6;

    /// <summary>Show the most used items under the pinned ones.</summary>
    public bool StartShowRecent { get; set; } = true;

    /// <summary>"taskbar" (next to the Start button, following the taskbar), "center" or "left".</summary>
    public string StartPosition { get; set; } = "taskbar";

    /// <summary>Clicking the Start button of the taskbar opens Apparatus' menu too (only while <see cref="StartMenuEnabled"/> is on).</summary>
    public bool StartButtonClick { get; set; } = true;

    /// <summary>A folder kept in sync by OneDrive, Dropbox or similar. When set, a backup file is written there after changes. Empty means off.</summary>
    public string SyncFolder { get; set; } = "";

    /// <summary>
    /// Look for newer releases on its own. Off by default: the program only talks to GitHub by itself after the user turns it on
    /// ("Verificar agora" works either way, since the user is the one asking).
    /// </summary>
    public bool CheckUpdates { get; set; }

    /// <summary>How often, when <see cref="CheckUpdates"/> is on: one of the <see cref="UpdateSchedule"/> values.</summary>
    public string UpdateCheckFrequency { get; set; } = UpdateSchedule.Daily;

    /// <summary>
    /// Where updates came from before the repository became fixed (up to 0.9.36). Only read, by <see cref="UpgradeUpdateSource"/>,
    /// and never written again.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UpdateSource { get; set; }

    /// <summary>
    /// Whoever had a GitHub repository chosen as the source had the daily check on, and keeps it. A folder or another web address
    /// does not count: that was not a consent to ask GitHub.
    /// </summary>
    public void UpgradeUpdateSource()
    {
        if (UpdateSources.IsGithubRepository(UpdateSource)) CheckUpdates = true;
        UpdateSource = null;
    }

    // ---- AI assistant. Never holds a secret: API keys live in assistant.keys (DPAPI), outside settings.json, backups and the sync folder.

    /// <summary>Opt-in: what is typed to the assistant is sent to the chosen provider.</summary>
    public bool AssistantEnabled { get; set; }

    /// <summary>Id from assistant-providers.json ("gemini", "ollama", "custom"...).</summary>
    public string AssistantProvider { get; set; } = "gemini";

    /// <summary>The address of a "custom" provider. Built-in providers use the address in the catalog.</summary>
    public string AssistantBaseUrl { get; set; } = "";

    /// <summary>The model chosen for each provider (provider id to model id); a provider not listed uses its catalog default.</summary>
    public Dictionary<string, string> AssistantModels { get; set; } = new();

    /// <summary>Send the names of the user's own actions to the provider, so the assistant can suggest running them.</summary>
    public bool AssistantShareActionNames { get; set; }

    /// <summary>Keep the conversation in memory for a while after the launcher hides (true), or start a new one every time it opens (false). Nothing is ever written to disk.</summary>
    public bool AssistantKeepConversation { get; set; } = true;

    /// <summary>While the launcher is in AI mode, clicking elsewhere does not hide it (it closes with Esc, the hotkey or the × button). Off by default: the launcher always hides when it loses focus.</summary>
    public bool AssistantKeepOpen { get; set; }

    // ---- Screen capture (own region selector with annotations; replaces the Windows Snipping Tool on the Print Screen key)

    /// <summary>Opt-in: turning it on also turns off the Windows option that opens the Snipping Tool on Print Screen (restored when turned off).</summary>
    public bool CaptureEnabled { get; set; }

    /// <summary>Hotkey that starts a capture.</summary>
    public string CaptureHotkey { get; set; } = "PrintScreen";

    /// <summary>Last annotation color, "#RRGGBB".</summary>
    public string CaptureColor { get; set; } = "#FF0000";

    /// <summary>The user's own colour in the capture palette, "#RRGGBB".</summary>
    public string CaptureCustomColor { get; set; } = "#FF4FA3";

    /// <summary>Language tag the text of a capture is read in ("pt-BR"). Empty means automatic: the user's Windows languages.</summary>
    public string CaptureOcrLanguage { get; set; } = "";

    /// <summary>How strong the blur tool is, 1 to 100.</summary>
    public int CaptureBlurStrength { get; set; } = 60;

    /// <summary>The blur tool's "protect password" option: cover the area with a pattern that carries nothing of what is under it.</summary>
    public bool CaptureBlurProtect { get; set; }

    /// <summary>File format of saved captures: "png" (the default, lossless) or "jpeg".</summary>
    public string CaptureFormat { get; set; } = "png";

    /// <summary>JPEG quality, 1 to 100 (90 by default). PNG does not lose quality, so it ignores it.</summary>
    public int CaptureQuality { get; set; } = 90;

    /// <summary>Show a notification after a capture is saved to a file. Off by default.</summary>
    public bool CaptureNotifyOnSave { get; set; }

    /// <summary>Folder for captures saved without a dialog. Empty means Pictures\Screenshots.</summary>
    public string CaptureSaveFolder { get; set; } = "";

    /// <summary>A brief white flash over the captured screen(s) when the automatic capture is taken, so the user knows it worked. On by default.</summary>
    public bool CaptureAutoFlash { get; set; } = true;

    /// <summary>What the automatic capture takes: false = only the focused monitor (the default), true = every monitor in one image.</summary>
    public bool CaptureAutoAllMonitors { get; set; }

    /// <summary>Hotkey of the automatic capture, which saves straight into <see cref="CaptureSaveFolder"/>.</summary>
    public string CaptureQuickHotkey { get; set; } = "Shift+PrintScreen";

    // ---- Notch: a panel of widgets that comes out of an edge of the screen

    /// <summary>Opt-in: it watches where the pointer rests, so it starts switched off.</summary>
    public bool NotchEnabled { get; set; }

    /// <summary>How long the pointer has to rest on the top edge before the panel comes down (see <see cref="NotchOptions"/> for the limits).</summary>
    public int NotchOpenDelayMs { get; set; } = 500;

    /// <summary>Width of the strip at the middle of the top edge that opens the panel, in device-independent pixels.</summary>
    public int NotchZoneWidth { get; set; } = 320;

    /// <summary>"all" (the top edge of any screen) or "primary".</summary>
    public string NotchScreens { get; set; } = "all";

    /// <summary>"top", "bottom", "left" or "right". The edge that has the taskbar is not used (see <see cref="NotchDock"/>).</summary>
    public string NotchPosition { get; set; } = "top";

    /// <summary>Resting at the edge only brings up a small handle; the panel opens when the pointer goes onto it.</summary>
    public bool NotchShowHandle { get; set; }

    /// <summary>Keep the panel on screen while no window covers the place where it goes, on the primary screen.</summary>
    public bool NotchPinOnDesktop { get; set; }

    /// <summary>The city of the weather card; null until the user picks one, and nothing about the weather is asked before that.</summary>
    public WeatherPlace? NotchWeatherPlace { get; set; }

    /// <summary>Show processor and graphics card temperatures on the notch; needs the temperature service, installed on request.</summary>
    public bool NotchTemperatures { get; set; }

    /// <summary>The cards of the notch, page by page.</summary>
    public List<NotchPage> NotchPages { get; set; } = NotchLayout.CreateDefault();

    /// <summary>The cards as arranged on a side of the screen; null until they are edited there.</summary>
    public List<NotchPage>? NotchSidePages { get; set; }

    public string DefaultSearchEngine { get; set; } = "g";

    public List<WebSearchEngine> SearchEngines { get; set; } = DefaultEngines();

    public static List<WebSearchEngine> DefaultEngines() => new()
    {
        new() { Keyword = "g", Name = "Google", UrlTemplate = "https://www.google.com/search?q={query}" },
        new() { Keyword = "yt", Name = "YouTube", UrlTemplate = "https://www.youtube.com/results?search_query={query}" },
        new() { Keyword = "w", Name = "Wikipédia", UrlTemplate = "https://pt.wikipedia.org/w/index.php?search={query}" },
        new() { Keyword = "gh", Name = "GitHub", UrlTemplate = "https://github.com/search?q={query}" },
        new() { Keyword = "maps", Name = "Google Maps", UrlTemplate = "https://www.google.com/maps/search/{query}" },
    };

    public AppSettings Clone() => JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, SettingsStore.JsonOptions), SettingsStore.JsonOptions)!;
}

/// <summary>Loads and saves settings as JSON. Writes are atomic (temp file + move).</summary>
public sealed class SettingsStore
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private AppSettings _current;

    public SettingsStore(string path)
    {
        _path = path;
        StartedWithoutFile = !File.Exists(path);
        _current = Load();
    }

    public event EventHandler<AppSettings>? Changed;

    /// <summary>
    /// True when there was no settings file at start-up: the program was never used on this computer (by this user). An update
    /// or a reinstall finds the file and is not a new start.
    /// </summary>
    public bool StartedWithoutFile { get; }

    /// <summary>A snapshot; mutate a <see cref="AppSettings.Clone"/> and pass it to <see cref="Update"/>.</summary>
    public AppSettings Current
    {
        get { lock (_gate) return _current; }
    }

    public void Update(AppSettings settings)
    {
        lock (_gate)
        {
            _current = settings;
            Save(settings);
        }
        Changed?.Invoke(this, settings);
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                using var stream = File.OpenRead(_path);
                var loaded = JsonSerializer.Deserialize<AppSettings>(stream, JsonOptions) ?? new AppSettings();
                loaded.UpgradeUpdateSource();
                return loaded;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to read settings; using defaults", ex);
            try { File.Copy(_path, _path + ".broken", overwrite: true); } catch { /* best effort */ }
        }
        return new AppSettings();
    }

    private void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to save settings", ex);
        }
    }
}
