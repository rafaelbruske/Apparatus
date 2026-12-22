using Apparatus.Core.Settings;

namespace Apparatus.Core.Tests;

public sealed class UpdateScheduleTests : IDisposable
{
    private static readonly DateTime Last = new(2026, 1, 31, 12, 0, 0, DateTimeKind.Utc);
    private readonly string _dir = Directory.CreateTempSubdirectory("apparatus-schedule-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData(UpdateSchedule.Daily, 23, false)]
    [InlineData(UpdateSchedule.Daily, 24, true)]
    [InlineData(UpdateSchedule.Weekly, 24 * 6, false)]
    [InlineData(UpdateSchedule.Weekly, 24 * 7, true)]
    [InlineData(UpdateSchedule.Monthly, 24 * 27, false)]
    [InlineData(UpdateSchedule.Monthly, 24 * 28, true)]   // a month after 31 January is 28 February
    [InlineData("something else", 24, true)]
    public void IsDue_AfterThePeriod(string frequency, int hoursLater, bool due) =>
        Assert.Equal(due, UpdateSchedule.IsDue(Last, Last.AddHours(hoursLater), frequency));

    [Fact]
    public void IsDue_WhenThereWasNoCheckOrTheClockWentBack()
    {
        Assert.True(UpdateSchedule.IsDue(null, Last, UpdateSchedule.Monthly));
        Assert.True(UpdateSchedule.IsDue(Last, Last.AddDays(-1), UpdateSchedule.Monthly));
    }

    [Fact]
    public void TheTimeOfTheLastCheckIsKept()
    {
        var path = Path.Combine(_dir, "sub", "stamp.txt");
        Assert.Null(UpdateSchedule.ReadLast(path));

        UpdateSchedule.WriteLast(path, Last);
        Assert.Equal(Last, UpdateSchedule.ReadLast(path));

        File.WriteAllText(path, "garbage");
        Assert.Null(UpdateSchedule.ReadLast(path));
    }
}
