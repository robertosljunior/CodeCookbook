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
    public void Diagnostico_de_escrita_tem_texto_exato_e_so_consulta(string file)
    {
        var path = Path.Combine(Repository.Root, file);
        var recipe = Repository.Load(path);
        if (recipe.Review?.Diagnostic is not { } diagnostic)
        {
            Assert.NotEqual(Effect.Write, recipe.Effect);
            return;
        }

        using var json = Repository.Json(path);
        var check = json.RootElement.GetProperty("checks")[0];
        var input = Values(check.GetProperty("input"));
        var expected = check.GetProperty("expectDiagnostic");
        Assert.Equal(diagnostic.Variants.Count, expected.EnumerateObject().Count());
        foreach (var (variant, target) in Pairs(diagnostic.Variants))
        {
            var code = RecipeRenderer.Render(recipe, variant, target, input).Code;
            Assert.Equal(expected.GetProperty(variant.Output.Info().Id).GetString(), code);
            foreach (var command in new[] { "MERGE", "UPDATE", "INSERT", "DELETE" })
            {
                Assert.DoesNotContain(command, code, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Catalogo_corresponde_a_matriz_de_tarefas_saidas_e_destinos()
    {
        // Matriz transcrita de docs/CATALOGO.md.
        var matrix = new Dictionary<string, string>
        {
            ["spark.version"] = "PC",
            ["table.read"] = "PSQCT",
            ["file.parquet"] = "PC",
            ["quality.duplicates"] = "PSQT",
            ["quality.nulls"] = "PST",
            ["window.latest"] = "PSQ",
            ["join.missing"] = "PS",
            ["agg.daily"] = "PST",
            ["agg.top"] = "PS",
            ["delta.history"] = "SQ",
            ["delta.merge"] = "SQ",
            ["schema.inspect"] = "PCS",
        };
        string[] fabricOnly =
        [
            "fabric.context",
            "onelake.abfss",
            "onelake.list",
            "onelake.exists",
            "onelake.head",
            "onelake.size",
            "onelake.empty",
            "onelake.extensions",
            "fabric.csv",
            "fabric.jsonl",
            "fabric.delta",
            "fabric.parquetschema",
            "fabric.sourcefiles",
            "fabric.deltaversion",
            "fabric.distinct",
            "fabric.dates",
            "fabric.blanks",
            "fabric.numeric",
        ];
        foreach (var id in fabricOnly)
        {
            matrix.Add(id, "P");
        }

        var letters = new Dictionary<char, Output>
        {
            ['P'] = Output.PySpark, ['S'] = Output.SparkSql, ['Q'] = Output.PythonSql, ['C'] = Output.Scala, ['T'] = Output.TSql,
        };

        Assert.Equal(matrix.Keys.Order(StringComparer.Ordinal), Repository.Catalog.Select(r => r.Id).Order(StringComparer.Ordinal));
        Assert.Equal(51, Repository.Catalog.Sum(r => r.Variants.Count));
        foreach (var (id, outputs) in matrix)
        {
            var recipe = Repository.Recipe(id);
            Assert.Equal(outputs.Select(l => letters[l]).ToHashSet(), recipe.Variants.Select(v => v.Output).ToHashSet());
            Assert.Equal(id == "delta.merge" ? Effect.Write : Effect.Read, recipe.Effect);
            foreach (var variant in recipe.Variants)
            {
                Target[] targets = variant.Output == Output.TSql
                    ? [Target.FabricWarehouse, Target.FabricEndpoint]
                    : fabricOnly.Contains(id) ? [Target.FabricNotebook] : [Target.FabricNotebook, Target.DatabricksNotebook];
                Assert.Equal(targets, variant.Targets);
            }
        }
    }

    [Fact]
    public void Aliases_obrigatorios_do_catalogo_estao_presentes()
    {
        // Última coluna da matriz de docs/CATALOGO.md, lida do próprio documento.
        var rows = File.ReadAllLines(Path.Combine(Repository.Root, "docs", "CATALOGO.md"))
            .Where(l => l.StartsWith("| `", StringComparison.Ordinal))
            .Select(l => l.Split('|', StringSplitOptions.TrimEntries))
            .ToList();
        Assert.Equal(Repository.Catalog.Select(r => r.Id).Order(StringComparer.Ordinal),
            rows.Select(row => row[1].Trim('`')).Order(StringComparer.Ordinal));
        foreach (var row in rows)
        {
            var recipe = Repository.Recipe(row[1].Trim('`'));
            foreach (var term in row[5].Split(", "))
            {
                Assert.Contains(term, recipe.Aliases, StringComparer.OrdinalIgnoreCase);
            }
        }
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
