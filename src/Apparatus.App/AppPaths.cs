namespace Apparatus.App;

/// <summary>
/// Where Apparatus keeps its files. Setting the environment variable <c>APPARATUS_PROFILE_DIR</c> moves everything
/// into that folder (<c>data</c> and <c>config</c> inside it) — used for isolated test runs and portable setups.
/// </summary>
public static class AppPaths
{
    private static readonly string? ProfileOverride = Environment.GetEnvironmentVariable("APPARATUS_PROFILE_DIR") is { Length: > 0 } p ? p : null;

    private static string Local => ProfileOverride is null
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Apparatus")
        : Path.Combine(ProfileOverride, "data");

    private static string Roaming => ProfileOverride is null
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Apparatus")
        : Path.Combine(ProfileOverride, "config");

    /// <summary>Cache and databases: index snapshots, history, logs.</summary>
    public static string DataDirectory => Local;

    public static string LogsDirectory => Path.Combine(Local, "logs");

    public static string IndexDirectory => Path.Combine(Local, "index");

    public static string DatabaseFile => Path.Combine(Local, "apparatus.db");

    /// <summary>User-editable configuration.</summary>
    public static string SettingsFile => Path.Combine(Roaming, "settings.json");

    /// <summary>User-written snippets: user data, kept apart from the disposable cache.</summary>
    public static string SnippetsFile => Path.Combine(Roaming, "snippets.db");

    /// <summary>User-defined actions and macros.</summary>
    public static string ActionsFile => Path.Combine(Roaming, "actions.db");

    /// <summary>The quick note and the task list of the notch.</summary>
    public static string NotchNotesFile => Path.Combine(Roaming, "notch-notes.json");

    /// <summary>When the shutdown scheduled by the notch is due (Windows keeps counting if Apparatus is closed).</summary>
    public static string NotchShutdownFile => Path.Combine(Roaming, "notch-shutdown.json");

    /// <summary>What is pinned in the Start menu, and how it is grouped.</summary>
    public static string StartLayoutFile => Path.Combine(Roaming, "start.json");

    /// <summary>Which Windows build the Start replacement was seen working on, and why it switched itself off, if it did.</summary>
    public static string StartFailsafeFile => Path.Combine(Local, "start-failsafe.json");

    /// <summary>The original values of the Windows settings Apparatus changed, so each can be undone exactly.</summary>
    public static string TweakBackupFile => Path.Combine(Roaming, "windows-tweaks-backup.json");

    /// <summary>Each sub-folder holding an extension.json is an extension.</summary>
    public static string ExtensionsDirectory => Path.Combine(Roaming, "extensions");

    /// <summary>What was copied: the most sensitive data the app keeps, so it stays out of the roaming folder.</summary>
    public static string ClipboardFile => Path.Combine(Local, "clipboard.db");

    /// <summary>What this computer remembers about the sync: its identity and the version of every item.</summary>
    public static string SyncStateFile => Path.Combine(Local, "sync-merge.json");

    /// <summary>Copies made before changes received from other computers are applied.</summary>
    public static string SyncBackupsDirectory => Path.Combine(Local, "sync-backups");

    /// <summary>The Windows-protected password of the sync folder; existing means the folder file is written encrypted.</summary>
    public static string SyncPasswordFile => Path.Combine(Local, "sync.key");

    /// <summary>The Windows-protected Google account of the sync (tokens). Local, never part of a backup or of what is synced.</summary>
    public static string GoogleAccountFile => Path.Combine(Local, "google.key");

    /// <summary>The Windows-protected key that encrypts the clipboard history.</summary>
    public static string ClipboardKeyFile => Path.Combine(Local, "clipboard.key");

    /// <summary>The AI assistant's API keys, wrapped by Windows (DPAPI). Local, so they never roam; never part of a backup or the sync folder.</summary>
    public static string AssistantKeysFile => Path.Combine(Local, "assistant.keys");

    /// <summary>Optional instructions the user adds to (or, with a first line "&lt;!-- replace --&gt;", uses instead of) the assistant's built-in prompt.</summary>
    public static string AssistantPromptFile => Path.Combine(Roaming, "assistant", "system_prompt.md");

    public static string AssetPath(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", name);
}
