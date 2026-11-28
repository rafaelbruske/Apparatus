using System.Runtime.InteropServices;
using Apparatus.Core.Clipboard;

namespace Apparatus.Core.Tests;

public class ClipboardRetryTests
{
    private const int CantOpen = unchecked((int)0x800401D0);

    private readonly List<TimeSpan> _waited = new();

    private Task Wait(TimeSpan pause)
    {
        _waited.Add(pause);
        return Task.CompletedTask;
    }

    /// <summary>A write the clipboard refuses the first <paramref name="refusals"/> times.</summary>
    private static Action Refusing(int refusals, Action? attempted = null, int code = CantOpen)
    {
        int calls = 0;
        return () =>
        {
            attempted?.Invoke();
            if (calls++ < refusals) throw new COMException("refused", code);
        };
    }

    [Fact]
    public async Task WhenTheClipboardIsFree_ItWritesOnce_WithoutWaiting()
    {
        int attempts = 0;
        Assert.Equal(0, await ClipboardRetry.RunAsync(Refusing(0, () => attempts++), Wait));
        Assert.Equal(1, attempts);
        Assert.Empty(_waited);
    }

    [Fact]
    public async Task WhileTheClipboardIsBusy_ItWaitsAndTriesAgain()
    {
        int attempts = 0;
        Assert.Equal(3, await ClipboardRetry.RunAsync(Refusing(3, () => attempts++), Wait));
        Assert.Equal(4, attempts);
        Assert.Equal(ClipboardRetry.Pauses.Take(3), _waited);
    }

    [Fact]
    public async Task TheLastAttempt_StillCounts()
    {
        int refusals = ClipboardRetry.Pauses.Count;
        Assert.Equal(refusals, await ClipboardRetry.RunAsync(Refusing(refusals), Wait));
    }

    [Fact]
    public async Task WhenItNeverFrees_ItGivesUp_SayingWhy()
    {
        int attempts = 0;
        var error = await Assert.ThrowsAsync<ClipboardBusyException>(
            () => ClipboardRetry.RunAsync(Refusing(int.MaxValue, () => attempts++), Wait));

        Assert.Equal(ClipboardRetry.Pauses.Count + 1, attempts);
        Assert.Equal(ClipboardRetry.Pauses, _waited);
        Assert.Contains("ocupada por outro programa", error.Message);
        Assert.Equal(CantOpen, Assert.IsType<COMException>(error.InnerException).HResult);
    }

    [Fact]
    public async Task AnyOtherFailure_IsNotRepeated()
    {
        int attempts = 0;
        const int badData = unchecked((int)0x800401D3);
        await Assert.ThrowsAsync<COMException>(() => ClipboardRetry.RunAsync(Refusing(1, () => attempts++, badData), Wait));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ClipboardRetry.RunAsync(() => throw new InvalidOperationException(), Wait));
        Assert.Equal(1, attempts);
        Assert.Empty(_waited);
    }

    [Fact]
    public void ThePauses_AddUpToAboutASecond()
    {
        double total = ClipboardRetry.Pauses.Sum(p => p.TotalMilliseconds);
        Assert.InRange(total, 800, 1500);
    }
}
