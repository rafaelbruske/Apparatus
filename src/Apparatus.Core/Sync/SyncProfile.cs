using System.Text.Json;
using System.Text.Json.Nodes;
using Apparatus.Core.Settings;

namespace Apparatus.Core.Sync;

/// <summary>
/// One computer's own settings and Start menu, published so that another can copy them when the user asks. Nothing here is
/// ever applied by itself.
/// </summary>
public sealed class SyncProfile
{
    /// <summary>Setting name to its value as JSON text.</summary>
    public Dictionary<string, string> Settings { get; set; } = new();

    /// <summary>The Start menu (pins of actions named by identity); null when there is none to offer.</summary>
    public string? StartMenu { get; set; }
}

/// <summary>A computer whose profile can be copied.</summary>
public sealed record SyncDevice(string Id, string Name);

/// <summary>A part of a profile the user can take on its own.</summary>
public sealed record ProfileGroup(string Id, string Title, IReadOnlyList<(string Name, string Label)> Settings);

/// <summary>One thing that would change by copying a group.</summary>
public sealed record ProfileDifference(string GroupId, string Name, string Label, string Here, string There);

/// <summary>
/// What a profile holds and how it is copied. A closed list: a setting that is not named here (folders, the sync itself, what
/// switches on something that takes over the system) stays with its computer, and a new setting stays too until it is listed.
/// </summary>
public static class SyncProfiles
{
    public const string CaptureGroup = "capture";
    public const string StartMenuGroup = "startmenu";

    /// <summary>The key of the pinned items in a list of differences: they are not a setting.</summary>
    public const string PinsName = "pins";

    /// <summary>Settings whose change needs the program to do something (register keys, change a Windows option).</summary>
    public static readonly IReadOnlySet<string> Routed = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(AppSettings.CaptureEnabled), nameof(AppSettings.CaptureHotkey), nameof(AppSettings.CaptureQuickHotkey),
    };

    public static readonly IReadOnlyList<ProfileGroup> Groups = new ProfileGroup[]
    {
        new(CaptureGroup, "Captura de tela", new[]
        {
            (nameof(AppSettings.CaptureEnabled), "Captura ligada"),
            (nameof(AppSettings.CaptureHotkey), "Atalho"),
            (nameof(AppSettings.CaptureQuickHotkey), "Atalho da captura automática"),
            (nameof(AppSettings.CaptureFormat), "Formato"),
            (nameof(AppSettings.CaptureQuality), "Qualidade JPEG"),
            (nameof(AppSettings.CaptureColor), "Cor das anotações"),
            (nameof(AppSettings.CaptureCustomColor), "Sua cor"),
            (nameof(AppSettings.CaptureOcrLanguage), "Idioma do OCR"),
            (nameof(AppSettings.CaptureBlurStrength), "Força do desfoque"),
            (nameof(AppSettings.CaptureBlurProtect), "Desfoque protege senha"),
            (nameof(AppSettings.CaptureNotifyOnSave), "Avisar ao salvar"),
            (nameof(AppSettings.CaptureAutoFlash), "Piscar na captura automática"),
            (nameof(AppSettings.CaptureAutoAllMonitors), "Automática pega todos os monitores"),
        }),
        new(StartMenuGroup, "Menu Iniciar", new[]
        {
            (PinsName, "Itens fixados"),
            (nameof(AppSettings.StartTheme), "Tema"),
            (nameof(AppSettings.StartBackdrop), "Fundo"),
            (nameof(AppSettings.StartColumns), "Colunas"),
            (nameof(AppSettings.StartShowRecent), "Mostrar os mais usados"),
            (nameof(AppSettings.StartPosition), "Posição"),
            (nameof(AppSettings.StartButtonClick), "Botão Iniciar abre o menu"),
        }),
        new("snippets", "Expansão de snippets", new[]
        {
            (nameof(AppSettings.SnippetExpansion), "Expandir ao digitar"),
            (nameof(AppSettings.SnippetExcludedProcesses), "Programas sem expansão"),
        }),
        new("search", "Pesquisa", new[]
        {
            (nameof(AppSettings.MaxResults), "Resultados mostrados"),
            (nameof(AppSettings.IndexFiles), "Indexar arquivos"),
            (nameof(AppSettings.ExcludedNames), "Pastas ignoradas"),
            (nameof(AppSettings.MaxEntriesPerRoot), "Limite de itens por unidade"),
            (nameof(AppSettings.DefaultSearchEngine), "Buscador padrão"),
            (nameof(AppSettings.SearchEngines), "Buscas na web"),
        }),
        new("clipboard", "Área de transferência", new[]
        {
            (nameof(AppSettings.ClipboardMaxEntries), "Itens guardados"),
            (nameof(AppSettings.ClipboardRetentionDays), "Dias guardados"),
            (nameof(AppSettings.ClipboardExcludedProcesses), "Programas não registrados"),
        }),
        new("notch", "Notch", new[]
        {
            (nameof(AppSettings.NotchEnabled), "Notch ligado"),
            (nameof(AppSettings.NotchOpenDelayMs), "Tempo para abrir"),
            (nameof(AppSettings.NotchZoneWidth), "Largura da faixa"),
            (nameof(AppSettings.NotchScreens), "Telas"),
            (nameof(AppSettings.NotchPosition), "Posição"),
            (nameof(AppSettings.NotchShowHandle), "Puxador antes de abrir"),
            (nameof(AppSettings.NotchPinOnDesktop), "Fixo na área de trabalho"),
            (nameof(AppSettings.NotchPages), "Cartões"),
            (nameof(AppSettings.NotchSidePages), "Cartões nas laterais"),
            (nameof(AppSettings.NotchWeatherPlace), "Cidade do tempo"),
        }),
        new("assistant", "Assistente de IA", new[]
        {
            (nameof(AppSettings.AssistantProvider), "Provedor"),
            (nameof(AppSettings.AssistantModels), "Modelos"),
            (nameof(AppSettings.AssistantShareActionNames), "Enviar nomes das ações"),
            (nameof(AppSettings.AssistantKeepConversation), "Manter a conversa"),
            (nameof(AppSettings.AssistantKeepOpen), "Não fechar ao clicar fora"),
        }),
    };

    /// <summary>The settings a profile carries.</summary>
    internal static Dictionary<string, string> Export(AppSettings settings)
    {
        var node = (JsonObject)JsonSerializer.SerializeToNode(settings, SettingsStore.JsonOptions)!;
        return Groups.SelectMany(g => g.Settings).Where(s => s.Name != PinsName)
            .ToDictionary(s => s.Name, s => SyncPayload.Canonical(node[s.Name]));
    }

    /// <summary>A value of a profile, typed; false when the profile does not have it or it is not of the right kind.</summary>
    public static bool TryGet<T>(SyncProfile profile, string name, out T value)
    {
        value = default!;
        if (!profile.Settings.TryGetValue(name, out var json)) return false;
        try
        {
            if (JsonSerializer.Deserialize<T>(json, SettingsStore.JsonOptions) is not { } read) return false;
            value = read;
            return true;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>
    /// Puts the chosen groups of a profile into <paramref name="target"/>, except the <see cref="Routed"/> settings, which the
    /// program applies through the same steps the screen uses.
    /// </summary>
    public static void CopyInto(AppSettings target, SyncProfile profile, IReadOnlySet<string> groups)
    {
        foreach (var (name, _) in Groups.Where(g => groups.Contains(g.Id)).SelectMany(g => g.Settings))
        {
            if (name == PinsName || Routed.Contains(name) || !profile.Settings.TryGetValue(name, out var json)) continue;
            var property = typeof(AppSettings).GetProperty(name);
            if (property is null) continue;
            try
            {
                if (JsonSerializer.Deserialize(json, property.PropertyType, SettingsStore.JsonOptions) is { } value) property.SetValue(target, value);
            }
            catch (JsonException ex)
            {
                AppLog.Warn($"A setting of another computer could not be copied ({name}): {ex.Message}");
            }
        }
    }

    /// <summary>One value, worded for the preview.</summary>
    internal static string Show(string json)
    {
        string text = json switch
        {
            "true" => "sim",
            "false" => "não",
            "\"\"" => "(automático)",
            _ => SyncPayload.Parse(json) switch
            {
                JsonArray array => array.Count == 0 ? "(nenhum)" : string.Join(", ", array.Select(Item)),
                JsonObject obj => obj.Count == 0 ? "(padrão)" : string.Join(", ", obj.Select(p => $"{p.Key}: {p.Value}")),
                JsonValue value => value.ToString(),
                _ => json,
            },
        };
        return text.Length <= 80 ? text : text[..79] + "…";

        static string Item(JsonNode? node) => node is JsonObject obj
            ? obj["Name"]?.ToString() ?? obj["name"]?.ToString() ?? obj.ToJsonString()
            : node?.ToString() ?? "";
    }
}
