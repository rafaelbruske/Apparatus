using Apparatus.Core;
using Apparatus.Core.Start;
using Apparatus.Native;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Apparatus.App;

public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Must come first: when the installer or updater starts this program with one of its hooks (install, update, uninstall)
        // Velopack runs it and exits; on an ordinary start it does nothing.
        Velopack.VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ =>
            {
                // The start-up entry must not outlive the program. Settings and data in %LOCALAPPDATA%\Apparatus are left alone.
                try { AutoStart.Set(false); } catch (Exception) { /* nothing more to do while uninstalling */ }
                // Print Screen goes back to Windows if the screen capture had taken it. Before the service below: that one waits for the
                // user's permission, and Velopack gives the whole hook only a short time.
                try { new TweakService(new RegistryTweakStore(), AppPaths.TweakBackupFile).RestoreInternal(); }
                catch (Exception) { /* same: the uninstall goes on */ }
                // The temperature service, if it was ever switched on, goes too (Windows asks for permission to remove it).
                NotchTemperatures.RemoveForUninstall();
            })
            .Run();

        WinRT.ComWrappersSupport.InitializeComWrappers();

        using var instance = SingleInstance.Acquire();
        if (!instance.IsFirst)
        {
            // Already running: ask that instance to show the launcher, then leave.
            instance.SignalFirstInstance();
            return 0;
        }

        AppLog.Initialize(AppPaths.LogsDirectory);
        AppLog.Info($"Apparatus {typeof(Program).Assembly.GetName().Version?.ToString(3)} starting (args: {string.Join(' ', args)})");

        Application.Start(_ =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App(instance, args);
        });
        return 0;
    }
}
