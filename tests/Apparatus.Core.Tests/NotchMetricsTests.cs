using Apparatus.Core.Notch;
using Xunit;

namespace Apparatus.Core.Tests;

public class NotchMetricsTests
{
    [Theory]
    [InlineData(5, 10, 50)]
    [InlineData(20, 10, 100)]
    [InlineData(-1, 10, 0)]
    [InlineData(5, 0, 0)]
    public void Percent_StaysBetweenZeroAndAHundred(double part, double total, double expected) =>
        Assert.Equal(expected, NotchMetrics.Percent(part, total));

    [Fact]
    public void Cpu_NeedsTwoRecentReadings()
    {
        var cpu = new CpuSampler();

        Assert.Null(cpu.Next(100, 200, 100, 0));
        // 400 more of running time, 100 of it idle.
        Assert.Equal(75, cpu.Next(200, 500, 200, 1000));
        Assert.Null(cpu.Next(300, 900, 300, 1000 + NotchMetrics.StaleAfterMs + 1));
    }

    [Fact]
    public void Network_GivesBytesPerSecond_AndIgnoresATotalGoingDown()
    {
        var network = new NetworkSampler();

        Assert.Null(network.Next(1000, 500, 0));
        Assert.Equal((2000d, 1000d), network.Next(2000, 1000, 500));
        Assert.Equal((0d, 0d), network.Next(100, 50, 1500));
        Assert.Null(network.Next(5000, 5000, 1500 + NotchMetrics.StaleAfterMs + 1));
    }

    [Fact]
    public void Gpu_AddsTheProgramsOfAnEngine_AndTakesTheBusiestEngine()
    {
        var engines = new[]
        {
            ("pid_1_luid_0x0_0xA_phys_0_eng_0_engtype_3D", 20.0),
            ("pid_2_luid_0x0_0xA_phys_0_eng_0_engtype_3D", 15.0),
            ("pid_1_luid_0x0_0xA_phys_0_eng_1_engtype_VideoDecode", 30.0),
            ("something else", 90.0),
        };

        Assert.Equal(35, NotchMetrics.GpuLoad(engines));
    }

    [Fact]
    public void Gpu_WithNothingToRead_IsZero_AndNeverPassesAHundred()
    {
        Assert.Equal(0, NotchMetrics.GpuLoad(Array.Empty<(string, double)>()));
        Assert.Equal(100, NotchMetrics.GpuLoad(new[] { ("luid_a", 80.0), ("pid_2_luid_a", 70.0) }));
    }

    [Theory]
    [InlineData(0, "0 B/s")]
    [InlineData(1536, "1,5 KB/s")]
    [InlineData(3_145_728, "3 MB/s")]
    public void Rate_IsWrittenLikeASize(double speed, string expected) => Assert.Equal(expected, NotchFormat.Rate(speed));
}
