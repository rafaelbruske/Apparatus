using Apparatus.Core;
using Apparatus.Core.Clipboard;
using Windows.ApplicationModel.DataTransfer;

namespace Apparatus.App;

/// <summary>Where everything Apparatus copies for the user goes through. Call it on the UI thread.</summary>
internal static class ClipboardWriter
{
    /// <summary>Puts the content on the clipboard, to stay there after Apparatus closes.</summary>
    /// <exception cref="ClipboardBusyException">Another program kept the clipboard to itself.</exception>
    public static async Task CopyAsync(DataPackage package)
    {
        // Each step is repeated on its own. When the content is already there and only Flush is refused (the usual case: other
        // programs read what was just copied), setting it again would call them back and start the dispute over.
        int refused = await ClipboardRetry.RunAsync(() => Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package));
        refused += await ClipboardRetry.RunAsync(Windows.ApplicationModel.DataTransfer.Clipboard.Flush);
        if (refused > 0) AppLog.Warn($"The clipboard was busy: copied after {refused} refused attempt(s)");
    }

    /// <inheritdoc cref="CopyAsync"/>
    public static Task CopyTextAsync(string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        return CopyAsync(package);
    }

    /// <summary>For the callers with nobody waiting for the result: a failure goes to the log and to a notification.</summary>
    public static async Task CopyTextOrNotifyAsync(string text, AppServices services)
    {
        try
        {
            await CopyTextAsync(text);
        }
        catch (Exception ex)
        {
            AppLog.Error("Copying text failed", ex);
            services.Host.ShowBalloon("Não foi possível copiar", ex.Message);
        }
    }
}
