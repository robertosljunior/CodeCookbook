using System.Text.Json;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Tests;

/// <summary>
/// Compara o renderizador com as saídas escritas à mão em cada receita. O esperado nunca é gerado
/// pelo próprio renderizador.
/// </summary>
public class CatalogCheckTests
{
    public static TheoryData<string> RecipeFiles()
    {
        var data = new TheoryData<string> { Path.Combine("docs", "exemplos", "duplicadas.json") };
        foreach (var file in Directory.EnumerateFiles(Repository.CatalogFolder, "*.json"))
        {
            data.Add(Path.Combine("catalog", Path.GetFileName(file)));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(RecipeFiles))]
    public void Exemplos_positivos_produzem_o_texto_exato(string file)
    {
        var path = Path.Combine(Repository.Root, file);
        var recipe = Repository.Load(path);
        using var json = Repository.Json(path);

        var covered = new HashSet<Output>();
        foreach (var check in json.RootElement.GetProperty("checks").EnumerateArray())
        {
            var input = Values(check.GetProperty("input"));
            foreach (var expected in check.GetProperty("expect").EnumerateObject())
            {
                Assert.True(Vocabulary.TryParseOutput(expected.Name, out var output));
                covered.Add(output);
                foreach (var (variant, target) in Pairs(recipe.Variants.Where(v => v.Output == output)))
                {
                    var result = RecipeRenderer.Render(recipe, variant, target, input);
                    Assert.Empty(result.Issues);
                    Assert.Equal(Normalize(expected.Value.GetString()!), result.Code);
                }
            }
        }

        Assert.Equal(recipe.Variants.Select(v => v.Output).ToHashSet(), covered);
    }

    [Theory]
    [MemberData(nameof(RecipeFiles))]
    public void Entradas_rejeitadas_nao_geram_codigo_em_nenhuma_saida(string file)
    {
        var path = Path.Combine(Repository.Root, file);
        var recipe = Repository.Load(path);
        using var json = Repository.Json(path);

        foreach (var reject in json.RootElement.GetProperty("reject").EnumerateArray())
        {
            var input = Values(reject);
            foreach (var (variant, target) in Pairs(recipe.Variants))
            {
                var result = RecipeRenderer.Render(recipe, variant, target, input);
                Assert.False(result.IsValid, $"{variant.Output}/{target} aceitou {reject}");
                Assert.Null(result.Code);
                Assert.NotEmpty(result.Issues[0].Message);
            }
        }
    }

    [Fact]
    public void Receita_de_referencia_tem_quatro_saidas_e_seis_rejeicoes()
    {
        using var json = Repository.Json(Repository.Example("duplicadas.json"));
        Assert.Equal(4, json.RootElement.GetProperty("checks")[0].GetProperty("expect").EnumerateObject().Count());
        Assert.Equal(6, json.RootElement.GetProperty("reject").GetArrayLength());
    }

    private static Dictionary<string, string> Values(JsonElement input) =>
        input.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);

    private static IEnumerable<(RecipeVariant, Target)> Pairs(IEnumerable<RecipeVariant> variants) =>
        variants.SelectMany(v => v.Targets.Select(t => (v, t)));

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
