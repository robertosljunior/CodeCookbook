using CodeCookbook.Core.Highlighting;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Tests;

/// <summary>O realce só pinta: precisa cobrir o texto inteiro, sem lacuna nem repetição, em qualquer entrada.</summary>
public sealed class HighlighterTests
{
    private static readonly Output[] Outputs = Enum.GetValues<Output>();

    [Fact]
    public void Trechos_cobrem_o_texto_inteiro_mesmo_cortado_ao_meio()
    {
        var random = new Random(20270101);
        foreach (var code in CatalogCode().Select(c => c.Code))
        {
            AssertCovers(code);
            for (var i = 0; i < 40; i++)
            {
                var start = random.Next(code.Length);
                AssertCovers(code.Substring(start, random.Next(code.Length - start) + 1));
            }
        }
    }

    [Fact]
    public void Texto_aleatorio_com_delimitadores_nao_trava_nem_falha()
    {
        const string Alphabet = "ab_1 \n\t\\\"'`[]().,;#-/*{}=çã$:rfSELECT";
        var random = new Random(7);
        for (var i = 0; i < 4000; i++)
        {
            AssertCovers(string.Concat(Enumerable.Range(0, random.Next(60)).Select(_ => Alphabet[random.Next(Alphabet.Length)])));
        }
    }

    [Theory]
    [InlineData(Output.PySpark, "df = spark.table(\"t\")  # nota", "table", CodeTokenKind.Function)]
    [InlineData(Output.PySpark, "df = spark.table(\"t\")  # nota", "# nota", CodeTokenKind.Comment)]
    [InlineData(Output.PySpark, "from x import y", "import", CodeTokenKind.Keyword)]
    [InlineData(Output.PythonSql, "a = spark.sql(\"SELECT 1 FROM `t`\")", "SELECT", CodeTokenKind.Keyword)]
    [InlineData(Output.PythonSql, "a = spark.sql(\"SELECT 1 FROM `t`\")", "`t`", CodeTokenKind.Identifier)]
    [InlineData(Output.PythonSql, "a = spark.sql(\"SELECT 1\\nFROM t\")", "\\n", CodeTokenKind.Escape)]
    [InlineData(Output.SparkSql, "select count(*) from t -- fim", "count", CodeTokenKind.Function)]
    [InlineData(Output.SparkSql, "select count(*) from t -- fim", "-- fim", CodeTokenKind.Comment)]
    [InlineData(Output.TSql, "SELECT TOP (10) * FROM [dbo].[t]", "[dbo]", CodeTokenKind.Identifier)]
    [InlineData(Output.TSql, "SELECT 'd''água' AS x", "'d''água'", CodeTokenKind.String)]
    [InlineData(Output.TSql, "SELECT 'C:\\' AS x", "'C:\\'", CodeTokenKind.String)]
    [InlineData(Output.Scala, "val df = spark.table(\"t\") // nota", "val", CodeTokenKind.Keyword)]
    [InlineData(Output.Scala, "val df = spark.table(\"t\") // nota", "// nota", CodeTokenKind.Comment)]
    public void Cada_linguagem_reconhece_os_seus_elementos(Output output, string code, string part, CodeTokenKind kind)
    {
        var at = code.IndexOf(part, StringComparison.Ordinal);
        Assert.Contains(CodeHighlighter.Tokenize(code, output), t => t.Kind == kind && t.Start <= at && at + part.Length <= t.Start + t.Length);
    }

    [Fact]
    public void Previa_e_codigo_sao_o_mesmo_texto_em_todo_o_catalogo()
    {
        foreach (var (result, _, code) in CatalogCode())
        {
            Assert.Equal(code, result.PreviewText);
            Assert.Equal(code, string.Concat(result.Spans.Select(s => s.Text)));
            Assert.DoesNotContain('\r', code);
            Assert.DoesNotContain('\t', code);
            Assert.DoesNotContain(code.Split('\n'), l => l.Length > 0 && l[^1] == ' ');
        }
    }

    private static IEnumerable<(RenderResult Result, Output Output, string Code)> CatalogCode() =>
        from recipe in Repository.Catalog
        from variant in recipe.Variants.Concat(recipe.Review?.Diagnostic?.Variants ?? [])
        from target in variant.Targets
        let values = recipe.Parameters.ToDictionary(p => p.Id, p => p.ExampleFor(target))
        let result = RecipeRenderer.Render(recipe, variant, target, values)
        select (result, variant.Output, result.Code!);

    private static void AssertCovers(string code)
    {
        foreach (var output in Outputs)
        {
            var position = 0;
            foreach (var token in CodeHighlighter.Tokenize(code, output))
            {
                Assert.Equal(position, token.Start);
                Assert.True(token.Length > 0);
                position += token.Length;
            }

            Assert.Equal(code.Length, position);
            foreach (var literal in CodeHighlighter.Literals(code, output))
            {
                Assert.True(literal.Start < literal.ContentStart && literal.ContentStart <= literal.ContentEnd
                    && literal.ContentEnd < literal.End && literal.End <= code.Length);
            }
        }
    }
}
