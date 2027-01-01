using System.Text.Json;
using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Tests;

/// <summary>Acesso aos arquivos reais do repositório. Os testes não usam cópias do catálogo.</summary>
internal static class Repository
{
    public static string Root { get; } = FindRoot();

    public static string CatalogFolder => Path.Combine(Root, "catalog");

    public static string Example(string name) => Path.Combine(Root, "docs", "exemplos", name);

    public static IReadOnlyList<Recipe> Catalog { get; } = LoadCatalog();

    public static Recipe Recipe(string id) => Catalog.Single(r => r.Id == id);

    public static Recipe Load(string path, RecipeOrigin origin = RecipeOrigin.Factory)
    {
        var result = RecipeReader.Read(File.ReadAllText(path), origin);
        Assert.True(result.IsValid, $"{Path.GetFileName(path)}: {string.Join(" ", result.Errors)}");
        return result.Recipe!;
    }

    public static JsonDocument Json(string path) => JsonDocument.Parse(File.ReadAllText(path));

    private static List<Recipe> LoadCatalog() =>
        [.. Directory.EnumerateFiles(CatalogFolder, "*.json").Order(StringComparer.Ordinal).Select(p => Load(p))];

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "CodeCookbook.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("Raiz do repositório não encontrada.");
    }
}
