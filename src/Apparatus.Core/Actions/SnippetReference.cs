using Apparatus.Core.Snippets;

namespace Apparatus.Core.Actions;

/// <summary>
/// How an "insert snippet" step points at its snippet: by identity, which survives a rename, and by name, which is what steps
/// saved before identities existed (and the ones the assistant or the user's files write) have.
/// </summary>
public static class SnippetReference
{
    public const string NameKey = "snippet";
    public const string UidKey = "snippetUid";

    /// <summary>The snippet the step means, or null when it no longer exists.</summary>
    public static Snippet? Resolve(ActionStep step, IReadOnlyList<Snippet> snippets)
    {
        string uid = step.Get(UidKey);
        if (uid.Length > 0 && snippets.FirstOrDefault(s => s.Uid == uid) is { } byIdentity) return byIdentity;

        string name = step.Get(NameKey).Trim();
        return snippets.FirstOrDefault(s => s.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Points the step at a snippet the user chose.</summary>
    public static void Point(ActionStep step, Snippet snippet)
    {
        step.Args[NameKey] = snippet.Name;
        step.Args[UidKey] = snippet.Uid;
    }
}
