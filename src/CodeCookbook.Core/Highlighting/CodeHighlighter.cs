using System.Collections.Frozen;
using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Highlighting;

public enum CodeTokenKind
{
    Text,
    Keyword,
    Function,
    String,
    Number,
    Comment,

    /// <summary>Nome delimitado por crases ou colchetes.</summary>
    Identifier,

    /// <summary>Sequência de escape dentro de um texto, como <c>\n</c>.</summary>
    Escape,
}

public readonly record struct CodeToken(int Start, int Length, CodeTokenKind Kind);

/// <summary>Texto entre aspas no código. O início inclui um prefixo do Python, como em <c>r"..."</c>.</summary>
/// <param name="IsNested">Está dentro de outro texto, como o SQL de <c>spark.sql("...")</c>.</param>
public readonly record struct CodeLiteral(int Start, int ContentStart, int ContentEnd, int End, bool IsNested);

/// <summary>
/// Realce de sintaxe por varredura única. Serve para leitura, não valida o código. Os trechos devolvidos
/// são contíguos e cobrem o texto inteiro, então a prévia mostra exatamente o que será copiado.
/// </summary>
public static class CodeHighlighter
{
    private enum Language
    {
        Plain,
        Python,
        SparkSql,
        TSql,
        Scala,
    }

    private static readonly FrozenSet<string> Python = Words(
        "False None True and as assert async await break case class continue def del elif else except finally for from " +
        "global if import in is lambda match nonlocal not or pass raise return try while with yield", StringComparer.Ordinal);

    private static readonly FrozenSet<string> Scala = Words(
        "abstract case catch class def do else extends false final finally for if implicit import lazy match new null " +
        "object override package private protected return sealed super this throw trait true try type val var while with yield",
        StringComparer.Ordinal);

    private static readonly FrozenSet<string> Sql = Words(
        "add all alter and anti any apply as asc between by cast case check column constraint create cross current database " +
        "declare default delete desc describe detail distinct drop else end except exec exists extended false first following " +
        "from full function go group having history if in inner insert intersect into is join last lateral left like limit " +
        "matched merge natural not null nulls offset on or order outer over partition pivot preceding primary qualify range " +
        "right rollup row rows schema select semi set show table then to top tblproperties true truncate unbounded union " +
        "unpivot update use using values view when where window with date timestamp string int bigint decimal double varchar " +
        "datetime2 bit", StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<CodeToken> Tokenize(string code, Output output) => Run(code, output).Tokens;

    /// <summary>Textos entre aspas já fechados, na ordem em que aparecem.</summary>
    public static IReadOnlyList<CodeLiteral> Literals(string code, Output output) => Run(code, output).Literals;

    private static Scanner Run(string code, Output output)
    {
        ArgumentNullException.ThrowIfNull(code);

        var language = output switch
        {
            Output.PySpark or Output.PythonSql => Language.Python,
            Output.SparkSql => Language.SparkSql,
            Output.TSql => Language.TSql,
            Output.Scala => Language.Scala,
            _ => Language.Plain,
        };

        var scanner = new Scanner(code);
        scanner.Scan(0, code.Length, language);
        return scanner;
    }

    private static FrozenSet<string> Words(string words, StringComparer comparer) =>
        words.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToFrozenSet(comparer);

    private sealed class Scanner(string code)
    {
        private bool isNested;

        public List<CodeToken> Tokens { get; } = [];

        public List<CodeLiteral> Literals { get; } = [];

        public void Scan(int start, int end, Language language)
        {
            if (language == Language.Plain)
            {
                Add(start, end, CodeTokenKind.Text);
                return;
            }

            var i = start;
            while (i < end)
            {
                var c = code[i];
                if (IsCommentStart(i, end, language, out var block))
                {
                    i = Add(i, block ? After("*/", i + 2, end) : LineEnd(i, end), CodeTokenKind.Comment);
                }
                else if (c is '"' or '\'')
                {
                    i = ScanString(i, i, end, language);
                }
                else if (c == '`' && language is Language.SparkSql or Language.Scala)
                {
                    i = Add(i, After("`", i + 1, end), CodeTokenKind.Identifier);
                }
                else if (c == '[' && language == Language.TSql)
                {
                    i = Add(i, After("]", i + 1, end), CodeTokenKind.Identifier);
                }
                else if (char.IsAsciiDigit(c))
                {
                    i = Add(i, While(i, end, static x => char.IsAsciiLetterOrDigit(x) || x is '.' or '_'), CodeTokenKind.Number);
                }
                else if (char.IsLetter(c) || c == '_')
                {
                    i = ScanWord(i, end, language);
                }
                else
                {
                    i = Add(i, i + 1, CodeTokenKind.Text);
                }
            }
        }

        private int ScanWord(int start, int end, Language language)
        {
            var stop = While(start, end, static x => char.IsLetterOrDigit(x) || x == '_');
            var word = code[start..stop];

            // Prefixos de texto do Python, como f"..." e r'...'.
            if (language == Language.Python && stop < end && code[stop] is '"' or '\'' && word.Length <= 2
                && word.All(static x => "rbfuRBFU".Contains(x, StringComparison.Ordinal)))
            {
                return ScanString(start, stop, end, language);
            }

            var keywords = language switch
            {
                Language.Python => Python,
                Language.Scala => Scala,
                _ => Sql,
            };
            var next = While(stop, end, static x => x == ' ');
            var isCall = next < end && code[next] == '(';
            var afterDot = start > 0 && code[start - 1] == '.';
            var kind = keywords.Contains(word) && !afterDot ? CodeTokenKind.Keyword
                : isCall ? CodeTokenKind.Function
                : CodeTokenKind.Text;
            return Add(start, stop, kind);
        }

        private int ScanString(int start, int quoteAt, int end, Language language)
        {
            var quote = code[quoteAt];
            var triple = language is Language.Python or Language.Scala
                && quoteAt + 2 < end && code[quoteAt + 1] == quote && code[quoteAt + 2] == quote;
            var closing = triple ? new string(quote, 3) : quote.ToString();
            var content = quoteAt + closing.Length;
            var i = content;
            while (i < end)
            {
                if (string.CompareOrdinal(code, i, closing, 0, closing.Length) != 0)
                {
                    // No T-SQL a barra invertida é um caractere comum.
                    i += code[i] == '\\' && language != Language.TSql ? 2 : 1;
                }
                else if (language is Language.SparkSql or Language.TSql && i + 1 < end && code[i + 1] == quote)
                {
                    // Em SQL a aspa dobrada continua o mesmo texto.
                    i += 2;
                }
                else
                {
                    break;
                }
            }

            var contentEnd = Math.Min(i, end);
            var stop = Math.Min(contentEnd + closing.Length, end);
            if (contentEnd + closing.Length <= end)
            {
                Literals.Add(new(start, content, contentEnd, stop, isNested));
            }

            if (language == Language.Python && IsSparkSqlArgument(start))
            {
                Add(start, content, CodeTokenKind.String);
                isNested = true;
                ScanEmbeddedSql(content, contentEnd);
                isNested = false;
                return Add(contentEnd, stop, CodeTokenKind.String);
            }

            for (var position = start; position < stop;)
            {
                var escape = language == Language.TSql ? -1 : code.IndexOf('\\', position, stop - position);
                if (escape < 0)
                {
                    return Add(position, stop, CodeTokenKind.String);
                }

                Add(position, escape, CodeTokenKind.String);
                position = Add(escape, Math.Min(escape + 2, stop), CodeTokenKind.Escape);
            }

            return stop;
        }

        /// <summary>O SQL dentro de <c>spark.sql("...")</c> continua legível mesmo em uma única linha.</summary>
        private void ScanEmbeddedSql(int start, int end)
        {
            while (start < end)
            {
                var escape = code.IndexOf('\\', start, end - start);
                if (escape < 0)
                {
                    Scan(start, end, Language.SparkSql);
                    return;
                }

                Scan(start, escape, Language.SparkSql);
                start = Add(escape, Math.Min(escape + 2, end), CodeTokenKind.Escape);
            }
        }

        private bool IsSparkSqlArgument(int start) =>
            code.AsSpan(0, start).TrimEnd().EndsWith("spark.sql(");

        private bool IsCommentStart(int i, int end, Language language, out bool block)
        {
            var pair = i + 1 < end ? code.AsSpan(i, 2) : [];
            block = language != Language.Python && pair is "/*";
            return block || language switch
            {
                Language.Python => code[i] == '#',
                Language.Scala => pair is "//",
                _ => pair is "--",
            };
        }

        private int LineEnd(int start, int end)
        {
            var index = code.IndexOf('\n', start, end - start);
            return index < 0 ? end : index;
        }

        private int After(string closing, int start, int end)
        {
            var index = start < end ? code.IndexOf(closing, start, end - start, StringComparison.Ordinal) : -1;
            return index < 0 ? end : index + closing.Length;
        }

        private int While(int start, int end, Func<char, bool> predicate)
        {
            while (start < end && predicate(code[start]))
            {
                start++;
            }

            return start;
        }

        private int Add(int start, int end, CodeTokenKind kind)
        {
            if (end > start)
            {
                if (Tokens.Count > 0 && Tokens[^1] is var last && last.Kind == kind && last.Start + last.Length == start)
                {
                    Tokens[^1] = last with { Length = last.Length + end - start };
                }
                else
                {
                    Tokens.Add(new(start, end - start, kind));
                }
            }

            return end;
        }
    }
}
