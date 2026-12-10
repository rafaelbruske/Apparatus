using Apparatus.Core.Actions;

namespace Apparatus.Core.Tests;

public class DisplayStepTests
{
    private static ActionStep Step(string monitor, string resolution, string scale) =>
        ActionStep.Create(StepKind.Display, ("monitor", monitor), ("resolution", resolution), ("scale", scale));

    [Fact]
    public void ANewStep_BringsThePrimaryMonitorBackToNormal()
    {
        var request = DisplayRequest.Of(StepCatalog.NewStep(StepKind.Display));

        Assert.Equal(new DisplayRequest(1, DisplayRequest.Normal, DisplayRequest.Keep), request);
        Assert.Null(StepCatalog.Validate(StepCatalog.NewStep(StepKind.Display)));
    }

    [Theory]
    [InlineData("1", "1024x768", "100", "Monitor 1: 1024 × 768, escala 100%")]
    [InlineData("1", "normal", "keep", "Monitor 1: resolução normal")]
    [InlineData("2", "keep", "recommended", "Monitor 2: escala recomendada")]
    [InlineData("2", "1366x768", "keep", "Monitor 2: 1366 × 768")]
    public void TheListOfSteps_SaysWhatChanges(string monitor, string resolution, string scale, string expected) =>
        Assert.Equal(expected, StepCatalog.Summarize(Step(monitor, resolution, scale)));

    [Fact]
    public void AStepThatChangesNothing_IsRefused() => Assert.NotNull(StepCatalog.Validate(Step("1", "keep", "keep")));

    [Theory]
    [InlineData("123x45", "keep")]
    [InlineData("keep", "110")]
    public void AnUnknownChoice_IsRefused(string resolution, string scale) => Assert.NotNull(StepCatalog.Validate(Step("1", resolution, scale)));

    [Fact]
    public void TheRequest_ReadsTheNumbersAskedFor()
    {
        var request = DisplayRequest.Of(Step("1", "1024x768", "125"));

        Assert.Equal((1024, 768), request.Size);
        Assert.Equal(125, request.ScalePercent);
    }

    [Fact]
    public void NormalAndRecommended_HaveNoNumbers()
    {
        var request = DisplayRequest.Of(Step("1", DisplayRequest.Normal, DisplayRequest.Recommended));

        Assert.Null(request.Size);
        Assert.Null(request.ScalePercent);
        Assert.True(request.ChangesResolution);
        Assert.True(request.ChangesScale);
    }
}

public class DisplayModeTests
{
    private static readonly DisplayMode[] Accepted = { new(1920, 1080, 60), new(1024, 768, 60), new(1024, 768, 75), new(1024, 768, 70) };

    [Fact]
    public void TheRefreshRateInUse_IsKept() => Assert.Equal(60, DisplayMode.Pick(Accepted, 1024, 768, 60)!.Frequency);

    [Fact]
    public void WithoutIt_TheHighestIsTaken() => Assert.Equal(75, DisplayMode.Pick(Accepted, 1024, 768, 144)!.Frequency);

    [Fact]
    public void AResolutionTheMonitorLacks_GivesNothing() => Assert.Null(DisplayMode.Pick(Accepted, 800, 600, 60));
}

public class DisplayScaleTests
{
    [Fact]
    public void AMonitorRecommending100_OffersFromThereUp()
    {
        var scale = new DisplayScale(Min: 0, Current: 0, Max: 3);

        Assert.Equal(new[] { 100, 125, 150, 175 }, scale.Offered);
        Assert.Equal(100, scale.CurrentPercent);
        Assert.Equal(1, scale.StepFor(125));
        Assert.Null(scale.StepFor(200));
    }

    [Fact]
    public void StepsAreCountedFromTheRecommendedScale()
    {
        var scale = new DisplayScale(Min: -2, Current: 1, Max: 2);   // a laptop recommending 150%

        Assert.Equal(175, scale.CurrentPercent);
        Assert.Equal(-2, scale.StepFor(100));
        Assert.Equal(0, scale.StepFor(150));
        Assert.Equal(2, scale.StepFor(200));
        Assert.Null(scale.StepFor(225));
    }

    [Fact]
    public void APercentageWindowsDoesNotHave_GivesNothing() => Assert.Null(new DisplayScale(0, 0, 3).StepFor(110));
}
