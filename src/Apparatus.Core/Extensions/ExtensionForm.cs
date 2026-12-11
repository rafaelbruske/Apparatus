namespace Apparatus.Core.Extensions;

/// <summary>One field an extension asks the user to fill in. Types: text, password, choice.</summary>
public sealed class ExtField
{
    public string Id { get; set; } = "";
    public string? Label { get; set; }
    public string? Type { get; set; }
    public string? Default { get; set; }
    public List<string>? Options { get; set; }
}

/// <summary>
/// A result whose action is "form": the app draws the window, so an extension can ask for a user and a password without
/// opening a console. What is typed goes back to the extension in "values"; the app keeps none of it.
/// </summary>
public sealed record ExtForm(string Title, string Button, IReadOnlyList<ExtField> Fields)
{
    public const int MaxFields = 8;   // the window does not scroll

    /// <summary>The form an action describes, with the blanks filled in. Throws with a message for the user when it makes no sense.</summary>
    public static ExtForm From(ExtAction action, string fallbackTitle)
    {
        var fields = action.Fields ?? new List<ExtField>();
        if (fields.Count == 0) throw new InvalidOperationException("A ação “form” precisa de “fields”.");
        if (fields.Count > MaxFields) throw new InvalidOperationException($"A ação “form” aceita no máximo {MaxFields} campos.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var ready = new List<ExtField>();
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field.Id) || !ids.Add(field.Id))
                throw new InvalidOperationException("Cada campo do formulário precisa de um “id” diferente.");
            string type = string.IsNullOrWhiteSpace(field.Type) ? "text" : field.Type.Trim().ToLowerInvariant();
            if (type is not ("text" or "password" or "choice"))
                throw new InvalidOperationException($"Tipo de campo desconhecido: “{field.Type}”. Use text, password ou choice.");
            if (type == "choice" && field.Options is not { Count: > 0 })
                throw new InvalidOperationException($"O campo “{field.Id}” é do tipo choice e precisa de “options”.");

            ready.Add(new ExtField
            {
                Id = field.Id,
                Label = string.IsNullOrWhiteSpace(field.Label) ? field.Id : field.Label,
                Type = type,
                Default = field.Default ?? "",
                Options = field.Options,
            });
        }

        return new ExtForm(
            string.IsNullOrWhiteSpace(action.Title) ? fallbackTitle : action.Title,
            string.IsNullOrWhiteSpace(action.Button) ? "OK" : action.Button,
            ready);
    }
}

/// <summary>How a call to an extension ended. <see cref="Message"/> may be empty.</summary>
public sealed record ExtOutcome(bool Ok, string Message);
