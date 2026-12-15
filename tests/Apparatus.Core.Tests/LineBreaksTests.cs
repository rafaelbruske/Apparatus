using Apparatus.Core.Text;

namespace Apparatus.Core.Tests;

public class LineBreaksTests
{
    [Theory]
    [InlineData("sem quebra", "sem quebra")]
    [InlineData("", "")]
    [InlineData("a\nb", "a\r\nb")]
    [InlineData("a\r\nb", "a\r\nb")]               // already Windows: not doubled
    [InlineData("a\r\nb\nc", "a\r\nb\r\nc")]       // mixed
    [InlineData("a\rb", "a\r\nb")]                 // a lone CR is a line break too
    [InlineData("a\n\nb", "a\r\n\r\nb")]           // a blank line the text really has is kept
    [InlineData("a\r\n\r\nb", "a\r\n\r\nb")]
    [InlineData("a\r\n", "a\r\n")]
    public void ToWindows_GivesEachBreakOneCrLf(string text, string expected) =>
        Assert.Equal(expected, LineBreaks.ToWindows(text));

    [Fact]
    public void ToWindows_IsStableWhenAppliedTwice()
    {
        string once = LineBreaks.ToWindows("um\ndois\r\ntrês\rquatro");
        Assert.Equal(once, LineBreaks.ToWindows(once));
    }
}
