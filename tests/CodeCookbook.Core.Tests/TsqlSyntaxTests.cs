using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;
using CodeCookbook.Testing;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace CodeCookbook.Core.Tests;

/// <summary>
/// Passa as saídas T-SQL pelo analisador da Microsoft para o Fabric Data Warehouse. Isso comprova a sintaxe.
/// Não executa nada e não comprova resultado, permissão nem disponibilidade de função.
/// </summary>
public sealed class TsqlSyntaxTests
{
    public static TheoryData<string> Inputs => [.. SampleInputs.Kinds];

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
                    var result = RecipeRenderer.Render(recipe, variant, target, SampleInputs.For(recipe, target, kind));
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

    /// <summary>Toda palavra que o analisador não lê como nome precisa sair entre colchetes.</summary>
    [Fact]
    public void Palavra_reservada_em_T_SQL_sai_sempre_delimitada()
    {
        var format = TemplateFormats.Find("tsqlName")!;
        var words = Enum.GetNames<TSqlTokenType>().Where(w => w.All(char.IsAsciiLetterOrDigit)).ToList();
        foreach (var word in words)
        {
            var name = format.Apply(new(ParameterType.Column, word, [word]));
            var fragment = new TSqlFabricDWParser(initialQuotedIdentifiers: true).Parse(new StringReader($"SELECT {name} FROM dbo.{name} GROUP BY {name}"), out var errors);
            Assert.True(errors.Count == 0, $"{name}: {string.Join(" ", errors.Select(e => e.Message))}");
            var query = (QuerySpecification)((SelectStatement)((TSqlScript)fragment).Batches[0].Statements[0]).QueryExpression;
            Assert.IsType<ColumnReferenceExpression>(Assert.IsType<SelectScalarExpression>(query.SelectElements[0]).Expression);
        }

        Assert.True(words.Count > 200);
        Assert.Equal("vendas", format.Apply(new(ParameterType.Column, "vendas", ["vendas"])));
    }

    [Fact]
    public void O_analisador_usado_recusa_sintaxe_errada()
    {
        new TSqlFabricDWParser(initialQuotedIdentifiers: true).Parse(new StringReader("SELECT FROM [a] GROUP"), out var errors);
        Assert.NotEmpty(errors);
    }
}
