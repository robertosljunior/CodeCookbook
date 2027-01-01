using System.IO;
using System.Text;
using System.Text.Encodings.Web;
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

    /// <summary>Quem abrir o arquivo lê "Ctrl+Alt+Space", e não "Ctrl\u002BAlt\u002BSpace".</summary>
    private static readonly JsonWriterOptions Readable = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly DataFolder folder;
    private readonly List<string> favorites;
    private readonly List<string> recent;
    private readonly HashSet<string> damaged = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> newer = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Arquivos que estavam bloqueados na abertura. O conteúdo deles ainda não foi visto.</summary>
    private readonly HashSet<string> unread = new(StringComparer.OrdinalIgnoreCase);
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
        ArgumentNullException.ThrowIfNull(settings);
        if (IsUnread(SettingsPath))
        {
            // Sem ler o arquivo, o aplicativo começou com os valores iniciais. O que difere deles foi escolhido desde
            // então, mesmo que uma gravação já tenha falhado, e prevalece. O resto volta a ser o que estava gravado.
            var stored = ReadSettings();
            settings = IsUnread(SettingsPath) ? settings : Merge(stored, new Settings(), settings);
        }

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
        // A lista inteira vai ser apagada, então não importa o que havia em um arquivo que não pôde ser lido.
        unread.Remove(Path.GetFileName(RecentPath));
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

    private static Settings Merge(Settings stored, Settings before, Settings next) => stored with
    {
        Hotkey = next.Hotkey != before.Hotkey ? next.Hotkey : stored.Hotkey,
        Preference = next.Preference != before.Preference ? next.Preference : stored.Preference,
        Theme = next.Theme != before.Theme ? next.Theme : stored.Theme,
        HideWhenInactive = next.HideWhenInactive != before.HideWhenInactive ? next.HideWhenInactive : stored.HideWhenInactive,
        Width = next.Width != before.Width ? next.Width : stored.Width,
        Height = next.Height != before.Height ? next.Height : stored.Height,
    };

    private bool IsUnread(string path) => unread.Contains(Path.GetFileName(path));

    private Settings ReadSettings() => Read(SettingsPath, new Settings(), static root =>
    {
        var defaults = new Settings();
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
    });

    private List<string> ReadIds(string path) => Read(path, [], static root =>
        root.TryGetProperty("ids", out var ids) && ids.ValueKind == JsonValueKind.Array
            ? [.. ids.EnumerateArray()
                .Where(i => i.ValueKind == JsonValueKind.String)
                .Select(i => i.GetString()!)
                .Where(RecipeReader.IsValidId)
                .Distinct(StringComparer.Ordinal)]
            : new List<string>());

    /// <summary>Todo problema de um arquivo para aqui. Nenhum deles pode impedir o aplicativo de abrir.</summary>
    private T Read<T>(string path, T fallback, Func<JsonElement, T> read)
    {
        var name = Path.GetFileName(path);
        try
        {
            unread.Remove(name);
            if (!File.Exists(path))
            {
                return fallback;
            }

            using var document = JsonDocument.Parse(DataFolder.ReadText(path));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                MarkDamaged(name);
                return fallback;
            }

            if (root.TryGetProperty("schemaVersion", out var version) && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt32(out var number) && number > Settings.CurrentSchemaVersion)
            {
                newer.Add(name);
                issues.Add(new(name, $"{name} foi criado por uma versão mais nova. Ele será lido, mas não alterado."));
            }

            return read(root);
        }
        catch (Exception ex) when (ex is JsonException or DecoderFallbackException or InvalidOperationException)
        {
            // Metade de um par UTF-16 passa pela leitura do JSON e só falha ao virar texto.
            MarkDamaged(name);
            return fallback;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unread.Add(name);
            if (!issues.Exists(i => i.FileName == name))
            {
                issues.Add(new(name, $"{name} não pôde ser aberto. Os valores padrão estão em uso."));
            }

            return fallback;
        }
    }

    private void MarkDamaged(string name)
    {
        damaged.Add(name);
        issues.Add(new(name, $"{name} está ilegível e foi ignorado. O arquivo original continua na pasta data."));
    }

    private SaveResult WriteIds(string path, List<string> ids)
    {
        if (IsUnread(path))
        {
            // O que estava no arquivo bloqueado volta depois do que a pessoa acabou de acrescentar.
            ids.AddRange(ReadIds(path).Except(ids, StringComparer.Ordinal).ToList());
            if (ReferenceEquals(ids, recent) && ids.Count > RecentLimit)
            {
                ids.RemoveRange(RecentLimit, ids.Count - RecentLimit);
            }
        }

        return Write(path, writer =>
        {
            writer.WriteNumber("schemaVersion", Settings.CurrentSchemaVersion);
            writer.WriteStartArray("ids");
            foreach (var id in ids)
            {
                writer.WriteStringValue(id);
            }

            writer.WriteEndArray();
        });
    }

    private SaveResult Write(string path, Action<Utf8JsonWriter> body)
    {
        var name = Path.GetFileName(path);
        if (newer.Contains(name))
        {
            return SaveResult.Failed($"{name} pertence a uma versão mais nova do aplicativo e não foi alterado.");
        }

        if (unread.Contains(name))
        {
            return SaveResult.Failed($"{name} continua bloqueado por outro programa, então não foi substituído.");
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
        using (var writer = new Utf8JsonWriter(buffer, Readable))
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
