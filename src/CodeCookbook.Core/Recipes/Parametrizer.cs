using System.Globalization;
using System.Text;
using CodeCookbook.Core.Highlighting;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Recipes;

/// <summary>Troca de um trecho. As posições valem para o texto antes de qualquer troca da mesma lista.</summary>
public readonly record struct TextEdit(int Start, int Length, string Replacement);

/// <summary>Palpite para o trecho selecionado. A pessoa pode mudar tudo antes de confirmar.</summary>
public sealed record ParameterSuggestion(string Value, ParameterType Type, string Label, int Occurrences);

/// <summary>
/// Transforma trechos de um código em campos, e campos de volta em texto. Com o mesmo valor do trecho
/// original, o resultado continua equivalente ao código que a pessoa colou.
/// </summary>
public static class Parametrizer
{
    private static readonly string[] TableWords = ["from", "join", "into", "table", "update", "table(", "tablename(", "forname(spark,"];

    /// <summary>Nulo quando a seleção não serve: vazia, com várias linhas ou sobre um campo já criado.</summary>
    public static ParameterSuggestion? Suggest(string code, int start, int length, Output output)
    {
        if (Pick.From(code, start, length) is not { } pick)
        {
            return null;
        }

        var type = GuessType(code, pick, output);
        var value = ValueOf(code, pick, type, output);
        return value.Length == 0 ? null : new(value, type, DefaultLabel(type), FindAll(code, pick, type).Count);
    }

    /// <summary>
    /// Trocas que criam o campo. Quando o texto entre aspas inteiro vira campo, as aspas entram na troca e
    /// passam a ser geradas com o escape correto. Nos demais casos o estilo original é mantido.
    /// </summary>
    public static IReadOnlyList<TextEdit> Extract(
        string code, int start, int length, Output output, string parameterId, ParameterType type, bool everywhere)
    {
        if (Pick.From(code, start, length) is not { } pick)
        {
            return [];
        }

        var edits = new List<TextEdit>();
        foreach (var place in everywhere ? FindAll(code, pick, type) : [pick])
        {
            var (from, to, format) = Locate(code, place, type, output);
            if (edits.Count == 0 || edits[^1].Start + edits[^1].Length <= from)
            {
                edits.Add(new(from, to - from, Template.Marker(parameterId, format)));
            }
        }

        return edits;
    }

    /// <summary>Diz o que acontece com aspas e delimitadores do trecho. Vazio quando não há nenhum.</summary>
    public static string ExplainDelimiters(string code, int start, int length, ParameterType type, Output output)
    {
        if (Pick.From(code, start, length) is not { } pick)
        {
            return "";
        }

        var (from, to, format) = Locate(code, pick, type, output);
        if (from < pick.Start || (format is "pyColumns" or "scalaColumns"))
        {
            return "As aspas ao redor entram na troca e passam a ser geradas pelo campo.";
        }

        if (format != "plain" && type is ParameterType.Table or ParameterType.Column or ParameterType.Columns)
        {
            return "Os delimitadores do trecho são recolocados pelo campo.";
        }

        return from > 0 && to < code.Length && code[from - 1] is '"' or '\'' && code[to] is '"' or '\''
            ? "As aspas ao redor continuam no código."
            : "";
    }

    /// <summary>O valor que o campo deve ter para reproduzir o código atual.</summary>
    public static string ValueOf(string code, int start, int length, ParameterType type, Output output) =>
        Pick.From(code, start, length) is { } pick ? ValueOf(code, pick, type, output) : "";

    /// <summary>Trocas que removem um campo, devolvendo ao código o texto do exemplo.</summary>
    public static IReadOnlyList<TextEdit> Inline(string code, RecipeParameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);

        var value = ParameterReader.Read(parameter with { Required = false }, parameter.Example, Target.Generic).Value;
        var edits = new List<TextEdit>();
        var position = 0;
        foreach (var (at, length, id, format) in Template.FindMarkers(code))
        {
            if (id != parameter.Id || at < position)
            {
                continue;
            }

            var text = value is not null && TemplateFormats.Find(format) is { } f && f.Accepts.Contains(parameter.Type)
                ? f.Apply(value)
                : parameter.Example;
            edits.Add(new(at, length, text));
            position = at + length;
        }

        return edits;
    }

    public static string Apply(string code, IReadOnlyList<TextEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(edits);

        var builder = new StringBuilder(code.Length);
        var position = 0;
        foreach (var edit in edits)
        {
            builder.Append(code, position, edit.Start - position).Append(edit.Replacement);
            position = edit.Start + edit.Length;
        }

        return builder.Append(code, position, code.Length - position).ToString();
    }

    /// <summary>Identificador a partir do rótulo, sem acento e sem repetir os que já existem.</summary>
    public static string NewId(string label, IReadOnlyCollection<string> used)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(used);

        var builder = new StringBuilder();
        foreach (var c in label.Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && builder.Length > 0 && builder[^1] != '_')
            {
                builder.Append('_');
            }
        }

        var stem = builder.ToString().Trim('_');
        stem = stem.Length == 0 ? "campo" : char.IsAsciiDigit(stem[0]) ? "campo_" + stem : stem;
        stem = stem.Length > 36 ? stem[..36].TrimEnd('_') : stem;
        var id = stem;
        for (var n = 2; used.Contains(id); n++)
        {
            id = $"{stem}_{n}";
        }

        return id;
    }

    public static string DefaultLabel(ParameterType type) => type switch
    {
        ParameterType.Table => "Tabela",
        ParameterType.Column => "Coluna",
        ParameterType.Columns => "Colunas",
        ParameterType.Integer => "Quantidade",
        ParameterType.Path => "Caminho",
        _ => "Valor",
    };

    private static ParameterType GuessType(string code, Pick pick, Output output)
    {
        var text = pick.Text(code);

        // Zero à esquerda e números fora do limite perderiam algo na conversão.
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 && text[0] != '0')
        {
            return ParameterType.Integer;
        }

        var isValue = IsValue(code, pick, output);
        var names = SplitNames(text);
        if (!isValue && names.Count > 1 && names.TrueForAll(IsName))
        {
            return ParameterType.Columns;
        }

        if (text.AsSpan().ContainsAny('/', '\\'))
        {
            return ParameterType.Path;
        }

        if (isValue)
        {
            return ParameterType.Text;
        }

        var parts = Undelimited(text).Split('.');
        if (!Array.TrueForAll(parts, IsName))
        {
            return ParameterType.Text;
        }

        return parts.Length > 1 || FollowsTableWord(code, pick.Start) ? ParameterType.Table : ParameterType.Column;
    }

    /// <summary>O trecho é um texto que a própria sintaxe mostra ser um valor, e não um nome.</summary>
    private static bool IsValue(string code, Pick pick, Output output)
    {
        foreach (var literal in CodeHighlighter.Literals(code, output))
        {
            if (literal.ContentStart != pick.Start || literal.ContentEnd != pick.End)
            {
                continue;
            }

            if (output is Output.SparkSql or Output.TSql || literal.IsNested)
            {
                // Aspas duplas em T-SQL delimitam nomes, não textos.
                return output != Output.TSql || code[literal.Start] == '\'';
            }

            var before = code.AsSpan(0, literal.Start).TrimEnd();
            return before.EndsWith("==") || before.EndsWith("!=") || before.EndsWith("<") || before.EndsWith(">")
                || before.EndsWith("<=") || before.EndsWith(">=") || before.EndsWith("lit(") || before.EndsWith("isin(");
        }

        return false;
    }

    private static bool FollowsTableWord(string code, int start)
    {
        var before = code.AsSpan(0, start).TrimEnd("\"'`[ \t\n");
        foreach (var word in TableWords)
        {
            if (before.EndsWith(word, StringComparison.OrdinalIgnoreCase)
                && (before.Length == word.Length || !IsNameCharacter(before[^(word.Length + 1)])))
            {
                return true;
            }
        }

        return false;
    }

    private static string ValueOf(string code, Pick pick, ParameterType type, Output output)
    {
        var text = pick.Text(code);
        switch (type)
        {
            case ParameterType.Columns:
                return string.Join(", ", SplitNames(text));
            case ParameterType.Table or ParameterType.Column:
                return Undelimited(text);
            case ParameterType.Path or ParameterType.Text
                when Locate(code, pick, type, output).Format != "plain" && WholeLiteral(code, pick, output) is { } literal:
                return output == Output.TSql ? text.Replace("''", "'", StringComparison.Ordinal)
                    : IsRaw(code, literal) ? text
                    : Unescape(text);
            default:
                return text;
        }
    }

    private static (int From, int To, string Format) Locate(string code, Pick pick, ParameterType type, Output output)
    {
        var text = pick.Text(code);
        switch (type)
        {
            case ParameterType.Integer:
                return (pick.Start, pick.End, "integer");

            case ParameterType.Table or ParameterType.Column or ParameterType.Columns
                when DelimitedFormat(text, type, output) is { } delimited:
                return (pick.Start, pick.End, delimited);

            case ParameterType.Columns when ListFormat(output) is { } list && SpannedLiterals(code, pick, output) is { } span:
                return (span.From, span.To, list);

            case ParameterType.Path or ParameterType.Text
                when TextFormat(output) is { } quoted
                    && WholeLiteral(code, pick, output) is { } literal
                    && CanRegenerate(code, literal, text, output):
                return (literal.Start, literal.End, quoted);

            default:
                return (pick.Start, pick.End, "plain");
        }
    }

    /// <summary>
    /// Nomes que já vinham com crases ou colchetes continuam delimitados. Quando só parte deles vinha, o campo
    /// escreve todos sem delimitador, o que dá no mesmo para os nomes simples aceitos aqui.
    /// </summary>
    private static string? DelimitedFormat(string text, ParameterType type, Output output)
    {
        var isTable = type == ParameterType.Table;
        var format = output != Output.TSql && text.Contains('`', StringComparison.Ordinal) ? isTable ? "sparkTable" : "sparkColumns"
            : output is Output.TSql or Output.Text && text.Contains('[', StringComparison.Ordinal) ? isTable ? "tsqlTable" : "tsqlColumns"
            : null;
        if (format is null)
        {
            return null;
        }

        IReadOnlyList<string> names = isTable ? Undelimited(text).Split('.') : SplitNames(text);
        var written = TemplateFormats.Find(format)!.Apply(new(type, text, names));
        return WithoutSpaces(written) == WithoutSpaces(text) ? format : null;

        static string WithoutSpaces(string value) => string.Concat(value.Where(static c => !char.IsWhiteSpace(c)));
    }

    private static string? ListFormat(Output output) => output switch
    {
        Output.PySpark or Output.PythonSql => "pyColumns",
        Output.Scala => "scalaColumns",
        _ => null,
    };

    private static string? TextFormat(Output output) => output switch
    {
        Output.PySpark or Output.PythonSql => "pyString",
        Output.Scala => "scalaString",
        Output.SparkSql => "sparkString",
        Output.TSql => "tsqlString",
        _ => null,
    };

    /// <summary>O texto entre aspas cujo conteúdo é exatamente a seleção.</summary>
    private static CodeLiteral? WholeLiteral(string code, Pick pick, Output output)
    {
        foreach (var literal in CodeHighlighter.Literals(code, output))
        {
            // Aspas duplas em T-SQL delimitam nomes, não textos.
            if (!literal.IsNested && literal.ContentStart == pick.Start && literal.ContentEnd == pick.End
                && !(output == Output.TSql && code[literal.Start] == '"'))
            {
                return literal;
            }
        }

        return null;
    }

    /// <summary>Um ou mais textos entre aspas vizinhos, como <c>"loja_id", "pedido_id"</c>.</summary>
    private static (int From, int To)? SpannedLiterals(string code, Pick pick, Output output)
    {
        CodeLiteral? first = null, last = null;
        foreach (var literal in CodeHighlighter.Literals(code, output))
        {
            if (!literal.IsNested && (literal.ContentStart == pick.Start || literal.Start == pick.Start))
            {
                first = literal;
            }

            if (!literal.IsNested && first is not null && (literal.ContentEnd == pick.End || literal.End == pick.End))
            {
                last = literal;
            }
        }

        return first is { } a && last is { } b ? (a.Start, b.End) : null;
    }

    /// <summary>
    /// Só assume as aspas quando sabe escrever o mesmo texto de novo. Interpolação e escapes como \n
    /// ficam como estão no código original.
    /// </summary>
    private static bool CanRegenerate(string code, CodeLiteral literal, string content, Output output)
    {
        var prefix = code.AsSpan(literal.Start, literal.ContentStart - literal.Start);
        if (prefix.ContainsAny('f', 'F') || prefix.ContainsAny('b', 'B'))
        {
            return false;
        }

        if (output == Output.TSql || IsRaw(code, literal))
        {
            return true;
        }

        // No Spark 3.5 a aspa dobrada separa dois textos vizinhos. No Spark 4 é um escape.
        if (output == Output.SparkSql && content.Contains(new string(code[literal.Start], 2), StringComparison.Ordinal))
        {
            return false;
        }

        for (var i = content.IndexOf('\\', StringComparison.Ordinal); i >= 0; i = content.IndexOf('\\', i + 2))
        {
            if (i + 1 >= content.Length || content[i + 1] is not ('\\' or '"' or '\''))
            {
                return false;
            }

            if (i + 2 >= content.Length)
            {
                break;
            }
        }

        return true;
    }

    private static bool IsRaw(string code, CodeLiteral literal) =>
        code.AsSpan(literal.Start, literal.ContentStart - literal.Start).ContainsAny('r', 'R');

    private static string Unescape(string content)
    {
        var builder = new StringBuilder(content.Length);
        for (var i = 0; i < content.Length; i++)
        {
            if (content[i] == '\\' && i + 1 < content.Length && content[i + 1] is '\\' or '"' or '\'')
            {
                i++;
            }

            builder.Append(content[i]);
        }

        return builder.ToString();
    }

    /// <summary>A própria seleção e as demais ocorrências do mesmo texto como palavra inteira.</summary>
    private static List<Pick> FindAll(string code, Pick pick, ParameterType type)
    {
        var text = pick.Text(code);
        var markers = Template.FindMarkers(code).ToList();
        var places = new List<Pick>();
        for (var at = code.IndexOf(text, StringComparison.Ordinal); at >= 0; at = code.IndexOf(text, at + text.Length, StringComparison.Ordinal))
        {
            var end = at + text.Length;
            var isWhole = (at == 0 || !Continues(code[at - 1], text[0], type)) && (end == code.Length || !Continues(code[end], text[^1], type));
            if (at == pick.Start || (isWhole && !markers.Exists(m => at < m.Start + m.Length && m.Start < end)))
            {
                places.Add(new(at, end));
            }
        }

        return places;
    }

    private static bool Continues(char neighbor, char edge, ParameterType type) =>
        (IsNameCharacter(edge) && IsNameCharacter(neighbor)) || (neighbor == '.' && type is ParameterType.Table or ParameterType.Integer);

    private static List<string> SplitNames(string text) =>
        [.. text.Split([',', '\n', '\t'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Undelimited).Where(n => n.Length > 0)];

    /// <summary>Retira o par de delimitadores de cada parte do nome. Uma aspa no meio do texto não é delimitador.</summary>
    private static string Undelimited(string text) => string.Join('.', text.Split('.').Select(static part =>
    {
        var name = part.Trim();
        var closing = name.Length > 2 ? name[0] switch { '"' => '"', '\'' => '\'', '`' => '`', '[' => ']', _ => '\0' } : '\0';
        return closing != '\0' && name[^1] == closing ? name[1..^1] : name;
    }));

    private static bool IsName(string text) => text.Length > 0 && !char.IsAsciiDigit(text[0]) && text.All(IsNameCharacter);

    private static bool IsNameCharacter(char c) => c == '_' || char.IsLetterOrDigit(c);

    /// <summary>Seleção sem espaços nem aspas externas.</summary>
    private readonly record struct Pick(int Start, int End)
    {
        public string Text(string code) => code[Start..End];

        public static Pick? From(string code, int start, int length)
        {
            ArgumentNullException.ThrowIfNull(code);

            var (from, to) = (Math.Clamp(start, 0, code.Length), Math.Clamp(start + length, 0, code.Length));
            while (from < to && char.IsWhiteSpace(code[from]))
            {
                from++;
            }

            while (to > from && char.IsWhiteSpace(code[to - 1]))
            {
                to--;
            }

            // Uma aspa de cada lado é parte da seleção, não do valor. Em uma lista as aspas são de cada nome.
            if (to - from > 2 && code[from] is '"' or '\'' && code[to - 1] == code[from] && code.IndexOf(code[from], from + 1, to - from - 2) < 0)
            {
                (from, to) = (from + 1, to - 1);
            }

            if (from >= to || Template.FindMarkers(code).Any(m => from < m.Start + m.Length && m.Start < to))
            {
                return null;
            }

            // Várias linhas só fazem sentido para uma lista de nomes.
            return code.IndexOf('\n', from, to - from) >= 0 && !SplitNames(code[from..to]).TrueForAll(IsName) ? null : new(from, to);
        }
    }
}
