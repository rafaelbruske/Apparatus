using System.Numerics;
using Apparatus.Core.Extensions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Windows.Foundation;
using Windows.System;

namespace Apparatus.App;

/// <summary>
/// An extension command running "in the foreground": the launcher stays open, shows that it is running, then how it ended.
/// After a success it closes by itself; an error stays until it is dismissed.
/// </summary>
public sealed partial class LauncherWindow
{
    private const int MinRunningMs = 200;   // a quick command must still be seen to have run, not just flicker
    private const int SuccessMs = 1200;
    private const double RunMinDip = 140;
    private const float BadgeDip = 44;   // the size of the badge in the XAML

    private object? _run;   // identifies the run on screen; null when none is
    private double _runDip;

    private bool TryRunInForeground(ResultItemViewModel vm, string query, bool secondary)
    {
        if (vm.Result.Kind != Core.Search.ResultKind.Extension || _services.ExtensionRunner is not { } runner) return false;
        if (ExtPayload.FromJson(vm.Result.Payload) is not { } payload || !_services.Extensions.RunsInForeground(payload, secondary)) return false;

        _services.Search.RecordUse(query, vm.Result);
        _ = RunInForegroundAsync(runner, vm.Result.Title, payload, payload.ActionFor(secondary));
        return true;
    }

    private async Task RunInForegroundAsync(ExtensionRunner runner, string title, ExtPayload payload, ExtAction action)
    {
        _searchCts?.Cancel();   // a search still on its way would take the place of this screen
        var run = ShowRunning(title);

        var shortest = Task.Delay(MinRunningMs);
        var outcome = await runner.CallAsync(payload, action);
        await shortest;

        // The user may have closed the launcher, or typed something else, while it ran: then tell by notification.
        if (!ReferenceEquals(_run, run) || !IsLauncherVisible)
        {
            runner.Report(title, outcome);
            return;
        }

        ShowOutcome(title, outcome);
        if (!outcome.Ok) return;
        await Task.Delay(SuccessMs);
        if (ReferenceEquals(_run, run)) HideLauncher();
    }

    private object ShowRunning(string title)
    {
        HideHelp();
        var run = _run = new object();
        Items.Clear();
        ResultsList.Visibility = Visibility.Collapsed;
        Divider.Visibility = Footer.Visibility = RunPanel.Visibility = Visibility.Visible;
        RunSucceeded.Visibility = RunFailed.Visibility = Visibility.Collapsed;
        RunSpinner.IsActive = true;
        RunSpinner.Visibility = Visibility.Visible;
        RunTitle.Text = $"Executando {title}…";
        RunMessage.Visibility = Visibility.Collapsed;
        HintsText.Text = "Esc Fechar (o comando continua)";
        FitRunPanel();
        return run;
    }

    private void ShowOutcome(string title, ExtOutcome outcome)
    {
        RunSpinner.IsActive = false;
        RunSpinner.Visibility = Visibility.Collapsed;
        var badge = outcome.Ok ? RunSucceeded : RunFailed;
        badge.Visibility = Visibility.Visible;
        RunTitle.Text = outcome.Ok ? "Concluído" : "Não deu certo";
        RunMessage.Text = outcome.Message.Length > 0 ? outcome.Message : title;
        RunMessage.Visibility = Visibility.Visible;
        HintsText.Text = "Esc Fechar";
        FitRunPanel();
        Pop(badge);
    }

    private void FitRunPanel()
    {
        RunPanel.Measure(new Size(WidthDip, double.PositiveInfinity));
        _runDip = Math.Max(RunMinDip, RunPanel.DesiredSize.Height);
        ResizeToContent();
    }

    /// <summary>
    /// The badge grows into place, overshooting a little. The compositor animates it, not a XAML ScaleTransform: XAML would
    /// draw the badge at the size the animation starts with and stretch that small picture, blurred until the end. This way
    /// it is drawn once at full size and shown smaller.
    /// </summary>
    private static void Pop(UIElement badge)
    {
        var visual = ElementCompositionPreview.GetElementVisual(badge);
        var compositor = visual.Compositor;
        visual.CenterPoint = new Vector3(BadgeDip / 2, BadgeDip / 2, 0);

        var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.7f), new Vector2(0.3f, 1f));
        var grow = compositor.CreateVector3KeyFrameAnimation();
        grow.InsertKeyFrame(0f, new Vector3(0.3f, 0.3f, 1f));
        grow.InsertKeyFrame(0.65f, new Vector3(1.1f, 1.1f, 1f), ease);
        grow.InsertKeyFrame(1f, Vector3.One, ease);
        grow.Duration = TimeSpan.FromMilliseconds(320);
        visual.StartAnimation("Scale", grow);
    }

    private void HideRun()
    {
        _run = null;
        RunSpinner.IsActive = false;
        RunPanel.Visibility = Visibility.Collapsed;
    }

    /// <summary>While a run is on screen there is nothing to pick: Enter and the arrows do nothing and Esc closes. True when the key was used.</summary>
    private bool OnRunKeyDown(VirtualKey key)
    {
        if (_run is null) return false;
        switch (key)
        {
            case VirtualKey.Escape: HideLauncher(); return true;
            case VirtualKey.Enter or VirtualKey.Up or VirtualKey.Down or VirtualKey.Tab: return true;
            default: return false;
        }
    }
}
