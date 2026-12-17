using Apparatus.Core.Notch;
using Xunit;

namespace Apparatus.Core.Tests;

public class NotchShutdownTests
{
    [Theory]
    [InlineData("30", 30)]
    [InlineData(" 45 min ", 45)]
    [InlineData("90m", 90)]
    [InlineData("2 minutos", 2)]
    [InlineData("1h", 60)]
    [InlineData("1h30", 90)]
    [InlineData("1 hora 15 min", 75)]
    [InlineData("2h5", 125)]
    [InlineData("1:30", 90)]
    [InlineData("0:45", 45)]
    [InlineData("24:00", 1440)]
    [InlineData("24h", 1440)]
    [InlineData("1440", 1440)]
    public void ADuration_IsUnderstoodInTheWaysPeopleWriteIt(string text, int minutes)
    {
        Assert.True(ShutdownPlan.TryParseDuration(text, out var duration));
        Assert.Equal(TimeSpan.FromMinutes(minutes), duration);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("1441")]
    [InlineData("25h")]
    [InlineData("1:75")]
    [InlineData("17:30:00")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("30 horas e meia")]
    public void ADurationThatMakesNoSense_IsRefused(string? text) => Assert.False(ShutdownPlan.TryParseDuration(text, out _));

    [Theory]
    [InlineData("17:30", 17, 30)]
    [InlineData("17h30", 17, 30)]
    [InlineData("17h", 17, 0)]
    [InlineData("17", 17, 0)]
    [InlineData("9:05", 9, 5)]
    [InlineData("23:59", 23, 59)]
    public void ATimeOfDay_IsToday_WhenItHasNotComeYet(string text, int hour, int minute)
    {
        var now = new DateTime(2026, 12, 17, 9, 0, 0);

        Assert.True(ShutdownPlan.TryParseClock(text, now, out var at));
        Assert.Equal(new DateTime(2026, 12, 17, hour, minute, 0), at);
    }

    [Fact]
    public void ATimeOfDay_ThatHasPassed_MeansTomorrow()
    {
        var now = new DateTime(2026, 12, 31, 18, 0, 0);

        Assert.True(ShutdownPlan.TryParseClock("17:30", now, out var at));
        Assert.Equal(new DateTime(2027, 1, 1, 17, 30, 0), at);
        Assert.True(ShutdownPlan.TryParseClock("18:00", now, out at));   // this very minute has begun: it is the next one
        Assert.Equal(new DateTime(2027, 1, 1, 18, 0, 0), at);
    }

    [Theory]
    [InlineData("24:00")]
    [InlineData("12:60")]
    [InlineData("12:5")]
    [InlineData("12:")]
    [InlineData("12h5")]
    [InlineData("")]
    [InlineData("meio-dia")]
    [InlineData("1730")]
    public void ATimeOfDayThatDoesNotExist_IsRefused(string text) => Assert.False(ShutdownPlan.TryParseClock(text, new DateTime(2026, 12, 17, 9, 0, 0), out _));

    [Fact]
    public void TheSecondsGivenToWindows_AreWholeAndNeverShort()
    {
        var now = new DateTime(2026, 12, 17, 9, 0, 0);

        Assert.Equal(1800, ShutdownPlan.Seconds(now, now.AddMinutes(30)));
        Assert.Equal(2, ShutdownPlan.Seconds(now, now.AddSeconds(1.2)));
        Assert.Equal(1, ShutdownPlan.Seconds(now, now));
    }

    [Fact]
    public void TheTimeLeftAndTheTimeOfDay_AreWrittenForTheCard()
    {
        Assert.Equal("29 min 12 s", ShutdownPlan.Remaining(TimeSpan.FromSeconds(29 * 60 + 12)));
        Assert.Equal("1 h 05 min", ShutdownPlan.Remaining(TimeSpan.FromMinutes(65)));
        Assert.Equal("45 s", ShutdownPlan.Remaining(TimeSpan.FromSeconds(45)));
        Assert.Equal("0 s", ShutdownPlan.Remaining(TimeSpan.FromSeconds(-3)));

        var now = new DateTime(2026, 12, 17, 9, 0, 0);
        Assert.Equal("às 17:30", ShutdownPlan.At(new DateTime(2026, 12, 17, 17, 30, 0), now));
        Assert.Equal("amanhã às 07:05", ShutdownPlan.At(new DateTime(2026, 12, 18, 7, 5, 0), now));
    }

    // ------------------------------------------------------------------------ the notice before it

    [Fact]
    public void TheNotice_GoesRoundTheChoices_AndIsOnlyKeptWhileItIsStillAhead()
    {
        Assert.Equal(1, ShutdownPlan.NextWarn(0));
        Assert.Equal(0, ShutdownPlan.NextWarn(15));
        Assert.Equal(0, ShutdownPlan.NextWarn(7));   // not one of the choices: starts over
        Assert.Equal("Sem aviso", ShutdownPlan.WarnText(0));
        Assert.Equal("Aviso 5 min antes", ShutdownPlan.WarnText(5));

        var now = new DateTime(2026, 12, 17, 9, 0, 0);
        Assert.Equal(5, ShutdownPlan.WarnThatFits(5, now, now.AddMinutes(30)));
        Assert.Equal(5, ShutdownPlan.WarnThatFits(5, now, now.AddMinutes(5).AddSeconds(1)));
        Assert.Equal(0, ShutdownPlan.WarnThatFits(5, now, now.AddMinutes(5)));   // it would come the moment it is scheduled
        Assert.Equal(0, ShutdownPlan.WarnThatFits(15, now, now.AddMinutes(10)));
        Assert.Equal(0, ShutdownPlan.WarnThatFits(0, now, now.AddHours(2)));
    }

    [Fact]
    public void TheNoticeTime_IsFoundAgainAfterARestart_UntilItPasses()
    {
        string file = TempFile();
        var at = new DateTime(2026, 12, 17, 20, 0, 0, DateTimeKind.Utc);
        try
        {
            new NotchShutdownStore(file).Set(at, 5);

            var again = new NotchShutdownStore(file);
            Assert.Equal(5, again.Warn);
            Assert.Equal(at.AddMinutes(-5), again.WarnAt(at.AddHours(-1)));
            Assert.Null(again.WarnAt(at.AddMinutes(-5)));   // already given (or missed while closed): never twice
            Assert.Null(again.WarnAt(at.AddMinutes(-1)));
            Assert.Equal(at, again.Pending(at.AddMinutes(-1)));   // the shutdown itself is still waiting
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void WithoutANotice_ThereIsNoNoticeTime_AndTheChoiceSurvivesTheShutdown()
    {
        string file = TempFile();
        var at = new DateTime(2026, 12, 17, 20, 0, 0, DateTimeKind.Utc);
        try
        {
            var store = new NotchShutdownStore(file);
            store.Set(at);
            Assert.Null(store.WarnAt(at.AddHours(-1)));

            store.Set(at, 10);
            store.Preferred = 10;
            store.Clear();
            Assert.Equal(0, store.Warn);   // nothing scheduled, nothing to warn about
            Assert.Null(store.WarnAt(at.AddHours(-1)));
            Assert.Equal(10, new NotchShutdownStore(file).Preferred);   // but the choice is offered again

            store.Preferred = 0;
            Assert.False(File.Exists(file));   // nothing left worth keeping
            store.Preferred = 7;   // not one of the choices
            Assert.Equal(0, store.Preferred);
        }
        finally { File.Delete(file); }
    }

    // ------------------------------------------------------------------------ what was scheduled

    private static string TempFile() => Path.Combine(Path.GetTempPath(), "apparatus-shutdown-" + Guid.NewGuid().ToString("N") + ".json");

    [Fact]
    public void WhatWasScheduled_IsFoundAgain_UntilItsTime()
    {
        string file = TempFile();
        var at = new DateTime(2026, 12, 17, 20, 0, 0, DateTimeKind.Utc);
        try
        {
            new NotchShutdownStore(file).Set(at);

            var again = new NotchShutdownStore(file);
            Assert.Equal(at, again.Pending(at.AddHours(-1)));
            Assert.Null(again.Pending(at));   // the time came: nothing is waiting any more
            Assert.Null(new NotchShutdownStore(file).Pending(at.AddHours(-1)));   // and that was written down
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Clearing_ForgetsIt_AndNothingBreaksWithoutAFileOrWithADamagedOne()
    {
        string file = TempFile();
        try
        {
            var store = new NotchShutdownStore(file);
            Assert.Null(store.Pending(DateTime.UtcNow));
            store.Clear();   // nothing to clear

            store.Set(DateTime.UtcNow.AddHours(1));
            store.Clear();
            Assert.Null(new NotchShutdownStore(file).Pending(DateTime.UtcNow));

            File.WriteAllText(file, "not json {");
            Assert.Null(new NotchShutdownStore(file).Pending(DateTime.UtcNow));
        }
        finally { File.Delete(file); }
    }
}
