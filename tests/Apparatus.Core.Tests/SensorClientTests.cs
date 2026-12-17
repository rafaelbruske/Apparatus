using System.IO.Pipes;
using System.Text;
using Apparatus.Core.Sensors;
using Xunit;

namespace Apparatus.Core.Tests;

public class SensorClientTests
{
    private static async Task<TemperatureReading?> Ask(string answer)
    {
        string name = "Apparatus.Test." + Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var serving = Task.Run(async () =>
        {
            await server.WaitForConnectionAsync();
            await server.WriteAsync(Encoding.ASCII.GetBytes(answer));
            await server.FlushAsync();
        });
        var reading = await SensorClient.ReadAsync(name, connectMs: 5000);
        await serving;
        return reading;
    }

    [Fact]
    public async Task ReadsTheLineTheServiceSends() =>
        Assert.Equal(new TemperatureReading(61.5, 48), await Ask(SensorProtocol.Write(new TemperatureReading(61.5, 48))));

    [Fact]
    public async Task SomethingElseOnThePipe_GivesNothing() => Assert.Null(await Ask("hello\n"));

    [Fact]
    public async Task WithNobodyListening_GivesNothing() =>
        Assert.Null(await SensorClient.ReadAsync("Apparatus.Test." + Guid.NewGuid().ToString("N"), connectMs: 50));

    [Fact]
    public void State_FollowsWhatIsInstalledAndWhatCameWithTheApp()
    {
        var one = new Version(1, 0, 0, 0);
        var two = new Version(1, 1, 0, 0);

        Assert.Equal(SensorState.NotInstalled, SensorSetup.StateOf(false, null, one));
        Assert.Equal(SensorState.NotInstalled, SensorSetup.StateOf(true, null, one));
        Assert.Equal(SensorState.Installed, SensorSetup.StateOf(true, one, one));
        Assert.Equal(SensorState.Installed, SensorSetup.StateOf(true, two, one));
        Assert.Equal(SensorState.Installed, SensorSetup.StateOf(true, one, null));
        Assert.Equal(SensorState.Outdated, SensorSetup.StateOf(true, one, two));
        Assert.Equal(SensorState.NotShipped, SensorSetup.StateOf(false, null, null));
    }
}
