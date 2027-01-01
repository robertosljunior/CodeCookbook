using System.Buffers;
using System.Globalization;
using System.Text;
using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Rendering;

/// <summary>Valor já validado para o destino atual.</summary>
public sealed record ParameterValue(ParameterType Type, string Text, IReadOnlyList<string> Parts, int Number = 0);

public enum IssueKind
{
    /// <summary>Campo obrigatório ainda vazio.</summary>
    Missing,

    /// <summary>Há um valor, mas ele não serve para este destino.</summary>
    Invalid,
}

public sealed record ParameterIssue(string ParameterId, IssueKind Kind, string Message);

/// <summary>Valor válido que merece atenção. Nunca impede a cópia.</summary>
public sealed record ParameterAdvice(string ParameterId, string Message);

/// <summary>Resultado da leitura. Sem valor e sem problema significa opcional não informado.</summary>
public readonly record struct ParameterReading(ParameterValue? Value, ParameterIssue? Issue, ParameterAdvice? Advice = null);

/// <summary>
/// Converte o que a pessoa digitou em valores tipados. Nunca corrige um nome em silêncio:
/// quando algo está fora do recorte do produto, explica o motivo e preserva o texto original.
/// </summary>
public static class ParameterReader
{
    private const int TsqlIdentifierLimit = 128;
    private const int SparkIdentifierLimit = 255;

    private static readonly SearchValues<char> PathWildcards = SearchValues.Create("*?[]{}");
    private static readonly char[] ColumnSeparators = [',', '\t', '\n'];
    private static readonly char[] Invisible = ['\u200B', '\u200C', '\u200D', '\u2060', '\uFEFF'];

    public static ParameterReading Read(RecipeParameter parameter, string? raw, Target target)
    {
        ArgumentNullException.ThrowIfNull(parameter);

        var text = TrimOuter(Template.NormalizeLineBreaks(raw ?? ""), parameter.Type);
        if (text.Length == 0)
        {
            return parameter.Required
                ? new(null, new ParameterIssue(parameter.Id, IssueKind.Missing, MissingMessage(parameter)))
                : default;
        }

        string? error;
        ParameterValue? value;
        switch (parameter.Type)
        {
            case ParameterType.Table:
                (value, error) = ReadTable(text, parameter, target);
                break;
            case ParameterType.Column:
                (value, error) = ReadColumn(text, parameter, target);
                break;
            case ParameterType.Columns:
                (value, error) = ReadColumns(text, parameter, target);
                break;
            case ParameterType.Integer:
                (value, error) = ReadInteger(text, parameter);
                break;
            case ParameterType.Path:
                (value, error) = ReadPath(text);
                break;
            default:
                (value, error) = ReadText(text);
                break;
        }

        if (error is not null)
        {
            return new(null, new ParameterIssue(parameter.Id, IssueKind.Invalid, error));
        }

        var advice = parameter.Type == ParameterType.Path ? AdviseOnPath(value!.Text, target.Info().Platform) : null;
        return new(value, null, advice is null ? null : new(parameter.Id, advice));
    }

    /// <summary>
    /// Confere campos que não podem coincidir, como origem e destino de um MERGE.
    /// A comparação ignora maiúsculas. O Spark faz isso com colunas. Para tabelas do Fabric e nomes em
    /// T-SQL depende do ambiente, e recusar nomes que só diferem na caixa é a escolha mais segura.
    /// </summary>
    public static ParameterIssue? CheckDistinct(
        RecipeParameter parameter, ParameterValue value, RecipeParameter other, ParameterValue otherValue)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(otherValue);

        if (parameter.Type == ParameterType.Table)
        {
            return string.Equals(value.Text, otherValue.Text, StringComparison.OrdinalIgnoreCase)
                ? new(parameter.Id, IssueKind.Invalid,
                    $"{parameter.Label} e {LowerFirst(other.Label)} são a mesma tabela. Informe tabelas diferentes.")
                : null;
        }

        var shared = value.Parts.FirstOrDefault(p => otherValue.Parts.Contains(p, StringComparer.OrdinalIgnoreCase));
        return shared is null
            ? null
            : new(parameter.Id, IssueKind.Invalid, $"“{shared}” já está em {LowerFirst(other.Label)}. Use outra coluna aqui.");
    }

    /// <summary>
    /// Um nome curto pode ser o final de um nome completo, porque o motor completa as partes que faltam.
    /// O aplicativo não tem como confirmar, então só pede conferência.
    /// </summary>
    public static ParameterAdvice? AdviseSameTable(
        RecipeParameter parameter, ParameterValue value, RecipeParameter other, ParameterValue otherValue)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(otherValue);

        if (parameter.Type != ParameterType.Table || value.Parts.Count == otherValue.Parts.Count)
        {
            return null;
        }

        var (shorter, longer) = value.Parts.Count < otherValue.Parts.Count ? (value.Parts, otherValue.Parts) : (otherValue.Parts, value.Parts);
        return shorter.SequenceEqual(longer.Skip(longer.Count - shorter.Count), StringComparer.OrdinalIgnoreCase)
            ? new(parameter.Id, $"{parameter.Label} e {LowerFirst(other.Label)} podem ser a mesma tabela. Confira os nomes completos.")
            : null;
    }

    private static string? AdviseOnPath(string path, Platform platform)
    {
        bool StartsWith(string prefix) => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

        if (path.StartsWith(@"\\", StringComparison.Ordinal) || (path.Length > 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/'))
        {
            return "Este caminho é do Windows. O notebook só lê caminhos do ambiente de dados.";
        }

        if (platform == Platform.Databricks && (StartsWith("Files/") || StartsWith("Tables/") || StartsWith("/lakehouse/")))
        {
            return "Este caminho é do Fabric. No Databricks use /Volumes/catálogo/schema/volume/pasta.";
        }

        if (platform == Platform.Fabric && (StartsWith("/Volumes/") || StartsWith("dbfs:/")))
        {
            return "Este caminho é do Databricks. No Fabric use Files/pasta ou o caminho ABFS.";
        }

        if (platform == Platform.Fabric && StartsWith("/lakehouse/default/"))
        {
            return "“/lakehouse/default/” é o caminho para pandas. No Spark use Files/pasta.";
        }

        if (platform == Platform.Fabric && StartsWith("Tables/"))
        {
            return "“Tables/” guarda tabelas Delta. Para ler uma delas, use a receita “Ler uma tabela”.";
        }

        return path.AsSpan().ContainsAny(PathWildcards) ? "No caminho, os sinais * ? [ ] { } funcionam como curingas." : null;
    }

    private static (ParameterValue?, string?) ReadTable(string text, RecipeParameter parameter, Target target)
    {
        var normalized = text.Normalize(NormalizationForm.FormC);
        if (HasDelimiter(normalized))
        {
            return (null, "Digite o nome sem crases, colchetes ou aspas. O aplicativo coloca os delimitadores.");
        }

        var parts = normalized.Split('.');
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = parts[i].Trim();
            if (parts[i].Length == 0)
            {
                return (null, "Há um ponto sobrando no nome da tabela.");
            }
        }

        foreach (var part in parts)
        {
            if (ExplainIdentifier(part, target) is { } error)
            {
                return (null, error);
            }
        }

        if (ExplainPartCount(parts.Length, parameter, target.Info()) is { } tooMany)
        {
            return (null, tooMany);
        }

        return (new(ParameterType.Table, string.Join('.', parts), parts), null);
    }

    private static string? ExplainPartCount(int count, RecipeParameter parameter, TargetInfo target)
    {
        if (count > target.MaxTableParts)
        {
            // O Fabric aceita item.schema.tabela em T-SQL. O limite de duas partes é desta versão do aplicativo.
            return target.IsTSql
                ? $"Em T-SQL, esta versão aceita {target.TableConvention}. Conecte-se ao item que tem a tabela e use só essas partes."
                : $"{target.ShortLabel} aceita até {target.MaxTableParts} partes ({target.TableConvention}). Este nome tem {count}.";
        }

        return count > parameter.MaxParts
            ? $"Esta receita aceita até {parameter.MaxParts} partes e o nome tem {count}. Deixe o lakehouse como padrão do notebook e use schema.tabela."
            : null;
    }

    private static (ParameterValue?, string?) ReadColumn(string text, RecipeParameter parameter, Target target)
    {
        var name = text.Normalize(NormalizationForm.FormC);
        if (name.IndexOfAny(ColumnSeparators) >= 0)
        {
            return (null, "Informe uma única coluna neste campo.");
        }

        return ExplainColumn(name, parameter, target) is { } error
            ? (null, error)
            : (new(ParameterType.Column, name, [name]), null);
    }

    private static (ParameterValue?, string?) ReadColumns(string text, RecipeParameter parameter, Target target)
    {
        var names = text.Normalize(NormalizationForm.FormC).Split(ColumnSeparators);
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < names.Length; i++)
        {
            var name = names[i] = names[i].Trim().Trim(Invisible);
            if (name.Length == 0)
            {
                return (null, i == names.Length - 1
                    ? "Falta uma coluna depois do último separador."
                    : "Há uma coluna vazia na lista. Remova o separador que está sobrando.");
            }

            if (ExplainColumn(name, parameter, target) is { } error)
            {
                return (null, error);
            }

            if (!seen.TryAdd(name, name))
            {
                return (null, string.Equals(seen[name], name, StringComparison.Ordinal)
                    ? $"“{name}” está repetida na lista."
                    : $"“{name}” repete “{seen[name]}”. Informe cada coluna uma única vez.");
            }
        }

        return (new(ParameterType.Columns, string.Join(", ", names), names), null);
    }

    private static (ParameterValue?, string?) ReadInteger(string text, RecipeParameter parameter)
    {
        var (min, max) = (parameter.Min ?? 1, parameter.Max ?? int.MaxValue);
        if (!text.All(char.IsAsciiDigit))
        {
            return (null, "Digite um número inteiro, só com algarismos.");
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < min || number > max)
        {
            return (null, parameter.Max is null
                ? $"Use um número a partir de {Display(min)}."
                : $"Use um número de {Display(min)} a {Display(max)}.");
        }

        return (new(ParameterType.Integer, number.ToString(CultureInfo.InvariantCulture), [], number), null);
    }

    private static (ParameterValue?, string?) ReadPath(string text)
    {
        if (ExplainSingleLine(text) is { } error)
        {
            return (null, error);
        }

        if (text.Length >= 2 && text[0] is '"' or '\'' && text[^1] == text[0])
        {
            return (null, "Cole o caminho sem as aspas. O aplicativo coloca as dele.");
        }

        return (new(ParameterType.Path, text, [text]), null);
    }

    private static (ParameterValue?, string?) ReadText(string text) =>
        ExplainSingleLine(text) is { } error ? (null, error) : (new(ParameterType.Text, text, [text]), null);

    private static string? ExplainSingleLine(string text)
    {
        if (text.Contains('\n', StringComparison.Ordinal))
        {
            return "Use uma única linha.";
        }

        return text.Any(IsHidden) || HasBrokenPair(text) ? "Há um caractere invisível no texto. Digite o valor de novo." : null;
    }

    /// <summary>Metade de um par UTF-16. Não existe em UTF-8, então o valor mudaria ao ser gravado.</summary>
    private static bool HasBrokenPair(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsSurrogate(text[i]) && !(i + 1 < text.Length && char.IsSurrogatePair(text[i], text[++i])))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Controles, separadores de linha Unicode e marcas de direção de texto. As marcas fazem o código
    /// exibido diferir do executado, e o compilador Scala as recusa.
    /// </summary>
    private static bool IsHidden(char c) =>
        char.IsControl(c) || Invisible.Contains(c) || c is '\u2028' or '\u2029' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    private static string? ExplainColumn(string name, RecipeParameter parameter, Target target)
    {
        if (name == "*")
        {
            return "Informe as colunas uma a uma. O asterisco não é aceito aqui.";
        }

        if (HasDelimiter(name))
        {
            return "Digite o nome sem crases, colchetes ou aspas. O aplicativo coloca os delimitadores.";
        }

        if (name.Contains('.', StringComparison.Ordinal))
        {
            return $"Use só o nome da coluna, sem prefixo de tabela, em “{name}”.";
        }

        if (name.Contains(' ', StringComparison.Ordinal)
            && parameter.Type == ParameterType.Columns
            && name.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 1 } words
            && words.All(w => ExplainIdentifier(w, target) is null))
        {
            return $"Separe as colunas com vírgula: {string.Join(", ", words)}.";
        }

        if (ExplainIdentifier(name, target) is { } error)
        {
            return error;
        }

        return parameter.Reserved.Contains(name, StringComparer.OrdinalIgnoreCase)
            ? $"“{name}” já é o nome de uma coluna criada por esta receita. Renomeie a coluna antes de usar."
            : null;
    }

    /// <summary>Recorte do P0: letra ou sublinhado no início, depois letras, algarismos e sublinhado.</summary>
    private static string? ExplainIdentifier(string name, Target target)
    {
        var limit = target.Info().IsTSql ? TsqlIdentifierLimit : SparkIdentifierLimit;
        if (name.Length > limit)
        {
            return $"O nome tem {name.Length} caracteres e o destino aceita até {limit}.";
        }

        if (char.IsAsciiDigit(name[0]))
        {
            return $"“{Shorten(name)}” começa com número. Nesta versão os nomes começam com letra ou sublinhado.";
        }

        foreach (var c in name)
        {
            if (c == '_' || char.IsAsciiDigit(c) || char.IsLetter(c))
            {
                continue;
            }

            var what = c switch
            {
                _ when char.IsWhiteSpace(c) => "tem espaço",
                _ when char.IsControl(c) || Invisible.Contains(c) => "tem um caractere invisível",
                _ => $"tem o caractere “{c}”",
            };
            return $"“{Shorten(name)}” {what}. Nesta versão os nomes usam letras, números e sublinhado.";
        }

        return null;
    }

    private static bool HasDelimiter(string text) => text.AsSpan().ContainsAny("`[]\"'");

    /// <summary>
    /// Remove espaços externos. Em listas, só a última quebra de linha é descartada, porque o Excel
    /// sempre a acrescenta. Um separador a mais continua visível como erro.
    /// </summary>
    private static string TrimOuter(string text, ParameterType type)
    {
        if (type != ParameterType.Columns)
        {
            return text.Trim().Trim(Invisible).Trim();
        }

        var start = text.AsSpan().TrimStart(' ');
        if (start.EndsWith("\n"))
        {
            start = start[..^1];
        }

        return start.IsWhiteSpace() ? "" : start.Trim(' ').ToString();
    }

    private static string MissingMessage(RecipeParameter parameter) => parameter.Type switch
    {
        ParameterType.Columns => $"Preencha {LowerFirst(parameter.Label)}. Separe por vírgula ou cole do Excel.",
        _ => $"Preencha {LowerFirst(parameter.Label)}.",
    };

    private static string LowerFirst(string label) =>
        label.Length > 1 && char.IsUpper(label[1]) ? label : char.ToLowerInvariant(label[0]) + label[1..];

    private static string Shorten(string text) => text.Length <= 40 ? text : string.Concat(text.AsSpan(0, 39), "…");

    private static string Display(int number) => number.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"));
}
