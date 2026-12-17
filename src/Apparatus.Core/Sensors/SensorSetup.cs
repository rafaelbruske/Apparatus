namespace Apparatus.Core.Sensors;

public enum SensorState
{
    /// <summary>This copy of Apparatus did not come with the temperature service.</summary>
    NotShipped,
    NotInstalled,
    Installed,
    /// <summary>Installed, but older than the one that came with this copy of Apparatus.</summary>
    Outdated,
}

public static class SensorSetup
{
    public static SensorState StateOf(bool serviceExists, Version? installed, Version? shipped)
    {
        // The service registered without its program (removed by hand) counts as not installed: installing again repairs it.
        if (serviceExists && installed is not null) return shipped is not null && installed < shipped ? SensorState.Outdated : SensorState.Installed;
        return shipped is null ? SensorState.NotShipped : SensorState.NotInstalled;
    }
}
