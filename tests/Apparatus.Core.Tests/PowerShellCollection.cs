using System.Diagnostics;

namespace Apparatus.Core.Tests;

/// <summary>
/// The test classes that start a real Windows PowerShell. They run one at a time, after all the other tests, and only once
/// PowerShell has been started a first time: on a fresh build machine that start can take longer than any extension is given
/// to answer, and several of them side by side with the rest of the tests are slower still.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PowerShellCollection : ICollectionFixture<PowerShellWarmUp>
{
    public const string Name = "PowerShell";
}

public sealed class PowerShellWarmUp
{
    /// <summary>For tests about what an extension answers, not how fast. It is the longest limit a manifest accepts.</summary>
    public const int AnswerLimitMs = 30000;

    /// <summary>Starts PowerShell and uses the kind of commands the extensions use, so their modules are already known.</summary>
    public PowerShellWarmUp()
    {
        var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[]
        {
            "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
            "$null = ConvertTo-Json (ConvertFrom-Json '[1]'); $null = New-Object System.Text.UTF8Encoding($false); " +
            "$null = Get-Process -Id $PID | Where-Object { $_ } | Sort-Object Id | Select-Object -First 1; " +
            "$null = Test-Path (Join-Path $env:SystemRoot 'System32'); $null = Get-Date",
        }) start.ArgumentList.Add(arg);

        using var process = Process.Start(start)!;
        // Not an error if it is still not done: the tests that follow say what does not answer.
        if (!process.WaitForExit(TimeSpan.FromMinutes(3))) process.Kill(entireProcessTree: true);
    }
}
