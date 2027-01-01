using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Tests;

/// <summary>Modelos de passagem única, escapes por dialeto e preservação do código literal.</summary>
public sealed class TemplateTests
{
    [Theory]
    [InlineData("SELECT 1")]
    [InlineData("df = {{\"a\": 1}}")]
    [InlineData("{{ config(materialized='table') }}")]
    [InlineData("{{campo|plain}}")]
    [InlineData("{{!campo|plain}} e {{!!campo|plain}}")]
    [InlineData("f\"{x}{{y}}\"")]
    public void Texto_literal_escapado_reproduz_o_original(string code)
    {
        Assert.Equal(code, Render(Template.Literal(code)));
        Assert.Equal(code, Render(Template.Parse(Template.EscapeLiteral(code))));
        Assert.Equal(code, Parametrizer.Apply(Template.EscapeLiteral(code), Template.UnescapeEdits(Template.EscapeLiteral(code))));
        Assert.Equal(Template.EscapeLiteral(code), Parametrizer.Apply(code, Template.EscapeEdits(code)));
    }

    [Fact]
    public void Valor_que_parece_marcador_nao_e_processado_de_novo()
    {
        var recipe = Personal("a = {{um|plain}}, b = {{dois|plain}}", ParameterType.Text, "um", "dois");
        var result = RecipeRenderer.Render(recipe, recipe.Variants[0], Target.Generic, Values(("um", "{{dois|plain}}"), ("dois", "X")));
        Assert.Equal("a = {{dois|plain}}, b = X", result.Code);
    }

    [Fact]
    public void Quebras_de_linha_do_windows_viram_LF()
    {
        Assert.Equal("a\nb\nc", Template.Literal("a\r\nb\rc").Source);
        Assert.Equal("a\nb\nc", Render(Template.Parse("a\r\nb\rc")));
    }

    [Theory]
    [InlineData("pyString", "C:\\novo \"ano\"", "\"C:\\\\novo \\\"ano\\\"\"")]
    [InlineData("scalaString", "C:\\novo \"ano\"", "\"C:\\\\novo \\\"ano\\\"\"")]
    [InlineData("sparkString", "d'água \\ b", "'d\\'água \\\\ b'")]
    [InlineData("tsqlString", "d'água \\ b", "'d''água \\ b'")]
    public void Texto_e_escapado_conforme_o_dialeto(string format, string value, string expected) =>
        Assert.Equal(expected, TemplateFormats.Find(format)!.Apply(new(ParameterType.Text, value, [value])));

    [Theory]
    [InlineData("sparkTable", "`a``b`.`c`")]
    [InlineData("sparkTablePy", "\"`a``b`.`c`\"")]
    [InlineData("sparkTableScala", "\"`a``b`.`c`\"")]
    public void Delimitador_dentro_do_nome_e_dobrado_mesmo_que_a_validacao_falhe(string format, string expected) =>
        Assert.Equal(expected, TemplateFormats.Find(format)!.Apply(new(ParameterType.Table, "a`b.c", ["a`b", "c"])));

    [Fact]
    public void Colchete_dentro_do_nome_e_dobrado_em_T_SQL() =>
        Assert.Equal("[a]]b].[c]", TemplateFormats.Find("tsqlTable")!.Apply(new(ParameterType.Table, "a]b.c", ["a]b", "c"])));

    [Theory]
    [InlineData("sparkLimit", "\nLIMIT 10")]
    [InlineData("dfLimit", ".limit(10)")]
    [InlineData("tsqlTop", "TOP (10) ")]
    public void Clausula_opcional_some_inteira_quando_o_campo_esta_vazio(string format, string expected)
    {
        var info = TemplateFormats.Find(format)!;
        Assert.True(info.AllowsMissing);
        Assert.Equal(expected, info.Apply(new(ParameterType.Integer, "10", [], 10)));

        var output = info.Outputs[0];
        var recipe = new Recipe
        {
            Id = "teste",
            Title = "Teste",
            Origin = RecipeOrigin.Personal,
            Parameters = [new() { Id = "limite", Label = "Limite", Type = ParameterType.Integer, Required = false }],
            Variants = [new() { Output = output, Targets = [Target.Generic], Body = Template.Parse($"[{{{{limite|{format}}}}}]") }],
        };
        Assert.Equal("[]", RecipeRenderer.Render(recipe, recipe.Variants[0], Target.Generic, Values()).Code);
        Assert.Equal($"[{expected}]", RecipeRenderer.Render(recipe, recipe.Variants[0], Target.Generic, Values(("limite", "10"))).Code);
    }

    [Fact]
    public void Resultado_com_problema_nao_tem_codigo_mas_tem_previa()
    {
        var recipe = Repository.Recipe("quality.duplicates");
        var result = RecipeRenderer.Render(recipe, recipe.Variants[0], Target.FabricNotebook, Values(("tabela", "bronze.pedidos")));
        Assert.False(result.IsValid);
        Assert.Null(result.Code);
        Assert.Equal("chaves", Assert.Single(result.Issues).ParameterId);
        Assert.Contains("spark.table(\"`bronze`.`pedidos`\")", result.PreviewText, StringComparison.Ordinal);
        Assert.Contains(result.Spans, s => s.Kind == SpanKind.Missing);
    }

    private static string Render(Template body)
    {
        var recipe = new Recipe
        {
            Id = "teste",
            Title = "Teste",
            Origin = RecipeOrigin.Personal,
            Variants = [new() { Output = Output.Text, Targets = [Target.Generic], Body = body }],
        };
        return RecipeRenderer.Render(recipe, recipe.Variants[0], Target.Generic, Values()).Code!;
    }

    private static Recipe Personal(string body, ParameterType type, params string[] ids) => new()
    {
        Id = "teste",
        Title = "Teste",
        Origin = RecipeOrigin.Personal,
        Parameters = [.. ids.Select(i => new RecipeParameter { Id = i, Label = i, Type = type })],
        Variants = [new() { Output = Output.Text, Targets = [Target.Generic], Body = Template.Parse(body) }],
    };

    private static Dictionary<string, string> Values(params (string Id, string Text)[] values) =>
        values.ToDictionary(v => v.Id, v => v.Text, StringComparer.Ordinal);
}
