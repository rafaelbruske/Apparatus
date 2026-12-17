using Apparatus.Core.Sensors;
using Xunit;

namespace Apparatus.Core.Tests;

public class SensorProtocolTests
{
    [Fact]
    public void OnlyAFolderNamedByTheUninstaller_IsClearedAwayByTheRemovalCopy()
    {
        string name = SensorProtocol.NewRemovalFolderName();
        string temp = Path.Combine(Path.GetTempPath(), name);

        Assert.True(SensorProtocol.IsRemovalFolder(temp));
        Assert.True(SensorProtocol.IsRemovalFolder(temp + Path.DirectorySeparatorChar));
        Assert.NotEqual(name, SensorProtocol.NewRemovalFolderName());

        Assert.False(SensorProtocol.IsRemovalFolder(null));
        Assert.False(SensorProtocol.IsRemovalFolder(""));
        Assert.False(SensorProtocol.IsRemovalFolder(Path.GetTempPath()));
        Assert.False(SensorProtocol.IsRemovalFolder(@"C:\Program Files\Apparatus Sensors"));
        Assert.False(SensorProtocol.IsRemovalFolder(@"C:\Users\x\Documents"));
        Assert.False(SensorProtocol.IsRemovalFolder(Path.Combine(Path.GetTempPath(), SensorProtocol.RemovalFolderPrefix)));
        Assert.False(SensorProtocol.IsRemovalFolder(Path.Combine(Path.GetTempPath(), SensorProtocol.RemovalFolderPrefix + "abc")));
        Assert.False(SensorProtocol.IsRemovalFolder(Path.Combine(Path.GetTempPath(), SensorProtocol.RemovalFolderPrefix + new string('G', 32))));
    }

    [Fact]
    public void AReading_GoesAndComesBack()
    {
        var line = SensorProtocol.Write(new TemperatureReading(54.26, null));

        Assert.Equal("{\"cpu\":54.3,\"gpu\":null}\n", line);
        Assert.Equal(new TemperatureReading(54.3, null), SensorProtocol.Read(line));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    public void Read_OfSomethingElse_IsNull(string? text) => Assert.Null(SensorProtocol.Read(text));

    [Fact]
    public void Read_DropsWhatNoChipCouldSay_AndIgnoresATooLongAnswer()
    {
        Assert.Equal(new TemperatureReading(null, null), SensorProtocol.Read("{\"cpu\":9000,\"gpu\":\"70\"}"));
        Assert.Equal(new TemperatureReading(null, null), SensorProtocol.Read("{\"cpu\":-3,\"gpu\":0}"));
        Assert.Null(SensorProtocol.Read("{\"cpu\":50}" + new string(' ', SensorProtocol.MaxBytes)));
    }

    [Theory]
    [InlineData("S-1-5-21-1111111111-2222222222-3333333333-1001", true)]
    [InlineData("S-1-12-1-1111111111-2222222222-3333333333-4444444444", true)]
    [InlineData("S-1-5-18", false)]
    [InlineData("S-1-1-0", false)]
    [InlineData("S-1-5-21-1-2-3-1001)(A;;GA;;;WD", false)]
    [InlineData("S-1-5-21-1-2-3-1001\n", false)]
    [InlineData(null, false)]
    public void OnlyAPersonsAccountIsAccepted(string? sid, bool accepted) => Assert.Equal(accepted, SensorProtocol.IsUserSid(sid));

    [Fact]
    public void ServiceSecurity_LetsThePersonStartAndSeeIt_AndNothingMore()
    {
        const string sid = "S-1-5-21-1-2-3-1001";

        Assert.EndsWith("(A;;LCRP;;;" + sid + ")", SensorProtocol.ServiceSecurity(sid));
        Assert.Throws<ArgumentException>(() => SensorProtocol.ServiceSecurity("S-1-1-0"));
    }

    [Fact]
    public void Cpu_TakesTheMakersFigure_NotADistanceOrTheHottestCore()
    {
        var intel = new (string, float?)[] { ("CPU Core #1", 71), ("CPU Package", 62), ("CPU Core #1 Distance to TjMax", 99) };
        var amd = new (string, float?)[] { ("CCD1 (Tdie)", 48), ("Core (Tctl/Tdie)", 55.5f) };

        Assert.Equal(62, TemperaturePick.Cpu(intel));
        Assert.Equal(55.5, TemperaturePick.Cpu(amd));
    }

    [Fact]
    public void WithoutAKnownName_TheHottestPlausibleSensorIsUsed()
    {
        var sensors = new (string, float?)[] { ("A", 40), ("B", 61), ("C", null), ("D", 255), ("E Distance", 90) };

        Assert.Equal(61, TemperaturePick.Gpu(sensors));
        Assert.Null(TemperaturePick.Gpu(new (string, float?)[] { ("A", 0) }));
        Assert.Null(TemperaturePick.Cpu(Array.Empty<(string, float?)>()));
    }
}
