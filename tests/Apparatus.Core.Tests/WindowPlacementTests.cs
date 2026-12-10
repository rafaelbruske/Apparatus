using Apparatus.Core.Actions;

namespace Apparatus.Core.Tests;

public class WindowPlacementTests
{
    [Fact]
    public void ANewStep_AsksForNoPlacement()
    {
        var step = StepCatalog.NewStep(StepKind.OpenApp);

        Assert.True(WindowPlacement.Of(step).IsNone);
        Assert.False(step.Args.ContainsKey(WindowPlacement.MonitorKey));
        Assert.False(step.Args.ContainsKey(WindowPlacement.PositionKey));
    }

    [Theory]
    [InlineData("2", "left-half", "Abrir Paint (monitor 2, metade esquerda)")]
    [InlineData("1", "", "Abrir Paint (monitor 1)")]
    [InlineData("", "maximize", "Abrir Paint (maximizada)")]
    [InlineData("", "", "Abrir Paint")]
    public void TheListOfSteps_SaysWhereTheWindowGoes(string monitor, string position, string expected)
    {
        var step = ActionStep.Create(StepKind.OpenApp, ("target", "mspaint.exe"), ("name", "Paint"), ("monitor", monitor), ("position", position));

        Assert.Equal(expected, StepCatalog.Summarize(step));
    }

    [Theory]
    [InlineData("monitor", "9")]
    [InlineData("position", "upside-down")]
    public void AnUnknownChoice_IsRefused(string key, string value)
    {
        var step = ActionStep.Create(StepKind.OpenApp, ("target", "mspaint.exe"), (key, value));

        Assert.NotNull(StepCatalog.Validate(step));
    }

    [Fact]
    public void TheMonitors_AreNumberedFromThePrimary_ThenLeftToRight()
    {
        var monitors = new[] { (Name: "esquerda", Primary: false, Left: -1920), (Name: "direita", Primary: false, Left: 1920), (Name: "principal", Primary: true, Left: 0) };

        var numbered = WindowPlacement.NumberMonitors(monitors, m => m.Primary, m => m.Left, _ => 0);

        Assert.Equal(new[] { "principal", "esquerda", "direita" }, numbered.Select(m => m.Name));
    }
}

public class LaunchedWindowTests
{
    private const nint Browser = 1, App = 2, Splash = 3, Other = 4;
    private static readonly HashSet<nint> Before = new() { Browser };
    private static readonly WindowCandidate BrowserWindow = new(Browser, 10, "firefox", true);

    private static WindowCandidate Window(nint handle, int pid, string name, bool resizable = true) => new(handle, pid, name, resizable);

    private static nint? Pick(WindowCandidate[] now, nint foreground, double seconds, int? pid = 20, string? name = "paint") =>
        LaunchedWindow.Pick(now, Before, foreground, Browser, pid, name, TimeSpan.FromSeconds(seconds));

    [Theory]
    [InlineData("mspaint.exe", "mspaint")]
    [InlineData(@"C:\Programas\Notepad++\notepad++.exe", "notepad++")]
    [InlineData(@"shell:AppsFolder\{6D809377-6AF0-444B-8957-A3773F02200E}\Notepad++\notepad++.exe", "notepad++")]
    [InlineData(@"shell:AppsFolder\Microsoft.Paint_8wekyb3d8bbwe!App", null)]
    [InlineData(@"C:\Atalhos\jogo.lnk", null)]
    public void TheProcessName_ComesFromTheTargetWhenItIsAProgram(string target, string? expected) =>
        Assert.Equal(expected, LaunchedWindow.ProcessNameOf(target));

    [Fact]
    public void NothingNewYet_Waits() => Assert.Null(Pick(new[] { BrowserWindow }, Browser, 0.5));

    [Fact]
    public void ANewWindowOfTheProcessStarted_IsTaken() =>
        Assert.Equal(App, Pick(new[] { BrowserWindow, Window(App, 20, "paint") }, Browser, 0.5));

    [Fact]
    public void ItsWindow_WinsOverAnotherThatAppearedAtTheSameTime() =>
        Assert.Equal(App, Pick(new[] { BrowserWindow, Window(Other, 30, "teams"), Window(App, 99, "Paint") }, Other, 0.5));

    [Fact]
    public void AStoreApplication_IsTheNewWindowThatTookTheFocus() =>
        Assert.Equal(App, Pick(new[] { BrowserWindow, Window(App, 40, "ApplicationFrameHost") }, App, 0.5, pid: null, name: null));

    [Fact]
    public void AnUnrelatedWindowInTheBackground_IsNotTakenAtOnce_ButIsAfterAWhile()
    {
        var now = new[] { BrowserWindow, Window(Other, 30, "teams") };

        Assert.Null(Pick(now, Browser, 1));
        Assert.Equal(Other, Pick(now, Browser, 6));
    }

    [Fact]
    public void ASplashScreen_IsPassedOverForTheRealWindow()
    {
        var splash = Window(Splash, 20, "paint", resizable: false);

        Assert.Null(Pick(new[] { BrowserWindow, splash }, Splash, 1));
        Assert.Equal(App, Pick(new[] { BrowserWindow, splash, Window(App, 20, "paint") }, App, 3));
    }

    [Fact]
    public void AnApplicationWithOnlyAFixedSizeWindow_IsStillTakenAfterAWhile() =>
        Assert.Equal(Splash, Pick(new[] { BrowserWindow, Window(Splash, 20, "paint", resizable: false) }, Splash, 6));

    [Fact]
    public void AnApplicationAlreadyOpen_HasItsWindowUsedAfterAMoment()
    {
        var open = Window(App, 77, "paint");
        var before = new HashSet<nint> { Browser, App };
        nint? At(double seconds) => LaunchedWindow.Pick(new[] { BrowserWindow, open }, before, Browser, Browser, 20, "paint", TimeSpan.FromSeconds(seconds));

        Assert.Null(At(1));            // a second window may still be coming
        Assert.Equal(App, At(3));
    }

    [Fact]
    public void AnApplicationAlreadyOpenUnderAnotherName_IsTheOneBroughtToTheFront()
    {
        var before = new HashSet<nint> { Browser, App };
        var now = new[] { BrowserWindow, Window(App, 77, "Discord") };

        Assert.Equal(App, LaunchedWindow.Pick(now, before, App, Browser, 20, "Update", TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public void WhenNothingHappens_TheWindowInFrontIsLeftAlone() => Assert.Null(Pick(new[] { BrowserWindow }, Browser, 15));
}
