using System.IO;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;
using CodeCookbook.Testing;
using CodeCookbook.Windows.Storage;

namespace CodeCookbook.Acceptance;

/// <summary>
/// Grava em arquivos o código de todas as receitas, com entradas fictícias. Serve para passar as saídas por
/// analisadores de outras linguagens ou levá-las a um notebook de teste. Não executa nenhuma delas.
/// </summary>
internal static class Outputs
{
    public static int Run(string output)
    {
        using var workspace = new Workspace();
        var recipes = new RecipeLibrary(new DataFolder(workspace.Root)).Index.Recipes;
        var count = 0;
        foreach (var recipe in recipes)
        {
            foreach (var kind in SampleInputs.Kinds)
            {
                count += Write(recipe, recipe.Variants, kind, output, "");
                count += Write(recipe, recipe.Review?.Diagnostic?.Variants ?? [], kind, output, ".diagnostico");
            }
        }

        Console.WriteLine($"{count} arquivos em {output}");
        return 0;
    }

    private static int Write(Recipe recipe, IReadOnlyList<RecipeVariant> variants, string kind, string output, string suffix)
    {
        var folder = Directory.CreateDirectory(Path.Combine(output, kind)).FullName;
        var count = 0;
        foreach (var variant in variants)
        {
            foreach (var target in variant.Targets)
            {
                var result = RecipeRenderer.Render(recipe, variant, target, SampleInputs.For(recipe, target, kind));
                if (!result.IsValid)
                {
                    throw new InvalidOperationException($"{recipe.Id}, {kind}: {string.Join(" ", result.Issues.Select(i => i.Message))}");
                }

                var extension = variant.Output switch
                {
                    Output.PySpark or Output.PythonSql or Output.Python => "py",
                    Output.Scala => "scala",
                    _ => "sql",
                };
                File.WriteAllText(Path.Combine(folder, $"{recipe.Id}{suffix}.{target.Info().Id}.{variant.Output.Info().Id}.{extension}"), result.Code + "\n");
                count++;
            }
        }

        return count;
    }
}
