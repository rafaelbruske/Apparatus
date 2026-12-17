using System.Reflection;
using System.Security.Principal;
using System.ServiceProcess;
using Apparatus.Core.Sensors;
using Apparatus.Sensors;

[assembly: AssemblyFileVersion(SensorProtocol.Revision)]

// --install <sid> / --uninstall : run elevated, started by the app after the user agrees to the prompt of Windows.
// --service <sid>                : how Windows starts the service; <sid> is the person who may read it.
// --console                      : serves the person running it, without rights, for checking the reading and the pipe.
switch (args)
{
    case ["--install", var sid]:
        return Setup.Install(sid);
    case ["--uninstall"]:
        return Setup.Uninstall();
    case ["--service", var sid] when SensorProtocol.IsUserSid(sid):
        ServiceBase.Run(new SensorService(sid));
        return 0;
    case ["--console"]:
        using (var identity = WindowsIdentity.GetCurrent())
            await new SensorServer(identity.User!.Value).RunAsync(CancellationToken.None);
        return 0;
    default:
        return 2;
}
