namespace Apparatus.Core;

/// <summary>The computer-independent identity of snippets and actions.</summary>
public static class ItemIdentity
{
    public static string New() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// The identity to write. A new item keeps the one it brought (an import) unless another item already has it (a duplicate);
    /// an existing item answers "" (keep what is stored) when it brought none, or one that belongs to another item.
    /// </summary>
    public static string ForSave(string wanted, bool isNew, bool takenByAnother)
    {
        bool usable = !string.IsNullOrWhiteSpace(wanted) && !takenByAnother;
        if (usable) return wanted;
        return isNew ? New() : "";
    }
}
