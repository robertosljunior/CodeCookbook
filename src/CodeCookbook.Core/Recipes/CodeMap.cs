using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CodeCookbook.Core.Highlighting;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Recipes;

/// <summary>Trecho que vai virar campo, já sem as aspas, os espaços e as vírgulas que só o cercavam.</summary>
internal readonly record struct Pick(int Start, int End);

/// <summary>Intervalo do código que o marcador substitui e o formato que ele usa.</summary>
internal readonly record struct Slot(int Start, int End, string Format);

/// <summary>
/// O que cada trecho de um código é: nome, valor ou texto entre aspas. Só reconhece o bastante para criar campos.
/// Na dúvida o trecho fica como está.
/// </summary>
internal sealed partial class CodeMap
{
    /// <summary>Palavras de SQL que antecedem o nome de uma tabela.</summary>
    private static readonly string[] TableWords = ["from", "join", "into", "table", "update", "using", "optimize", "vacuum", "describe", "history", "detail"];

    /// <summary>Chamadas que leem o texto como nome de tabela do Spark, com ou sem crases.</summary>
    private static readonly string[] TableCalls =
        ["table(", "saveastable(", "insertinto(", "writeto(", "totable(", "tableexists(", "tablename(", "forname(spark,"];

    /// <summary>O que vem antes de um texto que é valor de uma coluna, e não o nome dela.</summary>
    private static readonly string[] ValueContexts =
        ["==", "!=", "<", ">", "<=", ">=", "lit(", "isin(", "contains(", "startswith(", "endswith(", "like(", "concat_ws(", "fillna(", "otherwise("];

    /// <summary>Unidades de tempo, que nas funções de data não são nomes de colunas.</summary>
    private static readonly FrozenSet<string> TimeUnits = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "year", "years", "yyyy", "yy", "quarter", "qq", "month", "months", "mm", "week", "weeks", "wk", "ww", "isoweek", "day", "days", "dd",
        "dayofyear", "dy", "weekday", "dw", "hour", "hours", "hh", "minute", "minutes", "mi", "second", "seconds", "ss", "millisecond", "ms");

    private readonly string code;
    private readonly Output output;
    private readonly IReadOnlyList<CodeLiteral> literals;
    private readonly IReadOnlyList<(int Start, int End)> markers;

    public CodeMap(string code, Output output)
    {
        ArgumentNullException.ThrowIfNull(code);

        (this.code, this.output) = (code, output);
        literals = CodeHighlighter.Literals(code, output);
        markers = Template.MarkerRanges(code);
    }

    private bool IsSqlOutput => output is Output.SparkSql or Output.TSql;

    private bool IsPython => output is Output.PySpark or Output.PythonSql or Output.Python;

    /// <summary>Nulo quando a seleção não serve: vazia, cortando um texto, com várias linhas ou sobre um campo.</summary>
    public Pick? Select(int start, int length)
    {
        var (from, to) = (Math.Clamp(start, 0, code.Length), Math.Clamp(start + length, 0, code.Length));

        // O conteúdo exato de um texto é um valor inteiro, mesmo que seja só um espaço ou uma vírgula.
        if (!literals.Any(l => l.ContentStart == from && l.ContentEnd == to))
        {
            while (from < to && IsEdge(code[from]))
            {
                from++;
            }

            while (to > from && IsEdge(code[to - 1]))
            {
                to--;
            }

            (from, to) = FixQuotes(from, to);
        }

        if (from >= to
            || markers.Any(m => from < m.End && m.Start < to)
            || literals.Any(l => Cuts(l, from, to)))
        {
            return null;
        }

        // Várias linhas só fazem sentido para uma lista de nomes.
        var pick = new Pick(from, to);
        return code.IndexOf('\n', from, to - from) < 0 || IsListOfNames(pick) ? pick : null;

        static bool IsEdge(char c) => char.IsWhiteSpace(c) || c == ',';
    }

    public string Text(Pick pick) => code[pick.Start..pick.End];

    public ParameterType GuessType(Pick pick)
    {
        var text = Text(pick);
        var isQuoted = (Enclosing(pick) is { } outer && !outer.Has(LiteralTraits.HoldsSql)) || IsEscapedText(pick);

        // Entre aspas um número pode ser um código, como um CEP, e perderia os zeros à esquerda.
        if (!isQuoted && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 && text[0] != '0')
        {
            return ParameterType.Integer;
        }

        // Em isin("SP", "RJ") a lista é de valores, que podem ter espaços e acentos.
        var isValue = IsValue(pick) || IsTimeUnit(pick);
        if (!isValue && IsListOfNames(pick) && !code.AsSpan(0, pick.Start).TrimEnd().EndsWith("isin(", StringComparison.OrdinalIgnoreCase))
        {
            return ParameterType.Columns;
        }

        if (LooksLikePath(text))
        {
            return ParameterType.Path;
        }

        var parts = Undelimited(text).Split('.');
        // Um host como onelake.dfs.fabric.microsoft.com excede o limite de partes de uma tabela.
        if (isValue || parts.Length > Target.Generic.Info().MaxTableParts || !Array.TrueForAll(parts, IsName) || (IsSql(pick) && IsKeyword(text)))
        {
            return ParameterType.Text;
        }

        // Fora das aspas, a.b em Python e Scala é um atributo.
        var isAttribute = parts.Length > 1 && !IsSqlOutput && output != Output.Text && Enclosing(pick) is null;
        return isAttribute ? ParameterType.Text
            : parts.Length > 1 || (FollowsTableWord(pick.Start) && !IsDelimitedPart(pick)) ? ParameterType.Table
            : ExplainMismatch(pick, ParameterType.Column) is null ? ParameterType.Column
            : ParameterType.Text;
    }

    /// <summary>Motivo para o trecho não servir como nome ou lista de nomes. Nulo quando serve.</summary>
    public string? ExplainMismatch(Pick pick, ParameterType type)
    {
        if (type is not (ParameterType.Table or ParameterType.Column or ParameterType.Columns))
        {
            return null;
        }

        if (type == ParameterType.Table && IsDelimitedPart(pick))
        {
            return "O trecho é só uma parte do nome da tabela. Selecione o nome inteiro ou use o tipo Coluna.";
        }

        if (type != ParameterType.Table && IsCall(pick))
        {
            return "O trecho termina no nome de uma função, não de uma coluna. Use o tipo Texto.";
        }

        var items = Items(Text(pick));
        var quoted = items.Count(IsQuoted);
        return quoted == 0 ? null
            : quoted < items.Length ? "O trecho mistura nomes e textos entre aspas. Selecione só um dos dois ou use o tipo Texto."
            : ListFormat is null || QuotedNames(pick) is null ? "Aqui o que está entre aspas é um valor, não um nome. Use o tipo Texto."
            : null;

        // Aspas duplas em T-SQL delimitam nomes.
        bool IsQuoted(string item) => item.Length > 1 && (item[0] == '\'' || (item[0] == '"' && output != Output.TSql)) && item[^1] == item[0];
    }

    public string ValueOf(Pick pick, ParameterType type)
    {
        var text = Text(pick);
        switch (type)
        {
            case ParameterType.Columns:
                return string.Join(", ", SplitNames(text));
            case ParameterType.Table or ParameterType.Column:
                return Undelimited(text);
            case ParameterType.Path or ParameterType.Text when WholeText(pick) is { } literal && CanRegenerate(literal):
                return output == Output.TSql ? text.Replace("''", "'", StringComparison.Ordinal)
                    : literal.Has(LiteralTraits.Raw) ? text
                    : Unescape(text);
            default:
                return text;
        }
    }

    public Slot Locate(Pick pick, ParameterType type)
    {
        switch (type)
        {
            case ParameterType.Integer:
                return new(pick.Start, pick.End, "integer");
            case ParameterType.Path or ParameterType.Text when TextFormat is { } format && WholeText(pick) is { } literal && CanRegenerate(literal):
                return new(literal.Start, literal.End, format);
            case ParameterType.Table or ParameterType.Column or ParameterType.Columns:
                return LocateNames(pick, type);
            default:
                return new(pick.Start, pick.End, "plain");
        }
    }

    /// <summary>A própria seleção e as demais ocorrências do mesmo valor como palavra inteira.</summary>
    public List<Pick> FindAll(Pick pick, ParameterType type)
    {
        var text = Text(pick);
        var value = ValueOf(pick, type);
        var places = new List<Pick>();
        for (var at = code.IndexOf(text, StringComparison.Ordinal); at >= 0; at = code.IndexOf(text, at + text.Length, StringComparison.Ordinal))
        {
            var place = new Pick(at, at + text.Length);
            if (at == pick.Start || (IsSameThing(place, pick, type) && ValueOf(place, type) == value))
            {
                places.Add(place);
            }
        }

        return places;
    }

    /// <summary>
    /// O <c>vendas</c> de <c>SELECT vendas.total FROM bronze.vendas</c>, que não acompanha a troca da tabela.
    /// Nulo quando não existe ou quando é um apelido, que continua valendo.
    /// </summary>
    public string? PrefixLeftBehind(Pick pick)
    {
        var parts = Undelimited(Text(pick)).Split('.');
        var name = parts[^1];
        if (parts.Length < 2 || !IsName(name) || Regex.IsMatch(code[pick.End..], $@"\A\s+(?:as\s+)?[\[`""]?{Regex.Escape(name)}\b", RegexOptions.IgnoreCase))
        {
            return null;
        }

        for (var at = code.IndexOf(name, StringComparison.Ordinal); at >= 0; at = code.IndexOf(name, at + name.Length, StringComparison.Ordinal))
        {
            var place = new Pick(at, at + name.Length);
            var (start, end) = IsInsideDelimiters(place) ? (place.Start - 1, place.End + 1) : (place.Start, place.End);
            if (end < code.Length && code[end] == '.' && (start == 0 || !(IsNameCharacter(code[start - 1]) || code[start - 1] == '.'))
                && IsSql(place) && !FollowsTableWord(start))
            {
                return name;
            }
        }

        return null;
    }

    private static bool IsName(string text) => text.Length > 0 && !char.IsAsciiDigit(text[0]) && text.All(IsNameCharacter);

    private static bool IsNameCharacter(char c) => c == '_' || char.IsLetterOrDigit(c);

    private static string[] Items(string text) => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private List<string> SplitNames(string text) => [.. Items(text).Select(Undelimited)];

    /// <summary>Retira o par de delimitadores de cada parte do nome. Uma aspa no meio do texto não é delimitador.</summary>
    private string Undelimited(string text) => string.Join('.', text.Split('.').Select(part =>
    {
        var name = part.Trim();
        // Em Python, dados[chave] é indexação. Os colchetes fazem parte da expressão.
        var closing = name.Length > 2 ? name[0] switch
        {
            '"' => '"',
            '\'' => '\'',
            '`' => '`',
            '[' when output is Output.TSql or Output.Text => ']',
            _ => '\0',
        } : '\0';
        return closing != '\0' && name[^1] == closing && name[1..^1].Trim().Length == name.Length - 2 ? name[1..^1] : name;
    }));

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

    /// <summary>Barras também aparecem em datas, como dd/MM/yyyy, e em separadores entre espaços.</summary>
    private static bool LooksLikePath(string text) =>
        (text.Contains('/', StringComparison.Ordinal) || text.Contains(@":\", StringComparison.Ordinal) || NetworkPath().IsMatch(text))
        && text.Trim().Length == text.Length
        && text.Any(char.IsLetterOrDigit)
        && !DatePattern().IsMatch(text);

    [GeneratedRegex(@"\A(?:[dMyHhmsS/\-:. ]+|\d{1,4}/\d{1,2}(?:/\d{1,4})?)\z")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"\A\\\\[\w.-]+\\")]
    private static partial Regex NetworkPath();

    [GeneratedRegex(@"\boption\(\s*(?<q>[""'])[^""']*\k<q>\s*,\s*\z", RegexOptions.RightToLeft)]
    private static partial Regex OptionValue();

    /// <summary>Aspas que a seleção incluiu ou esqueceu. Em uma lista elas são de cada item.</summary>
    private (int From, int To) FixQuotes(int from, int to)
    {
        if (output == Output.Text)
        {
            // Sem conhecer a linguagem, só uma aspa de cada lado é segura de interpretar.
            return to - from > 2 && code[from] is '"' or '\'' && code[to - 1] == code[from] && code.IndexOf(code[from], from + 1, to - from - 2) < 0
                ? (from + 1, to - 1)
                : (from, to);
        }

        foreach (var literal in literals)
        {
            if (from == literal.ContentStart && to > literal.ContentEnd)
            {
                from = literal.Start;
            }

            if (to == literal.ContentEnd && from < literal.ContentStart)
            {
                to = literal.End;
            }
        }

        // Com as aspas de um texto só, o que interessa é o conteúdo. A seleção pode ter deixado de fora o prefixo.
        foreach (var literal in literals)
        {
            var isOpening = from >= literal.Start && from < literal.ContentStart && (from == literal.Start || code[from] is '"' or '\'');
            if (to == literal.End && (isOpening || (from == literal.Start - 1 && IsNationalPrefix(from))))
            {
                return (literal.ContentStart, literal.ContentEnd);
            }
        }

        return (from, to);
    }

    /// <summary>A seleção começa ou termina no meio de um texto, do prefixo dele ou de um escape.</summary>
    private bool Cuts(CodeLiteral literal, int from, int to)
    {
        if (to == literal.Start && IsNationalPrefix(to - 1))
        {
            return true;
        }

        if (from >= literal.End || to <= literal.Start || (from <= literal.Start && literal.End <= to))
        {
            return false;
        }

        if (from < literal.ContentStart || to > literal.ContentEnd)
        {
            return true;
        }

        var isSql = IsSqlOutput || literal.IsNested;
        for (var i = literal.ContentStart; i < literal.ContentEnd;)
        {
            var isPair = i + 1 < literal.ContentEnd
                && ((code[i] == '\\' && !literal.Has(LiteralTraits.Raw)) || (isSql && code[i] == code[literal.ContentEnd] && code[i + 1] == code[i]));
            if (isPair && (from == i + 1 || to == i + 1))
            {
                return true;
            }

            i += isPair ? 2 : 1;
        }

        return false;
    }

    /// <summary>O N de N'texto' em T-SQL, que não é um nome.</summary>
    private bool IsNationalPrefix(int at) =>
        output == Output.TSql && at >= 0 && code[at] is 'N' or 'n' && (at == 0 || !IsNameCharacter(code[at - 1]));

    /// <summary>O texto entre aspas mais interno que contém o trecho.</summary>
    private CodeLiteral? Enclosing(Pick pick) => Find(l => l.ContentStart <= pick.Start && pick.End <= l.ContentEnd);

    /// <summary>O texto cujo conteúdo é exatamente o trecho.</summary>
    private CodeLiteral? Whole(Pick pick) => Find(l => l.ContentStart == pick.Start && l.ContentEnd == pick.End);

    /// <summary>Um texto inteiro que pode ser gerado de novo com aspas. Aspas duplas em T-SQL delimitam nomes.</summary>
    private CodeLiteral? WholeText(Pick pick) =>
        Whole(pick) is { IsNested: false } literal && !(output == Output.TSql && code[literal.ContentEnd] == '"') ? literal : null;

    private CodeLiteral? Find(Func<CodeLiteral, bool> predicate)
    {
        // Os textos aninhados vêm depois do texto que os contém.
        for (var i = literals.Count - 1; i >= 0; i--)
        {
            if (predicate(literals[i]))
            {
                return literals[i];
            }
        }

        return null;
    }

    private bool IsListOfNames(Pick pick) =>
        SplitNames(Text(pick)) is { Count: > 1 } names && names.TrueForAll(IsName) && ExplainMismatch(pick, ParameterType.Columns) is null;

    /// <summary>O trecho está em SQL, direto ou dentro de <c>spark.sql("...")</c>, e fora dos textos do próprio SQL.</summary>
    private bool IsSql(Pick pick) => Enclosing(pick) is { } literal ? literal.Has(LiteralTraits.HoldsSql) : IsSqlOutput;

    /// <summary>O trecho é um texto que a própria sintaxe mostra ser um valor, e não um nome.</summary>
    private bool IsValue(Pick pick)
    {
        if (Whole(pick) is not { } literal)
        {
            return IsEscapedText(pick);
        }

        if (IsSqlOutput || literal.IsNested)
        {
            return output != Output.TSql || code[literal.ContentEnd] == '\'';
        }

        var before = code.AsSpan(0, literal.Start).TrimEnd();
        foreach (var context in ValueContexts)
        {
            if (before.EndsWith(context, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return OptionValue().IsMatch(code[Math.Max(0, literal.Start - 200)..literal.Start]);
    }

    /// <summary>Em <c>spark.sql("... = \"aberto\"")</c>, um texto do SQL cujas aspas precisaram de escape.</summary>
    private bool IsEscapedText(Pick pick) =>
        pick.Start > 1 && pick.End + 1 < code.Length
        && code[pick.Start - 1] is '"' or '\''
        && (code[pick.Start - 2], code[pick.End], code[pick.End + 1]) == ('\\', '\\', code[pick.Start - 1])
        && Enclosing(pick) is { } literal && literal.Has(LiteralTraits.HoldsSql) && !literal.Has(LiteralTraits.Raw);

    /// <summary>Em DATEPART(month, data) e date_trunc("month", data), o trecho é uma unidade de tempo.</summary>
    private bool IsTimeUnit(Pick pick)
    {
        var end = Whole(pick) is { } literal ? literal.Start : pick.Start;
        return TimeUnits.Contains(Text(pick)) && TimeUnitPlace().IsMatch(code[Math.Max(0, end - 200)..end]);
    }

    [GeneratedRegex(
        @"(?:\b(?:date(?:part|name|add|diff|diff_big|trunc|_trunc|_part|_bucket|_add|_diff)|timestamp(?:add|diff)|extract)\(\s*|\btrunc\([^()]*,\s*|\binterval\s+(?:'[^']*'|\S+)\s+)\z",
        RegexOptions.IgnoreCase)]
    private static partial Regex TimeUnitPlace();

    /// <summary>Palavra da linguagem escrita sem delimitador, como DESC em T-SQL. Não é um nome.</summary>
    private bool IsKeyword(string text) =>
        Items(text).SelectMany(static i => i.Split('.')).Any((output == Output.TSql ? ReservedWords.Tsql : ReservedWords.Spark).Contains);

    private bool FollowsTableWord(int start)
    {
        var before = code.AsSpan(0, start).TrimEnd("\"'`[ \t\n");
        return EndsWithAny(before, TableWords) || EndsWithAny(before, TableCalls);
    }

    private static bool EndsWithAny(ReadOnlySpan<char> before, string[] words)
    {
        foreach (var word in words)
        {
            if (before.EndsWith(word, StringComparison.OrdinalIgnoreCase)
                && (before.Length == word.Length || !IsNameCharacter(before[^(word.Length + 1)])))
            {
                return true;
            }
        }

        return false;
    }

    private Slot LocateNames(Pick pick, ParameterType type)
    {
        var text = Text(pick);
        List<string> names = type == ParameterType.Table ? [.. Undelimited(text).Split('.')] : SplitNames(text);
        var isSimple = names.Count > 0 && names.TrueForAll(IsName);

        // Dois cliques em `pedidos` selecionam só a palavra. Dentro das crases, prata.vendas seria um nome só.
        if (type == ParameterType.Table && names.Count == 1 && isSimple && IsInsideDelimiters(pick))
        {
            return new(pick.Start - 1, pick.End + 1, output == Output.TSql ? "tsqlTable" : "sparkTable");
        }

        // Basta um nome delimitado para que todos saiam assim. Sem isso [user] viraria a função USER.
        if (isSimple && output != Output.TSql && text.Contains('`', StringComparison.Ordinal))
        {
            return new(pick.Start, pick.End, type == ParameterType.Table ? "sparkTable" : "sparkColumns");
        }

        if (isSimple && (output == Output.TSql ? text.AsSpan().ContainsAny('[', '"') : output == Output.Text && text.Contains('[', StringComparison.Ordinal)))
        {
            return new(pick.Start, pick.End, type == ParameterType.Table ? "tsqlTable" : "tsqlColumns");
        }

        if (type == ParameterType.Columns && ListFormat is { } list && QuotedNames(pick) is { } quoted)
        {
            return quoted with { Format = list };
        }

        var canDelimit = IsSql(pick) || (type == ParameterType.Table && Whole(pick) is { } whole && EndsWithAny(code.AsSpan(0, whole.Start).TrimEnd(), TableCalls));
        return isSimple && canDelimit && IsWholeName(pick) && !IsKeyword(text)
            ? new(pick.Start, pick.End, output == Output.TSql ? "tsqlName" : "sparkName")
            : new(pick.Start, pick.End, "plain");
    }

    private string? ListFormat => IsPython ? "pyColumns" : output == Output.Scala ? "scalaColumns" : null;

    private string? TextFormat => output switch
    {
        Output.PySpark or Output.PythonSql or Output.Python => "pyString",
        Output.Scala => "scalaString",
        Output.SparkSql => "sparkString",
        Output.TSql => "tsqlString",
        _ => null,
    };

    /// <summary>Um nome entre aspas ou vários, como <c>"loja_id", "pedido_id"</c>. Todos precisam das aspas.</summary>
    private Slot? QuotedNames(Pick pick)
    {
        if (Whole(pick) is { } literal)
        {
            // Vários nomes dentro das mesmas aspas são um texto só.
            return !literal.IsNested && IsQuotedName(code[literal.Start..literal.End]) ? new(literal.Start, literal.End, "") : null;
        }

        return Enclosing(pick) is null && Array.TrueForAll(Items(Text(pick)), IsQuotedName) ? new(pick.Start, pick.End, "") : null;

        // Em Scala as aspas simples guardam um caractere, não um texto.
        bool IsQuotedName(string item) =>
            item.Length > 2 && (item[0] == '"' || (item[0] == '\'' && IsPython)) && item[^1] == item[0] && IsName(item[1..^1]);
    }

    private bool IsInsideDelimiters(Pick pick) =>
        pick.Start > 0 && pick.End < code.Length
        && (output == Output.TSql
            ? (code[pick.Start - 1], code[pick.End]) is ('[', ']') or ('"', '"')
            : (code[pick.Start - 1], code[pick.End]) is ('`', '`'));

    /// <summary>Uma parte delimitada de um nome composto, como <c>bronze</c> em <c>`bronze`.`pedidos`</c>.</summary>
    private bool IsDelimitedPart(Pick pick) =>
        IsInsideDelimiters(pick)
        && ((pick.Start > 1 && code[pick.Start - 2] == '.') || (pick.End + 1 < code.Length && code[pick.End + 1] == '.'));

    /// <summary>
    /// O trecho é um nome completo, e não parte de outro nome, de uma variável, de uma expressão ou o miolo de um
    /// nome já delimitado, que é o que dois cliques selecionam.
    /// </summary>
    private bool IsWholeName(Pick pick) =>
        (pick.Start == 0 || !(IsNameCharacter(code[pick.Start - 1]) || code[pick.Start - 1] is '@' or '#' or '$' or ':' or '{' or '`' or '['))
        && (pick.End == code.Length || !(IsNameCharacter(code[pick.End]) || code[pick.End] is '}' or '`' or ']' or '\\'));

    /// <summary>
    /// Só assume as aspas quando sabe escrever o mesmo texto de novo. Interpolação e escapes como \n ficam como
    /// estão no código original.
    /// </summary>
    private bool CanRegenerate(CodeLiteral literal)
    {
        var quote = code[literal.ContentEnd];
        if (literal.Has(LiteralTraits.Interpolated)
            || code.AsSpan(literal.Start, literal.ContentStart - literal.Start).ContainsAny('b', 'B')
            || (output == Output.Scala && (quote == '\'' || literal.Has(LiteralTraits.Triple))))
        {
            return false;
        }

        if (literal.Has(LiteralTraits.Raw))
        {
            return true;
        }

        // No Spark 3.5 a aspa dobrada separa dois textos vizinhos. No Spark 4 é um escape.
        var content = code[literal.ContentStart..literal.ContentEnd];
        if (output == Output.SparkSql && content.Contains(new string(quote, 2), StringComparison.Ordinal))
        {
            return false;
        }

        for (var i = content.IndexOf('\\', StringComparison.Ordinal); i >= 0; i = i + 2 < content.Length ? content.IndexOf('\\', i + 2) : -1)
        {
            if (i + 1 >= content.Length || content[i + 1] is not ('\\' or '"' or '\''))
            {
                return false;
            }
        }

        return true;
    }

    private bool IsSameThing(Pick place, Pick pick, ParameterType type)
    {
        var (first, last) = (code[place.Start], code[place.End - 1]);
        if ((place.Start > 0 && Continues(code[place.Start - 1], first))
            || (place.End < code.Length && Continues(code[place.End], last) && !(type == ParameterType.Table && IsColumnPrefix(place, pick))))
        {
            return false;
        }

        // Em vendas = spark.table("vendas"), a variável e a tabela só têm o mesmo nome.
        if (!IsSqlOutput && output != Output.Text && type != ParameterType.Integer && (Enclosing(place) is null) != (Enclosing(pick) is null))
        {
            return false;
        }

        if (type is ParameterType.Table or ParameterType.Column or ParameterType.Columns && IsValue(place) && !IsValue(pick))
        {
            return false;
        }

        return !markers.Any(m => place.Start < m.End && m.Start < place.End)
            && !literals.Any(l => Cuts(l, place.Start, place.End))
            && !(type == ParameterType.Column && ((IsCall(place) && !IsCall(pick)) || IsCastType(place) || (IsTimeUnit(place) && !IsTimeUnit(pick))));

        bool Continues(char neighbor, char edge) =>
            (IsNameCharacter(edge) && IsNameCharacter(neighbor)) || (neighbor == '.' && type is ParameterType.Table or ParameterType.Integer);
    }

    /// <summary>Em SELECT vendas.total FROM vendas, o prefixo da coluna acompanha a tabela. Em JOIN vendas.itens, vendas é um schema.</summary>
    private bool IsColumnPrefix(Pick place, Pick pick) =>
        code[place.End] == '.' && IsSql(place) && !FollowsTableWord(place.Start) && FollowsTableWord(pick.Start);

    /// <summary>Em df.count() e COUNT(x), o nome é de uma função, mesmo que exista uma coluna igual.</summary>
    private bool IsCall(Pick place) => code.AsSpan(place.End).TrimStart(' ').StartsWith("(");

    /// <summary>Em .cast("date"), CAST(x AS date) e x::date, o trecho é um tipo.</summary>
    private bool IsCastType(Pick place)
    {
        var end = Whole(place) is { } literal ? literal.Start : place.Start;
        return CastType().IsMatch(code[Math.Max(0, end - 200)..end]);
    }

    [GeneratedRegex(@"(?:\.(?:cast|astype)\(\s*|\b(?:try_)?cast\([^()]*(?:\([^()]*\)[^()]*)*\sas\s+|::\s*)\z", RegexOptions.IgnoreCase)]
    private static partial Regex CastType();
}
