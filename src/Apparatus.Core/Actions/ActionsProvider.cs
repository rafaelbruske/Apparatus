using Apparatus.Core.Search;

namespace Apparatus.Core.Actions;

/// <summary>Lets the launcher find and run actions and macros by name or category.</summary>
public sealed class ActionsProvider : ISearchProvider
{
    private const int KindBonus = 80;

    private readonly ActionStore _store;
    private readonly Func<string, string?>? _appName;

    /// <param name="appName">Names the installed application a step opens (see <see cref="StepCatalog.Summarize"/>).</param>
    public ActionsProvider(ActionStore store, Func<string, string?>? appName = null)
    {
        _store = store;
        _appName = appName;
    }

    public string Id => "actions";

    public Task<IReadOnlyList<SearchResult>> QueryAsync(SearchContext context, CancellationToken ct)
    {
        var results = new List<SearchResult>();
        foreach (var a in _store.All)
        {
            if (!a.Enabled) continue;
            int best = Match(a, context.Fuzzy);
            if (best == FuzzyMatcher.NoMatch) continue;
            results.Add(ToResult(a, best + KindBonus, _appName));
        }
        return Task.FromResult<IReadOnlyList<SearchResult>>(results);
    }

    /// <summary>
    /// How well an action matches what was typed, by its name or (counting a little less) its category;
    /// <see cref="FuzzyMatcher.NoMatch"/> when neither does.
    /// </summary>
    public static int Match(ActionDefinition a, FuzzyQuery query)
    {
        int best = FuzzyMatcher.Score(a.Name, query);
        int category = FuzzyMatcher.Score(a.Category, query);
        // NoMatch is int.MinValue: taking 30 off it wraps around to a huge score, and then everything matches.
        if (category != FuzzyMatcher.NoMatch) best = Math.Max(best, category - 30);
        return best;
    }

    public static SearchResult ToResult(ActionDefinition a, double score = 0, Func<string, string?>? appName = null)
    {
        string subtitle = a.Hotkey.Length > 0 ? $"{a.Hotkey}  ·  {a.Describe(70, appName)}" : a.Describe(80, appName);
        return new SearchResult($"action:{a.Id}", ResultKind.Action, a.Name, subtitle, a.Id.ToString(), score);
    }
}
