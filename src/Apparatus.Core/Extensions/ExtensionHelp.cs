using System.Text;
using System.Text.RegularExpressions;

namespace Apparatus.Core.Extensions;

/// <summary>What a line of a help page is, which decides how it is drawn.</summary>
public enum HelpBlockKind { Title, Heading, Paragraph, Bullet, Code }

/// <summary>A piece of text with one look.</summary>
public sealed record HelpSpan(string Text, bool Bold = false, bool Code = false);

public sealed record HelpBlock(HelpBlockKind Kind, IReadOnlyList<HelpSpan> Spans)
{
    public string Text => string.Concat(Spans.Select(s => s.Text));
}

/// <summary>A help page ready to be shown in the launcher. <see cref="Back"/> is the search that Esc goes back to.</summary>
public sealed record ExtensionHelpPage(string Back, IReadOnlyList<HelpBlock> Blocks);

/// <summary>
/// The help standard of the extensions: typing the keyword followed by "help" shows the <c>AJUDA.md</c> of the extension's folder
/// in the launcher, and "keyword command help" shows <c>ajuda\command.md</c>. The launcher answers this itself, without running the
/// extension, so every extension has it for free.
/// </summary>
public static class ExtensionHelp
{
    public const string FileName = "AJUDA.md";

    /// <summary>The folder, inside the extension's, with one page per command.</summary>
    public const string CommandsFolder = "ajuda";

    // A help page is a screen or two of text; this only keeps a wrong file from freezing the launcher.
    private const int MaxCharacters = 40_000;

    private static readonly string[] Words = { "help", "ajuda", "-h", "--help", "?" };

    private static readonly Regex Inline = new(@"\*\*(?<bold>[^*]+)\*\*|`(?<code>[^`]+)`", RegexOptions.Compiled);

    // The name of a command becomes a file name, so nothing that could leave the folder ("..", slashes) is accepted.
    private static readonly Regex CommandName = new(@"^[\p{L}\p{Nd}_-]+$", RegexOptions.Compiled);

    /// <summary>Whether what follows the keyword asks for the help of the whole extension.</summary>
    public static bool IsRequest(string afterKeyword) => Words.Contains(afterKeyword.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>The command asked about in "command help" or "help command", or null when the text is something else.</summary>
    public static string? RequestedCommand(string afterKeyword)
    {
        var words = afterKeyword.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != 2) return null;
        string? command = IsRequest(words[1]) ? words[0] : IsRequest(words[0]) ? words[1] : null;
        return command is not null && CommandName.IsMatch(command) ? command : null;
    }

    /// <summary>The page of an extension: its <c>AJUDA.md</c>, or what its manifest says when it has none.</summary>
    public static IReadOnlyList<HelpBlock> Load(ExtensionManifest extension)
    {
        if (Read(extension, Path.Combine(extension.Folder, FileName)) is { } blocks) return blocks;

        var summary = new StringBuilder($"# {extension.Name}\n\n");
        if (!string.IsNullOrWhiteSpace(extension.Description)) summary.Append(extension.Description).Append("\n\n");
        summary.Append($"Esta extensão ainda não tem uma ajuda. Para criar, salve um arquivo `{FileName}` na pasta dela.");
        return Parse(summary.ToString());
    }

    /// <summary>The page of one command, or null when the extension has none for it.</summary>
    public static IReadOnlyList<HelpBlock>? LoadCommand(ExtensionManifest extension, string command) =>
        CommandName.IsMatch(command) ? Read(extension, Path.Combine(extension.Folder, CommandsFolder, command + ".md")) : null;

    private static IReadOnlyList<HelpBlock>? Read(ExtensionManifest extension, string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var reader = new StreamReader(path, Encoding.UTF8);
            var buffer = new char[MaxCharacters];
            int read = reader.ReadBlock(buffer, 0, buffer.Length);
            var blocks = Parse(new string(buffer, 0, read));
            return blocks.Count > 0 ? blocks : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Could not read the help of '{extension.Id}': {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Reads the small part of Markdown a help page needs: titles (<c>#</c>), lists (<c>-</c>), code between lines of three
    /// backticks, <c>**bold**</c> and <c>`code`</c>. Anything else is shown as it was written.
    /// </summary>
    public static IReadOnlyList<HelpBlock> Parse(string markdown)
    {
        var blocks = new List<HelpBlock>();
        var text = new StringBuilder();   // the paragraph or list item being put together
        var kind = HelpBlockKind.Paragraph;
        var code = new List<string>();
        bool inCode = false;

        void Close()
        {
            if (text.Length > 0) blocks.Add(new HelpBlock(kind, Spans(text.ToString())));
            text.Clear();
            kind = HelpBlockKind.Paragraph;
        }

        void CloseCode()
        {
            if (code.Count > 0) blocks.Add(new HelpBlock(HelpBlockKind.Code, new[] { new HelpSpan(string.Join("\n", code), Code: true) }));
            code.Clear();
        }

        foreach (var raw in markdown.TrimStart('﻿').Split('\n'))
        {
            string line = raw.TrimEnd('\r', ' ', '\t'), trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                if (inCode) CloseCode();
                else Close();
                inCode = !inCode;
            }
            else if (inCode) code.Add(line);
            else if (trimmed.Length == 0) Close();
            else if (trimmed.StartsWith('#'))
            {
                Close();
                int level = trimmed.TakeWhile(c => c == '#').Count();
                blocks.Add(new HelpBlock(level == 1 ? HelpBlockKind.Title : HelpBlockKind.Heading, Spans(trimmed[level..].Trim())));
            }
            else if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
            {
                Close();
                kind = HelpBlockKind.Bullet;
                text.Append(trimmed[2..].Trim());
            }
            else
            {
                if (text.Length > 0) text.Append(' ');   // lines of the same paragraph are joined, as Markdown does
                text.Append(trimmed);
            }
        }
        CloseCode();   // also when the closing backticks are missing
        Close();
        return blocks;
    }

    private static IReadOnlyList<HelpSpan> Spans(string text)
    {
        var spans = new List<HelpSpan>();
        int done = 0;
        foreach (Match m in Inline.Matches(text))
        {
            if (m.Index > done) spans.Add(new HelpSpan(text[done..m.Index]));
            spans.Add(m.Groups["bold"].Success ? new HelpSpan(m.Groups["bold"].Value, Bold: true) : new HelpSpan(m.Groups["code"].Value, Code: true));
            done = m.Index + m.Length;
        }
        if (done < text.Length) spans.Add(new HelpSpan(text[done..]));
        return spans;
    }
}
