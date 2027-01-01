using System.IO;
using System.Text;
using System.Text.Json;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Search;

namespace CodeCookbook.Windows.Storage;

/// <summary>Arquivo pessoal que não pôde ser usado. O original permanece no lugar.</summary>
public sealed record StorageIssue(string FileName, string Message);

/// <summary>
/// Preferências, favoritos e recentes em <c>data</c>. Cada arquivo falha sozinho: um JSON ilegível não
/// impede os outros de carregar nem é sobrescrito sem cópia.
/// </summary>
public sealed class UserData
{
    public const int RecentLimit = 20;

    private readonly DataFolder folder;
    private readonly List<string> favorites;
    private readonly List<string> recent;
    private readonly HashSet<string> damaged = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> newer = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<StorageIssue> issues = [];

    public UserData(DataFolder folder)
    {
        this.folder = folder;
        Settings = ReadSettings();
        favorites = ReadIds(FavoritesPath);
        recent = [.. ReadIds(RecentPath).Take(RecentLimit)];
    }

    public Settings Settings { get; private set; }

    /// <summary>IDs na ordem em que foram marcados, do mais novo para o mais antigo.</summary>
    public IReadOnlyList<string> Favorites => favorites;

    /// <summary>IDs das últimas cópias. Nunca guarda parâmetros, consulta ou código.</summary>
    public IReadOnlyList<string> Recent => recent;

    public IReadOnlyList<StorageIssue> Issues => issues;

    private string SettingsPath => Path.Combine(folder.Path, "settings.json");

    private string FavoritesPath => Path.Combine(folder.Path, "favorites.json");

    private string RecentPath => Path.Combine(folder.Path, "recent.json");

    public bool IsFavorite(string id) => favorites.Contains(id, StringComparer.Ordinal);

    public SaveResult Save(Settings settings)
    {
        Settings = settings;
        return Write(SettingsPath, writer =>
        {
            writer.WriteNumber("schemaVersion", Settings.CurrentSchemaVersion);
            writer.WriteString("hotkey", settings.Hotkey);
            writer.WriteString("platform", SettingsVocabulary.PlatformId(settings.Preference.Platform));
            writer.WriteString("output", settings.Preference.Output.Info().Id);
            writer.WriteString("theme", SettingsVocabulary.ThemeId(settings.Theme));
            writer.WriteBoolean("hideWhenInactive", settings.HideWhenInactive);
            writer.WriteNumber("width", Math.Round(settings.Width));
            writer.WriteNumber("height", Math.Round(settings.Height));
        });
    }

    public SaveResult SetFavorite(string id, bool isFavorite)
    {
        favorites.RemoveAll(f => f == id);
        if (isFavorite)
        {
            favorites.Insert(0, id);
        }

        return WriteIds(FavoritesPath, favorites);
    }

    public SaveResult RecordCopy(string id)
    {
        recent.RemoveAll(r => r == id);
        recent.Insert(0, id);
        if (recent.Count > RecentLimit)
        {
            recent.RemoveRange(RecentLimit, recent.Count - RecentLimit);
        }

        return WriteIds(RecentPath, recent);
    }

    public SaveResult ClearRecent()
    {
        recent.Clear();
        return WriteIds(RecentPath, recent);
    }

    /// <summary>Tira um ID excluído das listas. Um ID apenas ausente é mantido, pois o arquivo pode voltar.</summary>
    public void Forget(string id)
    {
        if (favorites.Remove(id))
        {
            WriteIds(FavoritesPath, favorites);
        }

        if (recent.Remove(id))
        {
            WriteIds(RecentPath, recent);
        }
    }

    private Settings ReadSettings()
    {
        var defaults = new Settings();
        using var document = ReadDocument(SettingsPath);
        if (document is null)
        {
            return defaults;
        }

        var root = document.RootElement;
        return defaults with
        {
            Hotkey = Text(root, "hotkey") is { Length: > 0 } hotkey ? hotkey : defaults.Hotkey,
            Preference = new SearchPreference(
                SettingsVocabulary.ParsePlatform(Text(root, "platform"), defaults.Preference.Platform),
                Vocabulary.TryParseOutput(Text(root, "output"), out var output) ? output : defaults.Preference.Output),
            Theme = SettingsVocabulary.ParseTheme(Text(root, "theme")),
            HideWhenInactive = !root.TryGetProperty("hideWhenInactive", out var hide) || hide.ValueKind != JsonValueKind.False,
            Width = Number(root, "width", defaults.Width, 460, 4000),
            Height = Number(root, "height", defaults.Height, 320, 3000),
        };
    }

    private List<string> ReadIds(string path)
    {
        using var document = ReadDocument(path);
        if (document is null || !document.RootElement.TryGetProperty("ids", out var ids) || ids.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return [.. ids.EnumerateArray()
            .Where(i => i.ValueKind == JsonValueKind.String)
            .Select(i => i.GetString()!)
            .Where(RecipeReader.IsValidId)
            .Distinct(StringComparer.Ordinal)];
    }

    private JsonDocument? ReadDocument(string path)
    {
        var name = Path.GetFileName(path);
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                MarkDamaged(name);
                return null;
            }

            if (document.RootElement.TryGetProperty("schemaVersion", out var version)
                && version.TryGetInt32(out var number) && number > Settings.CurrentSchemaVersion)
            {
                newer.Add(name);
                issues.Add(new(name, $"{name} foi criado por uma versão mais nova. Ele será lido, mas não alterado."));
            }

            return document;
        }
        catch (Exception ex) when (ex is JsonException or DecoderFallbackException)
        {
            MarkDamaged(name);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            issues.Add(new(name, $"{name} não pôde ser aberto. Os valores padrão estão em uso."));
            return null;
        }
    }

    private void MarkDamaged(string name)
    {
        damaged.Add(name);
        issues.Add(new(name, $"{name} está ilegível e foi ignorado. O arquivo original continua em data."));
    }

    private SaveResult WriteIds(string path, IReadOnlyList<string> ids) => Write(path, writer =>
    {
        writer.WriteNumber("schemaVersion", Settings.CurrentSchemaVersion);
        writer.WriteStartArray("ids");
        foreach (var id in ids)
        {
            writer.WriteStringValue(id);
        }

        writer.WriteEndArray();
    });

    private SaveResult Write(string path, Action<Utf8JsonWriter> body)
    {
        var name = Path.GetFileName(path);
        if (newer.Contains(name))
        {
            return SaveResult.Failed($"{name} pertence a uma versão mais nova do aplicativo e não foi alterado.");
        }

        if (damaged.Contains(name))
        {
            if (DataFolder.SetAside(path) is null)
            {
                return SaveResult.Failed($"{name} está ilegível e não pôde ser copiado, então não foi substituído.");
            }

            damaged.Remove(name);
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return folder.Write(path, Encoding.UTF8.GetString(buffer.ToArray()) + "\n");
    }

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static double Number(JsonElement root, string name, double fallback, double min, double max) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
            ? Math.Clamp(number, min, max)
            : fallback;
}
