using Apparatus.Core.Actions;
using Apparatus.Core.Search;

namespace Apparatus.Core.Tests;

public class ActionSearchTests
{
    private static bool Matches(string name, string category, string typed) =>
        ActionsProvider.Match(new ActionDefinition { Name = name, Category = category }, FuzzyQuery.Parse(typed)) != FuzzyMatcher.NoMatch;

    [Theory]
    [InlineData("Abrir Discord", "", "disc")]           // by name, no category
    [InlineData("Abrir Discord", "Jogos", "disc")]      // by name, the category says nothing
    [InlineData("Abrir Discord", "Jogos", "jogos")]     // by category
    public void AnAction_IsFoundByNameOrCategory(string name, string category, string typed) =>
        Assert.True(Matches(name, category, typed));

    [Theory]
    [InlineData("Abrir Discord", "")]                   // no category: this one used to match anything typed
    [InlineData("Abrir Discord", "Jogos")]
    public void AnActionThatDoesNotMatch_IsLeftOut(string name, string category) =>
        Assert.False(Matches(name, category, "xyzw"));

    [Fact]
    public void AMatchInTheName_CountsMoreThanTheSameMatchInTheCategory()
    {
        var query = FuzzyQuery.Parse("volume");
        int byName = ActionsProvider.Match(new ActionDefinition { Name = "Volume" }, query);
        int byCategory = ActionsProvider.Match(new ActionDefinition { Name = "Silenciar", Category = "Volume" }, query);

        Assert.True(byName > byCategory);
    }
}
