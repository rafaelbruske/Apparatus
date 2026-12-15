using Apparatus.Core.Notch;

namespace Apparatus.Core.Tests;

public class CountdownTimerTests
{
    private static readonly DateTime T0 = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void StartsStopped_AtTheFullDuration()
    {
        var t = new CountdownTimer(25);

        Assert.False(t.IsRunning);
        Assert.Equal("25:00", t.Text(T0));
        Assert.Equal(TimeSpan.FromMinutes(25), t.Remaining(T0.AddHours(3)));   // stopped: time passing changes nothing
    }

    [Fact]
    public void CountsDown_WhileRunning()
    {
        var t = new CountdownTimer(25);
        t.Start(T0);

        Assert.True(t.IsRunning);
        Assert.Equal("24:30", t.Text(T0.AddSeconds(30)));
        Assert.Equal("20:00", t.Text(T0.AddMinutes(5)));
    }

    [Fact]
    public void Pause_KeepsWhatIsLeft_AndStartContinuesFromThere()
    {
        var t = new CountdownTimer(10);
        t.Start(T0);
        t.Pause(T0.AddMinutes(3));

        Assert.Equal("07:00", t.Text(T0.AddHours(1)));

        t.Start(T0.AddHours(1));
        Assert.Equal("06:00", t.Text(T0.AddHours(1).AddMinutes(1)));
    }

    [Fact]
    public void Toggle_StartsAndPauses()
    {
        var t = new CountdownTimer(5);
        t.Toggle(T0);
        Assert.True(t.IsRunning);
        t.Toggle(T0.AddSeconds(10));
        Assert.False(t.IsRunning);
    }

    [Fact]
    public void Reset_GoesBackToTheFullDuration_Stopped()
    {
        var t = new CountdownTimer(5);
        t.Start(T0);
        t.Reset();

        Assert.False(t.IsRunning);
        Assert.Equal("05:00", t.Text(T0.AddMinutes(2)));
    }

    [Fact]
    public void ReachingZero_IsReportedOnce_AndTheTimerStopsAtZero()
    {
        var t = new CountdownTimer(1);
        t.Start(T0);

        Assert.False(t.TakeFinished(T0.AddSeconds(59)));
        Assert.True(t.TakeFinished(T0.AddSeconds(60)));
        Assert.False(t.TakeFinished(T0.AddSeconds(61)));

        Assert.False(t.IsRunning);
        Assert.True(t.IsFinished);
        Assert.Equal("00:00", t.Text(T0.AddMinutes(10)));
    }

    [Fact]
    public void StartingAFinishedTimer_BeginsAgainFromTheFullDuration()
    {
        var t = new CountdownTimer(2);
        t.Start(T0);
        Assert.True(t.TakeFinished(T0.AddMinutes(2)));

        t.Start(T0.AddMinutes(5));

        Assert.False(t.IsFinished);
        Assert.Equal("02:00", t.Text(T0.AddMinutes(5)));
    }

    [Fact]
    public void ShowsZeroOnlyWhenItIsOver_NotWhenLessThanASecondIsLeft()
    {
        var t = new CountdownTimer(1);
        t.Start(T0);

        Assert.Equal("00:01", t.Text(T0.AddMilliseconds(59_500)));
        Assert.Equal("00:00", t.Text(T0.AddSeconds(60)));
    }

    [Fact]
    public void AnHourOrMore_ShowsHours()
    {
        var t = new CountdownTimer(90);
        Assert.Equal("1:30:00", t.Text(T0));
    }

    [Fact]
    public void AdjustMinutes_WhileStopped_ChangesTheDurationAndWhatIsShown()
    {
        var t = new CountdownTimer(25);

        t.AdjustMinutes(+5, T0);
        Assert.Equal("30:00", t.Text(T0));

        t.AdjustMinutes(-10, T0);
        Assert.Equal("20:00", t.Text(T0));
        Assert.Equal(TimeSpan.FromMinutes(20), t.Duration);
    }

    [Fact]
    public void AdjustMinutes_WhileRunning_AddsToWhatIsCounting()
    {
        var t = new CountdownTimer(10);
        t.Start(T0);

        t.AdjustMinutes(+1, T0.AddMinutes(4));   // 6 min were left; now 7

        Assert.True(t.IsRunning);
        Assert.Equal("07:00", t.Text(T0.AddMinutes(4)));
        Assert.Equal("06:00", t.Text(T0.AddMinutes(5)));
    }

    [Fact]
    public void AdjustMinutes_StaysBetweenOneMinuteAndTheMaximum()
    {
        var t = new CountdownTimer(5);

        t.AdjustMinutes(-100, T0);
        Assert.Equal(TimeSpan.FromMinutes(1), t.Duration);

        t.AdjustMinutes(+5000, T0);
        Assert.Equal(TimeSpan.FromMinutes(CountdownTimer.MaxMinutes), t.Duration);
    }

    [Fact]
    public void AdjustMinutes_AtTheLimit_DoesNotRestartTheCount()
    {
        var t = new CountdownTimer(1);
        t.Start(T0);

        t.AdjustMinutes(-1, T0.AddSeconds(20));   // already at the minimum: nothing changes

        Assert.Equal("00:40", t.Text(T0.AddSeconds(20)));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-4, 1)]
    [InlineData(25, 25)]
    [InlineData(5000, CountdownTimer.MaxMinutes)]
    public void TheConstructor_KeepsTheDurationInsideTheLimits(int given, int expected) =>
        Assert.Equal(TimeSpan.FromMinutes(expected), new CountdownTimer(given).Duration);
}
