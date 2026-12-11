using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Apparatus.Core.Extensions;

/// <summary>Extensions unpacked from a .zip into a temporary folder, not installed yet. Disposing removes the folder.</summary>
public sealed class ExtensionBundle : IDisposable
{
    private readonly string _folder;

    internal ExtensionBundle(string folder, IReadOnlyList<ExtensionManifest> extensions)
    {
        _folder = folder;
        Extensions = extensions;
    }

    public IReadOnlyList<ExtensionManifest> Extensions { get; }

    public void Dispose() => ExtensionFiles.TryDelete(_folder);
}

/// <summary>
/// What the settings page does with extension folders: add one that ships with the app, pack one into a file to share, bring one
/// in from such a file, and start a new one from a template. Nothing here switches an extension on or runs it.
/// </summary>
public static class ExtensionFiles
{
    public const string PackageExtension = ".zip";

    // Far above anything a script needs; it keeps a wrong or hostile file from filling the disk.
    private const long MaxBytes = 50 * 1024 * 1024;
    private const int MaxFiles = 1000;

    /// <summary>The extensions under a folder, one per sub-folder. Broken ones are left out.</summary>
    public static IReadOnlyList<ExtensionManifest> Find(string folder)
    {
        var found = new List<ExtensionManifest>();
        if (!Directory.Exists(folder)) return found;
        foreach (var dir in Directory.GetDirectories(folder).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(Path.Combine(dir, ExtensionManifest.FileName))) continue;
            try { found.Add(ExtensionManifest.Load(dir)); }
            catch (ExtensionManifestException) { }
        }
        return found;
    }

    /// <summary>
    /// Copies an extension into the user's folder. When one with the same id is there, its files are overwritten; files only the
    /// old one had are kept, so a configuration file the user added survives.
    /// </summary>
    public static ExtensionManifest Install(ExtensionManifest source, string extensionsFolder)
    {
        Directory.CreateDirectory(extensionsFolder);
        string target = Find(extensionsFolder).FirstOrDefault(m => SameId(m.Id, source.Id))?.Folder
                        ?? FreeFolder(extensionsFolder, source.Id);
        foreach (var file in Directory.GetFiles(source.Folder, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(target, Path.GetRelativePath(source.Folder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to, overwrite: true);
        }
        return ExtensionManifest.Load(target);
    }

    /// <summary>
    /// Whether installing <paramref name="original"/> over <paramref name="installed"/> would change anything: a file the original
    /// has is missing or reads differently. Files only the user's copy has do not count, because installing keeps them; nor do line
    /// endings, which editors and Git change on their own.
    /// </summary>
    public static bool DiffersFromOriginal(ExtensionManifest installed, ExtensionManifest original)
    {
        try
        {
            foreach (var file in Directory.GetFiles(original.Folder, "*", SearchOption.AllDirectories))
            {
                string mine = Path.Combine(installed.Folder, Path.GetRelativePath(original.Folder, file));
                if (!File.Exists(mine) || !WithoutCarriageReturns(mine).SequenceEqual(WithoutCarriageReturns(file))) return true;
            }
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Could not compare '{installed.Folder}' with the original: {ex.Message}");
            return true;   // offering to restore is harmless; hiding it from someone who needs it is not
        }
    }

    private static IEnumerable<byte> WithoutCarriageReturns(string file) => File.ReadAllBytes(file).Where(b => b != (byte)'\r');

    /// <summary>Packs an extension into a .zip holding one folder, which can be imported or simply extracted by hand.</summary>
    public static void Export(ExtensionManifest extension, string zipPath)
    {
        var files = Directory.GetFiles(extension.Folder, "*", SearchOption.AllDirectories);
        if (files.Length > MaxFiles || files.Sum(f => new FileInfo(f).Length) > MaxBytes)
            throw new ExtensionManifestException("A pasta da extensão é grande demais para compartilhar (o limite é 50 MB).");

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zipPath))!);
        File.Delete(zipPath);
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var file in files)
            zip.CreateEntryFromFile(file, $"{extension.Id}/{Path.GetRelativePath(extension.Folder, file).Replace('\\', '/')}");
    }

    /// <summary>Reads a .zip holding one extension (at its root or in a folder) or several (one folder each).</summary>
    /// <exception cref="ExtensionManifestException">The file is not a zip, holds no extension, or one of them is broken.</exception>
    public static ExtensionBundle Open(string zipPath)
    {
        string temp = Path.Combine(Path.GetTempPath(), "apparatus-extension-" + Guid.NewGuid().ToString("N"));
        try
        {
            Unpack(zipPath, temp);
            var folders = File.Exists(Path.Combine(temp, ExtensionManifest.FileName))
                ? new[] { temp }
                : Directory.GetDirectories(temp).Where(d => File.Exists(Path.Combine(d, ExtensionManifest.FileName))).ToArray();
            if (folders.Length == 0) throw new ExtensionManifestException("O arquivo não tem nenhuma extensão (falta o extension.json).");
            return new ExtensionBundle(temp, folders.Select(ExtensionManifest.Load).ToList());
        }
        catch (InvalidDataException)
        {
            TryDelete(temp);
            throw new ExtensionManifestException("Não é um arquivo .zip válido.");
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    /// <summary>Writes a new, working extension in PowerShell for the user to change.</summary>
    public static ExtensionManifest Create(string extensionsFolder, string name, string keyword)
    {
        name = name.Trim();
        keyword = keyword.Trim();
        if (name.Length == 0) throw new ExtensionManifestException("Dê um nome à extensão.");
        if (keyword.Length == 0) throw new ExtensionManifestException("Escolha a palavra que você vai digitar para chamar a extensão.");

        var taken = Find(extensionsFolder);
        if (taken.Any(m => m.Keyword.Equals(keyword, StringComparison.OrdinalIgnoreCase)))
            throw new ExtensionManifestException($"A palavra “{keyword}” já é usada por outra extensão.");

        string slug = Slug(name), id = slug;
        for (int n = 2; taken.Any(m => SameId(m.Id, id)) || Directory.Exists(Path.Combine(extensionsFolder, id)); n++) id = $"{slug}-{n}";

        string[] args = { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", "main.ps1" };
        var manifest = new ExtensionManifest { Id = id, Name = name, Keyword = keyword, Command = "powershell.exe" };
        manifest.Validate();   // before anything is written, so a bad keyword leaves no folder behind

        string folder = Path.Combine(extensionsFolder, id);
        Directory.CreateDirectory(folder);
        var json = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(Path.Combine(folder, ExtensionManifest.FileName), JsonSerializer.Serialize(new
        {
            id, name, description = "Minha extensão. Mude esta frase no extension.json.", version = "1.0.0", keyword,
            command = "powershell.exe", args, mode = "persistent", timeoutMs = 4000,
        }, json));
        // With a BOM: Windows PowerShell 5.1 garbles accents without it.
        File.WriteAllText(Path.Combine(folder, "main.ps1"), Template(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        File.WriteAllText(Path.Combine(folder, ExtensionHelp.FileName), $"""
            # {name}

            Explique aqui o que a extensão faz. Este texto aparece no Apparatus quando você digita `{keyword} help`.

            ## Como usar

            - `{keyword}` mostra os resultados da extensão
            - `{keyword} help` mostra esta ajuda
            """);
        return ExtensionManifest.Load(folder);
    }

    internal static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn($"Could not delete '{folder}': {ex.Message}"); }
    }

    private static bool SameId(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static string FreeFolder(string root, string id)
    {
        string name = id.TrimEnd('.');   // Windows drops trailing dots from folder names
        string path = Path.Combine(root, name);
        for (int n = 2; Directory.Exists(path) || File.Exists(path); n++) path = Path.Combine(root, $"{name}-{n}");
        return path;
    }

    private static void Unpack(string zipPath, string folder)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        if (zip.Entries.Count > MaxFiles) throw new ExtensionManifestException("O arquivo tem arquivos demais para ser uma extensão.");

        Directory.CreateDirectory(folder);
        string root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        var buffer = new byte[81920];
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/')) continue;
            // A crafted name such as "..\..\x" must not write outside the folder.
            string path = Path.GetFullPath(Path.Combine(folder, name));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new ExtensionManifestException("O arquivo tenta gravar fora da pasta da extensão e foi recusado.");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var input = entry.Open();
            using var output = File.Create(path);
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                // Counted while unpacking: the sizes written in a zip cannot be trusted.
                if ((total += read) > MaxBytes) throw new ExtensionManifestException("A extensão é grande demais (o limite é 50 MB).");
                output.Write(buffer, 0, read);
            }
        }
    }

    // "Conversor de Datas!" -> "conversor-de-datas"
    private static string Slug(string name)
    {
        var slug = new StringBuilder();
        foreach (char c in name.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            char lower = char.ToLowerInvariant(c);
            if (lower is >= 'a' and <= 'z' or >= '0' and <= '9') slug.Append(lower);
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
        }
        string result = slug.ToString().Trim('-');
        if (result.Length > 40) result = result[..40].TrimEnd('-');
        return result.Length >= 2 ? result : "extensao";
    }

    private static string Template()
    {
        using var stream = typeof(ExtensionFiles).Assembly.GetManifestResourceStream("extension-template.ps1")
                           ?? throw new InvalidOperationException("The extension template is missing from the build.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
