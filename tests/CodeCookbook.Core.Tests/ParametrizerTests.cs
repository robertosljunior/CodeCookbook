using System.Text.RegularExpressions;
using CodeCookbook.Core.Highlighting;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Tests;

/// <summary>
/// "Transformar em parâmetro" não pode mudar o código de quem colou: com o valor original no campo, o
/// resultado precisa ser o mesmo texto.
/// </summary>
public sealed class ParametrizerTests
{
    /// <summary>O trecho entre « e » é a seleção.</summary>
    public static TheoryData<string, Output, ParameterType, string, string> Cases => new()
    {
        { "df = spark.table(\"«bronze.vendas»\")", Output.PySpark, ParameterType.Table, "bronze.vendas", "df = spark.table(\"{{x|plain}}\")" },
        { "df = spark.table(«\"bronze.vendas\"»)", Output.PySpark, ParameterType.Table, "bronze.vendas", "df = spark.table(\"{{x|plain}}\")" },
        { "SELECT * FROM «bronze.vendas» WHERE a = 1", Output.SparkSql, ParameterType.Table, "bronze.vendas", "SELECT * FROM {{x|plain}} WHERE a = 1" },
        { "SELECT * FROM «`bronze`.`vendas`»", Output.SparkSql, ParameterType.Table, "bronze.vendas", "SELECT * FROM {{x|sparkTable}}" },
        { "SELECT * FROM «[dbo].[vendas]»", Output.TSql, ParameterType.Table, "dbo.vendas", "SELECT * FROM {{x|tsqlTable}}" },
        { "SELECT * FROM «vendas»", Output.SparkSql, ParameterType.Table, "vendas", "SELECT * FROM {{x|plain}}" },
        { "df.groupBy(\"«filial»\")", Output.PySpark, ParameterType.Column, "filial", "df.groupBy(\"{{x|plain}}\")" },
        { "df.groupBy(«\"loja_id\", \"pedido_id\"»)", Output.PySpark, ParameterType.Columns, "loja_id, pedido_id", "df.groupBy({{x|pyColumns}})" },
        { "df.groupBy(«\"loja_id\", \"pedido_id\"»)", Output.Scala, ParameterType.Columns, "loja_id, pedido_id", "df.groupBy({{x|scalaColumns}})" },
        { "GROUP BY «loja_id, pedido_id»", Output.SparkSql, ParameterType.Columns, "loja_id, pedido_id", "GROUP BY {{x|plain}}" },
        { "GROUP BY «`loja_id`, `pedido_id`»", Output.SparkSql, ParameterType.Columns, "loja_id, pedido_id", "GROUP BY {{x|sparkColumns}}" },
        { "df.limit(«100»)", Output.PySpark, ParameterType.Integer, "100", "df.limit({{x|integer}})" },
        { "spark.read.parquet(\"«Files/vendas/2024»\")", Output.PySpark, ParameterType.Path, "Files/vendas/2024", "spark.read.parquet({{x|pyString}})" },
        { "spark.read.parquet('«Files/vendas/2024»')", Output.PySpark, ParameterType.Path, "Files/vendas/2024", "spark.read.parquet({{x|pyString}})" },
        { "WHERE status = '«Em aberto!»'", Output.TSql, ParameterType.Text, "Em aberto!", "WHERE status = {{x|tsqlString}}" },
        { "WHERE nome = '«d''água, fria»'", Output.TSql, ParameterType.Text, "d'água, fria", "WHERE nome = {{x|tsqlString}}" },
        { "WHERE nome = '«d''água, fria»'", Output.SparkSql, ParameterType.Text, "d''água, fria", "WHERE nome = '{{x|plain}}'" },
        { "WHERE status = '«aberto»'", Output.SparkSql, ParameterType.Text, "aberto", "WHERE status = {{x|sparkString}}" },
        { "WHERE cidade = '«Natal, Recife»'", Output.TSql, ParameterType.Text, "Natal, Recife", "WHERE cidade = {{x|tsqlString}}" },
        { "SELECT \"«filial»\" FROM x", Output.TSql, ParameterType.Column, "filial", "SELECT \"{{x|plain}}\" FROM x" },
        { "df.where(F.col(\"status\") == \"«aberto»\")", Output.PySpark, ParameterType.Text, "aberto", "df.where(F.col(\"status\") == {{x|pyString}})" },
        { "df.withColumn(\"uf\", F.lit(\"«SP»\"))", Output.PySpark, ParameterType.Text, "SP", "df.withColumn(\"uf\", F.lit({{x|pyString}}))" },
        { "df.join(b, on=\"«loja_id»\")", Output.PySpark, ParameterType.Column, "loja_id", "df.join(b, on=\"{{x|plain}}\")" },
        { "spark.sql(\"SELECT 1 FROM t WHERE uf = '«SP»'\")", Output.PySpark, ParameterType.Text, "SP", "spark.sql(\"SELECT 1 FROM t WHERE uf = '{{x|plain}}'\")" },
        { "spark.sql(\"SELECT 1 FROM «bronze.t»\")", Output.PySpark, ParameterType.Table, "bronze.t", "spark.sql(\"SELECT 1 FROM {{x|plain}}\")" },
        { "df = spark.table(\"«`bronze`.`vendas`»\")", Output.PySpark, ParameterType.Table, "bronze.vendas", "df = spark.table(\"{{x|sparkTable}}\")" },
        { "spark.sql(\"SELECT «`a`, `b`» FROM t\")", Output.Scala, ParameterType.Columns, "a, b", "spark.sql(\"SELECT {{x|sparkColumns}} FROM t\")" },
        { "SELECT 1 FROM «`loja`.`vendas`»", Output.Text, ParameterType.Table, "loja.vendas", "SELECT 1 FROM {{x|sparkTable}}" },
        { "WHERE codigo = '«007»'", Output.SparkSql, ParameterType.Text, "007", "WHERE codigo = {{x|sparkString}}" },
        { "WHERE ativo = «0»", Output.SparkSql, ParameterType.Text, "0", "WHERE ativo = {{x|plain}}" },
        { "x = \"«C:\\\\dados\\nfim»\"", Output.PySpark, ParameterType.Path, "C:\\\\dados\\nfim", "x = \"{{x|plain}}\"" },
        { "x = r\"«a''b!»\"", Output.PySpark, ParameterType.Text, "a''b!", "x = {{x|pyString}}" },
        { "x = f\"{a} «Em aberto!»\"", Output.PySpark, ParameterType.Text, "Em aberto!", "x = f\"{a} {{x|plain}}\"" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Trecho_vira_campo_do_tipo_certo(string marked, Output output, ParameterType type, string value, string expected)
    {
        var (code, start, length) = Selection(marked);
        var suggestion = Parametrizer.Suggest(code, start, length, output);
        Assert.Equal((type, value), (suggestion!.Type, suggestion.Value));
        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, output, "x", type, everywhere: false));
        Assert.Equal(expected, template);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Com_o_valor_original_o_codigo_continua_equivalente(string marked, Output output, ParameterType type, string value, string expected)
    {
        var (code, start, length) = Selection(marked);
        var parameter = new RecipeParameter { Id = "x", Label = "X", Type = type, Example = value };
        var edits = Parametrizer.Extract(code, start, length, output, "x", type, everywhere: false);
        var result = Render(Parametrizer.Apply(code, edits), output, parameter, value);

        // Aspas simples em Python viram duplas e o prefixo r sai. O texto representado é o mesmo.
        Assert.Equal(code.Replace('\'', '"').Replace("r\"", "\"", StringComparison.Ordinal), result.Replace('\'', '"'));
        Assert.NotEqual("", expected);

        // Remover o campo devolve o mesmo código.
        var template = Parametrizer.Apply(code, edits);
        Assert.Equal(result, Parametrizer.Apply(template, Parametrizer.Inline(template, parameter)));
    }

    [Fact]
    public void Lista_com_delimitador_em_so_parte_dos_nomes_fica_sem_delimitador()
    {
        var (code, start, length) = Selection("SELECT «`uf`, cidade» FROM t");
        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, Output.SparkSql, "x", ParameterType.Columns, everywhere: false));
        Assert.Equal("SELECT {{x|plain}} FROM t", template);
        Assert.Equal("uf, cidade", Parametrizer.ValueOf(code, start, length, ParameterType.Columns, Output.SparkSql));
    }

    [Fact]
    public void Todas_as_ocorrencias_mudam_sem_atingir_nomes_maiores()
    {
        const string Code = "a = spark.table(\"bronze.vendas\")\nb = spark.table(\"bronze.vendas_2024\")\nc = spark.table(\"bronze.vendas\")\nd = spark.table(\"lake.bronze.vendas\")";
        var start = Code.IndexOf("bronze.vendas", StringComparison.Ordinal);
        var edits = Parametrizer.Extract(Code, start, "bronze.vendas".Length, Output.PySpark, "tabela", ParameterType.Table, everywhere: true);
        Assert.Equal(
            "a = spark.table(\"{{tabela|plain}}\")\nb = spark.table(\"bronze.vendas_2024\")\nc = spark.table(\"{{tabela|plain}}\")\nd = spark.table(\"lake.bronze.vendas\")",
            Parametrizer.Apply(Code, edits));
        Assert.Equal(2, Parametrizer.Suggest(Code, start, "bronze.vendas".Length, Output.PySpark)!.Occurrences);
    }

    [Theory]
    [InlineData("«»abc")]
    [InlineData("«   »abc")]
    [InlineData("«a = 1\nb = 2»")]
    [InlineData("x = «{{tabela|plain}}»")]
    [InlineData("«x = {{tabela|plain}}»")]
    public void Selecao_que_nao_serve_nao_cria_campo(string marked)
    {
        var (code, start, length) = Selection(marked);
        Assert.Null(Parametrizer.Suggest(code, start, length, Output.PySpark));
        Assert.Empty(Parametrizer.Extract(code, start, length, Output.PySpark, "x", ParameterType.Text, everywhere: true));
    }

    [Theory]
    [InlineData("Tabela", "tabela")]
    [InlineData("Situação do pedido", "situacao_do_pedido")]
    [InlineData("  Nº 1 ", "n_1")]
    [InlineData("2024", "campo_2024")]
    [InlineData("!!!", "campo")]
    public void Identificador_vem_do_rotulo(string label, string expected)
    {
        Assert.Equal(expected, Parametrizer.NewId(label, []));
        Assert.Equal(expected + "_2", Parametrizer.NewId(label, [expected]));
        Assert.True(RecipeReader.IsValidParameterId(Parametrizer.NewId(new string('á', 90), [])));
    }

    [Theory]
    [InlineData("x = \"«C:\\\\dados»\"", "C:\\dados")]
    [InlineData("x = r\"«C:\\dados\\novos»\"", "C:\\dados\\novos")]
    public void Escape_do_texto_original_vira_o_valor_real(string marked, string value)
    {
        var (code, start, length) = Selection(marked);
        Assert.Equal(value, Parametrizer.ValueOf(code, start, length, ParameterType.Path, Output.PySpark));
    }

    [Fact]
    public void Escape_que_o_campo_nao_sabe_regerar_fica_como_esta()
    {
        var (code, start, length) = Selection("x = \"«linha 1\\nlinha 2»\"");
        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, Output.PySpark, "x", ParameterType.Text, everywhere: false));
        Assert.Equal("x = \"{{x|plain}}\"", template);
    }

    /// <summary>
    /// Cada nome, número, texto e lista do catálogo inteiro vira campo e volta. O catálogo já usa as aspas
    /// que os formatos geram, então a igualdade é exata.
    /// </summary>
    [Fact]
    public void Qualquer_trecho_do_catalogo_pode_virar_campo_sem_mudar_o_codigo()
    {
        var checkedCount = 0;
        foreach (var (name, output, code) in Samples())
        {
            foreach (var (start, length) in Selections(code, output))
            {
                if (Parametrizer.Suggest(code, start, length, output) is not { } suggestion)
                {
                    continue;
                }

                foreach (var type in Enum.GetValues<ParameterType>())
                {
                    var value = Parametrizer.ValueOf(code, start, length, type, output);
                    var parameter = new RecipeParameter { Id = "x", Label = "X", Type = type, Example = value };
                    if (ParameterReader.Read(parameter, value, Target.Generic).Value is null)
                    {
                        Assert.True(type != suggestion.Type, $"{name}: o palpite {type} não aceita “{value}”.");
                        continue;
                    }

                    foreach (var everywhere in new[] { false, true })
                    {
                        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, output, "x", type, everywhere));
                        Assert.True(Render(template, output, parameter, value) == code, $"{name}, {type}, “{code.Substring(start, length)}”:\n{template}");
                        Assert.Equal(code, Parametrizer.Apply(template, Parametrizer.Inline(template, parameter)));
                        checkedCount++;
                    }
                }
            }
        }

        Assert.True(checkedCount > 2000, $"Só {checkedCount} trechos foram conferidos.");
    }

    private static IEnumerable<(string Name, Output Output, string Code)> Samples()
    {
        foreach (var recipe in Repository.Catalog)
        {
            foreach (var variant in recipe.Variants)
            {
                var values = recipe.ParametersOf(variant).ToDictionary(p => p.Id, p => p.ExampleFor(variant.Targets[0]));
                var result = RecipeRenderer.Render(recipe, variant, variant.Targets[0], values);
                Assert.True(result.IsValid, $"{recipe.Id}: {string.Join(" ", result.Issues.Select(i => i.Message))}");
                yield return ($"{recipe.Id}/{variant.Output}", variant.Output, result.Code!);
            }
        }
    }

    private static IEnumerable<(int Start, int Length)> Selections(string code, Output output)
    {
        foreach (var literal in CodeHighlighter.Literals(code, output))
        {
            yield return (literal.ContentStart, literal.ContentEnd - literal.ContentStart);
            yield return (literal.Start, literal.End - literal.Start);
        }

        foreach (Match match in Regex.Matches(code, @"\w+(?:(?:\.|, )\w+)*|`\w+`(?:(?:\.|, )`\w+`)*|\[\w+\](?:(?:\.|, )\[\w+\])*|""\w+""(?:, ""\w+"")+"))
        {
            yield return (match.Index, match.Length);
        }
    }

    private static (string Code, int Start, int Length) Selection(string marked)
    {
        var start = marked.IndexOf('«', StringComparison.Ordinal);
        var end = marked.IndexOf('»', StringComparison.Ordinal) - 1;
        return (marked.Remove(start, 1).Remove(end, 1), start, end - start);
    }

    private static string Render(string template, Output output, RecipeParameter parameter, string value)
    {
        var recipe = new Recipe
        {
            Id = "teste",
            Title = "Teste",
            Origin = RecipeOrigin.Personal,
            Parameters = [parameter],
            Variants = [new() { Output = output, Targets = [Target.Generic], Body = Template.Parse(template) }],
        };
        Assert.Empty(RecipeReader.Validate(recipe));
        var result = RecipeRenderer.Render(recipe, recipe.Variants[0], Target.Generic, new Dictionary<string, string> { ["x"] = value });
        Assert.True(result.IsValid, string.Join(" ", result.Issues.Select(i => i.Message)));
        return result.Code!;
    }
}
