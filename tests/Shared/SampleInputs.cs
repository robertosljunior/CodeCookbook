using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Testing;

/// <summary>
/// Entradas fictícias que exercitam todos os campos do catálogo. Servem aos testes de sintaxe e aos
/// arquivos gerados para conferência em outras ferramentas.
/// </summary>
internal static class SampleInputs
{
    public static IReadOnlyList<string> Kinds { get; } =
        ["exemplo", "so-obrigatorios", "uma-coluna", "acentos", "palavras-reservadas", "nome-completo"];

    public static Dictionary<string, string> For(Recipe recipe, Target target, string kind) =>
        recipe.Parameters.ToDictionary(p => p.Id, p => Value(recipe, p, target, kind));

    private static string Value(Recipe recipe, RecipeParameter parameter, Target target, string kind)
    {
        // Receitas com dois campos do mesmo tipo exigem valores diferentes em cada um.
        var isSecond = recipe.Parameters.First(p => p.Type == parameter.Type) != parameter;
        var example = parameter.ExampleFor(target);
        return (kind, parameter.Type) switch
        {
            ("so-obrigatorios", _) => parameter.Required ? example : "",
            ("uma-coluna", ParameterType.Columns) => example.Split(',')[0],
            ("acentos", ParameterType.Table) => isSecond ? "região.histórico" : "região.situação",
            ("acentos", ParameterType.Column) => isSecond ? "número" : "emissão",
            ("acentos", ParameterType.Columns) => isSecond ? "situação, preço" : "código, descrição",
            ("acentos", ParameterType.Path) => """Files/região sul/d'água "2026" $x {y} \z.parquet""",
            ("palavras-reservadas", ParameterType.Table) => isSecond ? "select.group" : "order.table",
            ("palavras-reservadas", ParameterType.Column) => isSecond ? "from" : "select",
            ("palavras-reservadas", ParameterType.Columns) => isSecond ? "set, values" : "group, user, where",
            ("nome-completo", ParameterType.Table) => string.Join('.', new[] { "ws_analitico", "lh_vendas", "bronze", isSecond ? "devolucoes" : "pedidos" }
                .TakeLast(Math.Min(parameter.MaxParts ?? int.MaxValue, target.Info().MaxTableParts))),
            _ => example,
        };
    }
}
