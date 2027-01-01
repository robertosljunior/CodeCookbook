using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Rendering;

/// <summary>Conversor tipado de um valor para um trecho de código de um dialeto.</summary>
/// <param name="Name">Nome usado no marcador do modelo.</param>
/// <param name="Accepts">Tipos de campo que o formato sabe converter.</param>
/// <param name="Outputs">Saídas em que o resultado pode ser válido, também em SQL dentro de um texto.</param>
/// <param name="AllowsMissing">Aceita campo opcional vazio, produzindo texto vazio.</param>
public sealed record TemplateFormat(
    string Name,
    IReadOnlyList<ParameterType> Accepts,
    IReadOnlyList<Output> Outputs,
    bool AllowsMissing,
    Func<ParameterValue, string> Apply);

/// <summary>
/// Lista fechada de formatos. Cláusulas opcionais e listas de atribuição são construtores daqui,
/// nunca texto livre vindo da receita. Nenhum formato aceita SQL arbitrário como nome.
/// </summary>
public static class TemplateFormats
{
    private static readonly ParameterType[] Table = [ParameterType.Table];
    private static readonly ParameterType[] Columns = [ParameterType.Columns, ParameterType.Column];
    private static readonly ParameterType[] Names = [ParameterType.Table, ParameterType.Columns, ParameterType.Column];
    private static readonly ParameterType[] Number = [ParameterType.Integer];
    private static readonly ParameterType[] FreeText = [ParameterType.Path, ParameterType.Text];

    private static readonly Output[] SparkSql = [Output.SparkSql, Output.PythonSql];
    private static readonly Output[] Python = [Output.PySpark, Output.PythonSql, Output.Python];
    private static readonly Output[] Scala = [Output.Scala];
    private static readonly Output[] TSql = [Output.TSql];

    // Nomes delimitados também aparecem em SQL escrito dentro de um texto Python ou Scala.
    private static readonly Output[] WithBackticks = [Output.SparkSql, Output.PythonSql, Output.PySpark, Output.Scala, Output.Text, Output.Python];
    private static readonly Output[] WithBrackets = [Output.TSql, Output.Text];

    /// <summary>Formatos que escrevem a mesma coisa, cada um na sua linguagem.</summary>
    private static readonly string[][] Equivalents =
    [
        ["sparkTable", "tsqlTable"],
        ["sparkColumns", "tsqlColumns"],
        ["sparkName", "tsqlName"],
        ["sparkTablePy", "sparkTableScala"],
        ["pyColumns", "scalaColumns"],
        ["pyString", "scalaString", "sparkString", "tsqlString"],
    ];

    private static readonly FrozenDictionary<string, TemplateFormat> ByName = new TemplateFormat[]
    {
        // Spark SQL
        new("sparkTable", Table, WithBackticks, false, static v => SparkName(v.Parts)),
        new("sparkColumns", Columns, WithBackticks, false, static v => Join(v, ", ", Backtick)),
        new("sparkName", Names, WithBackticks, false, static v => DelimitAsNeeded(v, ReservedWords.Spark, Backtick)),
        new("sparkNullCounts", Columns, SparkSql, false,
            static v => Join(v, ",\n  ", static c => $"COUNT(CASE WHEN {Backtick(c)} IS NULL THEN 1 END) AS {Backtick(c)}")),
        new("sparkAnyNull", Columns, SparkSql, false, static v => Join(v, " OR ", static c => $"{Backtick(c)} IS NULL")),
        new("sparkJoinOn", Columns, SparkSql, false,
            static v => Join(v, "\n  AND ", static c => $"e.{Backtick(c)} = d.{Backtick(c)}")),
        new("sparkLimit", Number, SparkSql, true, static v => $"\nLIMIT {v.Text}"),
        new("mergeOn", Columns, SparkSql, false,
            static v => Join(v, "\n  AND ", static c => $"destino.{Backtick(c)} = origem.{Backtick(c)}")),
        new("mergeSet", Columns, SparkSql, false,
            static v => Join(v, ",\n    ", static c => $"{Backtick(c)} = origem.{Backtick(c)}")),
        new("mergeSourceColumns", Columns, SparkSql, false, static v => Join(v, ", ", static c => $"origem.{Backtick(c)}")),

        // Em um texto do Python, a barra do escape seria consumida antes de chegar ao SQL.
        new("sparkString", FreeText, [Output.SparkSql], false, static v => SparkString(v.Text)),

        // PySpark
        new("sparkTablePy", Table, Python, false, static v => PythonString(SparkName(v.Parts))),
        new("pyColumns", Columns, Python, false, static v => Join(v, ", ", PythonString)),
        new("pyString", FreeText, Python, false, static v => PythonString(v.Text)),

        // Scala
        new("sparkTableScala", Table, Scala, false, static v => ScalaString(SparkName(v.Parts))),
        new("scalaColumns", Columns, Scala, false, static v => Join(v, ", ", ScalaString)),
        new("scalaString", FreeText, Scala, false, static v => ScalaString(v.Text)),

        // PySpark e Scala têm a mesma chamada
        new("dfLimit", Number, [Output.PySpark, Output.Scala], true, static v => $".limit({v.Text})"),

        // T-SQL
        new("tsqlTable", Table, WithBrackets, false, static v => string.Join('.', v.Parts.Select(Bracket))),
        new("tsqlColumns", Columns, WithBrackets, false, static v => Join(v, ", ", Bracket)),
        new("tsqlName", Names, WithBrackets, false, static v => DelimitAsNeeded(v, ReservedWords.Tsql, Bracket)),
        new("tsqlNullCounts", Columns, TSql, false,
            static v => Join(v, ",\n  ", static c => $"COUNT_BIG(CASE WHEN {Bracket(c)} IS NULL THEN 1 END) AS {Bracket(c)}")),
        new("tsqlTop", Number, TSql, true, static v => $"TOP ({v.Text}) "),
        new("tsqlString", FreeText, TSql, false, static v => TsqlString(v.Text)),

        // Qualquer saída
        new("integer", Number, Enum.GetValues<Output>(), false, static v => v.Text),
        new("plain", Enum.GetValues<ParameterType>(), Enum.GetValues<Output>(), false, static v => v.Text),
    }.ToFrozenDictionary(f => f.Name, StringComparer.Ordinal);

    public static IReadOnlyCollection<string> All => ByName.Keys;

    public static TemplateFormat? Find(string name) => ByName.GetValueOrDefault(name);

    /// <summary>O próprio formato, se ele serve para a saída, ou o que escreve a mesma coisa nela. Nulo quando não há.</summary>
    public static string? EquivalentIn(string name, Output output) =>
        new[] { name }.Concat(Equivalents.FirstOrDefault(e => e.Contains(name)) ?? []).FirstOrDefault(n => Find(n)?.Outputs.Contains(output) == true);

    /// <summary>Literal Python entre aspas duplas. Também é usado pelo invólucro <c>spark.sql</c>.</summary>
    public static string PythonString(string text) => $"\"{EscapeDoubleQuoted(text)}\"";

    /// <summary>
    /// Escape comum a Python e Scala para literais simples entre aspas duplas. A conversão é caractere a
    /// caractere, então escapar trechos separados equivale a escapar o texto inteiro.
    /// </summary>
    public static string EscapeDoubleQuoted(string text)
    {
        var builder = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            switch (c)
            {
                case '\\':
                    builder.Append(@"\\");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (char.IsControl(c))
                    {
                        builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        return builder.ToString();
    }

    private static string ScalaString(string text) => $"\"{EscapeDoubleQuoted(text)}\"";

    /// <summary>
    /// Literal do Spark SQL. No Spark 3.5 aspas dobradas viram dois literais vizinhos e a aspa se perde,
    /// então o escape usa barra invertida, aceita também nas versões mais novas.
    /// </summary>
    private static string SparkString(string text) =>
        $"'{text.Replace("\\", @"\\", StringComparison.Ordinal).Replace("'", @"\'", StringComparison.Ordinal)}'";

    /// <summary>Literal T-SQL. A barra invertida não tem significado especial neste dialeto.</summary>
    private static string TsqlString(string text) => $"'{text.Replace("'", "''", StringComparison.Ordinal)}'";

    private static string SparkName(IEnumerable<string> parts) => string.Join('.', parts.Select(Backtick));

    // Crase e colchete são rejeitados na validação. Dobrar aqui mantém o formato correto por si só.
    private static string Backtick(string name) => $"`{name.Replace("`", "``", StringComparison.Ordinal)}`";

    private static string Bracket(string name) => $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";

    /// <summary>
    /// Nome sem delimitador enquanto o dialeto permite. É o formato usado quando o código colado não tinha
    /// delimitadores, para que ele continue como a pessoa escreveu.
    /// </summary>
    private static string DelimitAsNeeded(ParameterValue value, FrozenSet<string> reserved, Func<string, string> delimit) =>
        string.Join(value.Type == ParameterType.Table ? "." : ", ", value.Parts.Select(p => Ascii.IsValid(p) && !reserved.Contains(p) ? p : delimit(p)));

    private static string Join(ParameterValue value, string separator, Func<string, string> convert) =>
        string.Join(separator, value.Parts.Select(convert));
}
