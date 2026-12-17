using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace Apparatus.Core.Sensors;

/// <summary>Asks the temperature service for one reading.</summary>
public static class SensorClient
{
    /// <summary>
    /// Null when nothing answers: the service is not running (yet), or what answered was not a reading. The first answer after the
    /// service starts takes a while, since it has to look the hardware up.
    /// </summary>
    public static async Task<TemperatureReading?> ReadAsync(string pipeName = SensorProtocol.PipeName, int connectMs = 300, int readMs = 5000)
    {
        try
        {
            // Identification: whoever is behind the name may learn who is asking, never act as them.
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.In, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(connectMs);
            using var timeout = new CancellationTokenSource(readMs);
            var buffer = new byte[SensorProtocol.MaxBytes];
            int total = 0;
            while (total < buffer.Length)
            {
                int read = await pipe.ReadAsync(buffer.AsMemory(total), timeout.Token);
                if (read == 0) break;
                total += read;
                if (buffer[total - 1] == (byte)'\n') break;
            }
            return SensorProtocol.Read(Encoding.ASCII.GetString(buffer, 0, total));
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
