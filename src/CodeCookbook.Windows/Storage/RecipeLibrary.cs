using System.IO;
using System.Text;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Search;

namespace CodeCookbook.Windows.Storage;

/// <summary>
/// Receitas distribuídas somadas às pessoais, com o índice sempre atualizado. Salvar ou excluir
/// reindexa na hora, sem reiniciar.
/// </summary>
public sealed class RecipeLibrary
{
    private const int MaxFileBytes = 2_000_000;

    private readonly DataFolder folder;
    private readonly string catalogPath;
    private readonly List<Recipe> factory = [];
    private readonly Dictionary<string, StoredRecipe> personal = new(StringComparer.Ordinal);
    private readonly List<StorageIssue> issues = [];

    public RecipeLibrary(DataFolder folder)
    {
        this.folder = folder;
        catalogPath = Path.Combine(folder.Root, "catalog");
        LoadFactory();
        LoadPersonal();
        Index = BuildIndex();
    }

    public event EventHandler? Changed;

    public SearchIndex Index { get; private set; }

    public IReadOnlyList<StorageIssue> Issues => issues;

    public int FactoryCount => factory.Count;

    public int PersonalCount => personal.Count;

    public Recipe? Find(string id) => Index.Find(id);

    /// <summary>Identificador próprio, sem relação com o título, também usado como nome do arquivo.</summary>
    public string NewId()
    {
        string id;
        do
        {
            id = $"pessoal.{Guid.NewGuid():N}"[..20];
        }
        while (Index.Find(id) is not null || File.Exists(PathOf(id)));

        return id;
    }

    /// <summary>Cria ou atualiza uma receita pessoal e deixa a busca pronta para encontrá-la.</summary>
    public SaveResult Save(Recipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        if (!recipe.IsPersonal)
        {
            return SaveResult.Failed("Receitas distribuídas são somente leitura. Crie uma cópia para editar.");
        }

        if (RecipeReader.Validate(recipe) is { Count: > 0 } errors)
        {
            return SaveResult.Failed(errors[0]);
        }

        if (factory.Exists(f => f.Id == recipe.Id))
        {
            return SaveResult.Failed("O identificador já pertence a uma receita distribuída.");
        }

        var current = personal.GetValueOrDefault(recipe.Id);
        var path = current?.Path ?? PathOf(recipe.Id);
        if (current is null && File.Exists(path))
        {
            return SaveResult.Failed("Já existe um arquivo com este identificador. Ele não foi alterado.");
        }

        var content = RecipeWriter.Write(recipe);
        if (Encoding.UTF8.GetByteCount(content) > MaxFileBytes)
        {
            return SaveResult.Failed("A receita passa de 2 MB e não abriria da próxima vez. Guarde só o trecho que você reutiliza.");
        }

        // Quem corrigiu o arquivo em outro editor não perde a correção para a versão que estava na memória.
        string? copy = null;
        if (current is not null && StampOf(path) is { } stamp && stamp != current.Stamp && (copy = DataFolder.SetAside(path, "anterior")) is null)
        {
            return SaveResult.Failed("O arquivo desta receita mudou fora do aplicativo e não pôde ser copiado, então não foi substituído.");
        }

        var result = folder.Write(path, content);
        if (!result.Saved)
        {
            return result;
        }

        personal[recipe.Id] = new(recipe, path, StampOf(path));
        Reindex();
        return copy is null ? result : SaveResult.OkWith($"O arquivo tinha mudado fora do aplicativo. Aquela versão ficou em {copy}.");
    }

    public SaveResult Delete(string id)
    {
        if (personal.GetValueOrDefault(id) is not { } current)
        {
            return SaveResult.Failed("Somente receitas pessoais podem ser excluídas.");
        }

        var result = DataFolder.Delete(current.Path);
        if (result.Saved)
        {
            personal.Remove(id);
            Reindex();
        }

        return result;
    }

    /// <summary>Data e tamanho de um arquivo. Nulo quando ele não existe ou não pode ser consultado.</summary>
    private static (DateTime Written, long Length)? StampOf(string path)
    {
        try
        {
            return new FileInfo(path) is { Exists: true } file ? (file.LastWriteTimeUtc, file.Length) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string PathOf(string id) => Path.Combine(folder.RecipesPath, id + ".json");

    private void LoadFactory()
    {
        foreach (var (recipe, _, _) in ReadFolder(catalogPath, RecipeOrigin.Factory))
        {
            if (factory.Exists(f => f.Id == recipe.Id))
            {
                issues.Add(new($"{recipe.Id}.json", $"O catálogo tem duas receitas com o identificador {recipe.Id}. A primeira foi mantida."));
                continue;
            }

            factory.Add(recipe);
        }

        if (factory.Count == 0)
        {
            issues.Add(new("catalog", "O catálogo distribuído não foi encontrado. Extraia o ZIP inteiro, mantendo a pasta catalog ao lado do executável."));
        }
    }

    private void LoadPersonal()
    {
        foreach (var stored in ReadFolder(folder.RecipesPath, RecipeOrigin.Personal))
        {
            var (recipe, name) = (stored.Recipe, Path.GetFileName(stored.Path));
            if (factory.Exists(f => f.Id == recipe.Id))
            {
                issues.Add(new(name, $"{name} usa o identificador de uma receita distribuída e foi ignorado. O arquivo não foi alterado."));
            }
            else if (!personal.TryAdd(recipe.Id, stored))
            {
                issues.Add(new(name, $"{name} repete o identificador de {Path.GetFileName(personal[recipe.Id].Path)} e foi ignorado. O arquivo não foi alterado."));
            }
        }
    }

    private IEnumerable<StoredRecipe> ReadFolder(string path, RecipeOrigin origin)
    {
        string[] files;
        try
        {
            files = Directory.Exists(path) ? Directory.GetFiles(path, "*.json") : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            issues.Add(new(Path.GetFileName(path), $"A pasta {Path.GetFileName(path)} não pôde ser lida."));
            yield break;
        }

        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            RecipeReadResult? result = null;
            var stamp = StampOf(file);
            try
            {
                result = new FileInfo(file).Length <= MaxFileBytes
                    ? RecipeReader.Read(DataFolder.ReadText(file), origin)
                    : new(null, ["O arquivo passa de 2 MB."]);
            }
            catch (DecoderFallbackException)
            {
                result = new(null, ["O arquivo não está em UTF-8. Salve de novo com essa codificação."]);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                issues.Add(new(name, $"{name} não pôde ser aberto."));
            }

            if (result?.Recipe is { } recipe)
            {
                yield return new(recipe, file, stamp);
            }
            else if (result is not null)
            {
                issues.Add(new(name, $"{name} foi ignorado e continua na pasta. {result.Errors[0]}"));
            }
        }
    }

    private void Reindex()
    {
        Index = BuildIndex();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private SearchIndex BuildIndex() => SearchIndex.Build(factory.Concat(personal.Values.Select(p => p.Recipe)));

    private sealed record StoredRecipe(Recipe Recipe, string Path, (DateTime Written, long Length)? Stamp);
}
