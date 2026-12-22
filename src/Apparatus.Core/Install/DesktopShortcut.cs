namespace Apparatus.Core.Install;

/// <summary>
/// The optional shortcut on the desktop. The installer does not create it (see build/release.ps1): the user asks for it, and it is a
/// copy of the Start menu shortcut the installer made, so it has the same target, icon and application id. Velopack keeps shortcuts
/// that point into the installation up to date and removes them on uninstall, so this one needs no care of its own.
/// </summary>
public sealed class DesktopShortcut
{
    private const string FileName = "Apparatus.lnk";

    private readonly string _source;
    private readonly string _target;

    public DesktopShortcut(string startMenuFolder, string desktopFolder)
    {
        _source = Path.Combine(startMenuFolder, FileName);
        _target = Path.Combine(desktopFolder, FileName);
    }

    public static DesktopShortcut ForCurrentUser() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));

    public bool Exists => File.Exists(_target);

    /// <summary>Puts the shortcut on the desktop. False when there is no Start menu shortcut to copy, or Windows refuses the write.</summary>
    public bool TryCreate()
    {
        try
        {
            if (Exists) return true;
            if (!File.Exists(_source)) return false;
            File.Copy(_source, _target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Creating the desktop shortcut failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>Takes the shortcut off the desktop. True when it is not there afterwards.</summary>
    public bool TryRemove()
    {
        try
        {
            File.Delete(_target);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Removing the desktop shortcut failed: {ex.Message}");
            return false;
        }
    }
}
