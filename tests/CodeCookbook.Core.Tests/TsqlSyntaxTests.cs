using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace CodeCookbook.Core.Tests;

/// <summary>
/// Passa as saídas T-SQL pelo analisador da Microsoft para o Fabric Data Warehouse. Isso comprova a sintaxe.
/// Não executa nada e não comprova resultado, permissão nem disponibilidade de função.
/// </summary>
public sealed class TsqlSyntaxTests
{
    public static TheoryData<string> Inputs =>
    [
        "exemplo",
        "acentos",
        "palavras reservadas",
    ];

    [Theory]
    [MemberData(nameof(Inputs))]
    public void Saidas_T_SQL_sao_aceitas_pelo_analisador_do_Fabric(string kind)
    {
        var count = 0;
        foreach (var recipe in Repository.Catalog)
        {
            foreach (var variant in recipe.Variants.Where(v => v.Output == Output.TSql))
            {
                foreach (var target in variant.Targets)
                {
                    var values = recipe.Parameters.ToDictionary(p => p.Id, p => Value(p, target, kind));
                    var result = RecipeRenderer.Render(recipe, variant, target, values);
                    Assert.True(result.IsValid, $"{recipe.Id}: {string.Join(" ", result.Issues.Select(i => i.Message))}");

                    var fragment = new TSqlFabricDWParser(initialQuotedIdentifiers: true).Parse(new StringReader(result.Code!), out var errors);
                    Assert.True(errors.Count == 0, $"{recipe.Id}: {string.Join(" ", errors.Select(e => $"linha {e.Line}: {e.Message}"))}\n{result.Code}");
                    var statement = Assert.Single(Assert.Single(Assert.IsType<TSqlScript>(fragment).Batches).Statements);
                    Assert.IsType<SelectStatement>(statement);
                    count++;
                }
            }
        }

        // Quatro tarefas têm T-SQL, cada uma em dois destinos.
        Assert.Equal(8, count);
    }

    [Fact]
    public void O_analisador_usado_recusa_sintaxe_errada()
    {
        new TSqlFabricDWParser(initialQuotedIdentifiers: true).Parse(new StringReader("SELECT FROM [a] GROUP"), out var errors);
        Assert.NotEmpty(errors);
    }

    private static string Value(RecipeParameter parameter, Target target, string kind) => (kind, parameter.Type) switch
    {
        ("acentos", ParameterType.Table) => "região.situação",
        ("acentos", ParameterType.Column) => "emissão",
        ("acentos", ParameterType.Columns) => "código, descrição",
        ("palavras reservadas", ParameterType.Table) => "order.table",
        ("palavras reservadas", ParameterType.Column) => "select",
        ("palavras reservadas", ParameterType.Columns) => "group, user, from",
        _ => parameter.ExampleFor(target),
    };
}
