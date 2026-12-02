using Apparatus.Core.Snippets;

namespace Apparatus.Core.Tests;

public class DeadKeyTests
{
    [Fact]
    public void NothingIsPendingAtFirst()
    {
        var dead = new DeadKeyTracker();
        Assert.False(dead.Pending);
        Assert.False(dead.TextTyped());   // an ordinary letter finishes no accent
    }

    [Fact]
    public void TheLetterAfterADeadKeyFinishesTheAccent_OnlyOnce()
    {
        var dead = new DeadKeyTracker();
        dead.DeadKeyPressed();
        Assert.True(dead.Pending);
        Assert.True(dead.TextTyped());    // ^ then E: Ê
        Assert.False(dead.Pending);
        Assert.False(dead.TextTyped());   // the next letter is a plain one
    }

    [Fact]
    public void ClearForgetsAPendingAccent()
    {
        var dead = new DeadKeyTracker();
        dead.DeadKeyPressed();
        dead.Clear();                     // Backspace, another window, a shortcut
        Assert.False(dead.TextTyped());
    }

    [Fact]
    public void TwoDeadKeysInARowAreStillOneAccentPending()
    {
        var dead = new DeadKeyTracker();
        dead.DeadKeyPressed();
        dead.DeadKeyPressed();
        Assert.True(dead.TextTyped());
        Assert.False(dead.Pending);
    }

    [Theory]
    [InlineData(4, 1, false, 3)]   // "vocÊ": the last key was held back, so three characters are on screen
    [InlineData(4, 1, true, 4)]    // the last key finished an accent and went through: all four are on screen
    [InlineData(5, 2, false, 3)]
    [InlineData(2, 5, false, 0)]   // never negative
    [InlineData(0, 0, true, 0)]
    public void EraseCount_CountsOnlyWhatTheProgramHasSeen(int trigger, int lastTyped, bool reached, int expected) =>
        Assert.Equal(expected, TriggerBuffer.EraseCount(trigger, lastTyped, reached));

    [Fact]
    public void ATriggerEndingInAComposedLetterMatchesAndKeepsItsLength()
    {
        var buffer = new TriggerBuffer(new[] { new Snippet { Name = "Você", Trigger = "vocÊ", Content = "você" } });
        Assert.Null(buffer.Append("v"));
        Assert.Null(buffer.Append("o"));
        Assert.Null(buffer.Append("c"));
        var hit = buffer.Append("Ê");     // what the hook reports for ^ then Shift+E
        Assert.NotNull(hit);
        Assert.Equal(4, hit.Trigger.Length);
        Assert.Equal(4, TriggerBuffer.EraseCount(hit.Trigger.Length, "Ê".Length, lastKeyReachedProgram: true));
    }
}
