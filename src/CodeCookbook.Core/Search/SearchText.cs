using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace CodeCookbook.Core.Search;

/// <summary>Trecho pesquisável com a posição no texto original, para destacar na tela.</summary>
public readonly record struct TextToken(string Text, int Start, int Length);

/// <summary>
/// Preparação de texto comum à consulta e ao índice. Ignora caixa e acentos sem mudar o comprimento,
/// então uma posição no texto preparado vale também no texto exibido.
/// </summary>
public static class SearchText
{
    /// <summary>Palavras de ligação. Não contam na busca por termos.</summary>
    private static readonly FrozenSet<string> Connectives = Set(
        "a o as os um uma uns umas de da do das dos em no na nos nas num numa por pelo pela pelos pelas para pra pro " +
        "com e ou que se ao aos eu me meu minha meus minhas seu sua seus suas esse essa esses essas este esta isso " +
        "the an of in on at by for to with and or per from my your is are be it i");

    /// <summary>
    /// Palavras de pedido, comuns a qualquer tarefa. Ajudam quando aparecem e não atrapalham quando faltam.
    /// </summary>
    private static readonly FrozenSet<string> Generic = Set(
        "como qual quais quanto quantos quantas onde quando cada todo todos toda todas muito fazer faco faz " +
        "quero preciso posso consigo ver veja mostrar mostra exibir listar lista achar encontrar encontra localizar " +
        "localiza pegar pega obter buscar busca procurar descobrir identificar saber usar usando rodar rodando estou esta estao tenho " +
        "tem temos ter foi foram ser ja so apenas codigo exemplo receita script dados registro registros linha linhas valor valores " +
        "how what which who where when do does can want need find get show list see give have has there all every more " +
        "code example recipe data row rows record records value values using");

    /// <summary>
    /// Terminações que não mudam o assunto, da mais longa para a mais curta. O tamanho mínimo do que sobra
    /// impede que "pedido" vire "ped" e que "string" vire "str".
    /// </summary>
    private static readonly (string Ending, string Replacement, int MinRoot)[] Endings =
    [
        ("amento", "", 4), ("imento", "", 4),
        ("encia", "ent", 3), ("ation", "at", 3), ("idade", "", 5), ("mente", "", 5),
        ("acao", "", 3), ("icao", "", 5), ("ando", "", 3), ("endo", "", 3), ("indo", "", 3), ("ency", "ent", 3),
        ("cao", "", 5), ("ado", "", 4), ("ada", "", 4), ("ido", "", 4), ("ida", "", 4), ("ing", "", 4),
        ("ar", "", 3), ("er", "", 4), ("ir", "", 3), ("ed", "", 4), ("ou", "", 3),
    ];

    /// <summary>Um apelido que começa assim é um exemplo de pergunta, como "quem alterou a tabela".</summary>
    private static readonly FrozenSet<string> Interrogatives = Set(
        "como qual quais quem onde quando quanto quanta quantos quantas porque what which who where when how why");

    public static bool IsConnective(string token) => Connectives.Contains(token);

    public static bool IsInterrogative(string token) => Interrogatives.Contains(token);

    public static bool IsGeneric(string token) => Generic.Contains(token);

    /// <summary>Minúsculas sem acento, com o mesmo número de caracteres da entrada em forma composta.</summary>
    public static string Fold(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var composed = Compose(text);
        return string.Create(composed.Length, composed, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                span[i] = FoldChar(source[i]);
            }
        });
    }

    /// <summary>
    /// Forma composta, em que "é" ocupa um caractere. Metade de um emoji, que pode sobrar de um texto
    /// cortado, vira o símbolo de caractere inválido, porque a normalização do .NET não aceita.
    /// </summary>
    private static string Compose(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                text = string.Concat(text.AsSpan(0, i), "\uFFFD", text.AsSpan(i + 1));
            }
        }

        return text.IsNormalized(NormalizationForm.FormC) ? text : text.Normalize(NormalizationForm.FormC);
    }

    /// <summary>Somente letras e algarismos. Faz <c>row_number</c>, <c>row number</c> e <c>rowNumber</c> coincidirem.</summary>
    public static string Compact(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in Fold(text))
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Divide em segmentos pesquisáveis. <c>spark.table</c> produz <c>spark</c> e <c>table</c>;
    /// <c>groupBy</c> produz <c>group</c> e <c>by</c>; <c>top5</c> produz <c>top</c> e <c>5</c>.
    /// </summary>
    public static List<TextToken> Segments(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var folded = Fold(text);
        var source = folded.Length == text.Length ? text : Compose(text);
        var tokens = new List<TextToken>();
        var start = -1;
        for (var i = 0; i <= source.Length; i++)
        {
            var inWord = i < source.Length && char.IsLetterOrDigit(source[i]);
            if (start >= 0 && (!inWord || IsBoundary(source, i)))
            {
                tokens.Add(new(folded[start..i], start, i - start));
                start = -1;
            }

            if (inWord && start < 0)
            {
                start = i;
            }
        }

        return tokens;
    }

    /// <summary>
    /// Nomes técnicos inteiros, em forma compacta. Distingue quem cita <c>spark.table</c> de quem
    /// apenas contém as palavras separadas.
    /// </summary>
    public static IEnumerable<string> TechnicalNames(string text)
    {
        var start = -1;
        var technical = false;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
            {
                if (start < 0)
                {
                    start = i;
                }
                else
                {
                    technical |= text[i] == '_' || IsBoundary(text, i);
                }

                continue;
            }

            if (start < 0)
            {
                continue;
            }

            if (i + 1 < text.Length && text[i] == '.' && (char.IsLetter(text[i + 1]) || text[i + 1] == '_'))
            {
                technical = true;
                continue;
            }

            if (technical)
            {
                yield return Compact(text[start..i]);
            }

            (start, technical) = (-1, false);
        }
    }

    /// <summary>
    /// Radical leve para português e inglês, sem dicionário. Aproxima plural, gênero e as formas mais comuns
    /// da mesma família, como <c>duplicados</c>, <c>duplicar</c>, <c>duplicando</c> e <c>duplicação</c>.
    /// </summary>
    public static string Stem(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (token.Length < 4 || !char.IsLetter(token[^1]))
        {
            return token;
        }

        var stem = token switch
        {
            _ when token.EndsWith("oes", StringComparison.Ordinal) || token.EndsWith("aes", StringComparison.Ordinal) => token[..^3] + "ao",
            _ when token.EndsWith("ais", StringComparison.Ordinal) => token[..^3] + "al",
            _ when token.EndsWith("eis", StringComparison.Ordinal) => token[..^3] + "el",
            _ when token.EndsWith("ies", StringComparison.Ordinal) => token[..^3] + "y",
            _ when token.EndsWith("ns", StringComparison.Ordinal) => token[..^2] + "m",
            _ when token.EndsWith("ss", StringComparison.Ordinal) => token,
            _ when token.EndsWith("res", StringComparison.Ordinal) || token.EndsWith("zes", StringComparison.Ordinal) => token[..^2],
            _ when token.EndsWith('s') => token[..^1],
            _ => token,
        };

        foreach (var (ending, replacement, minRoot) in Endings)
        {
            if (stem.Length - ending.Length >= minRoot && stem.EndsWith(ending, StringComparison.Ordinal))
            {
                stem = stem[..^ending.Length] + replacement;
                break;
            }
        }

        return stem.Length >= 4 && stem[^1] is 'a' or 'e' or 'o' && !stem.EndsWith("ao", StringComparison.Ordinal)
            ? stem[..^1]
            : stem;
    }

    /// <summary>
    /// Uma inserção, remoção, troca ou inversão de letras vizinhas. Mais que isso gera falsos positivos.
    /// </summary>
    public static bool IsOneEditApart(string a, string b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (Math.Abs(a.Length - b.Length) > 1)
        {
            return false;
        }

        var i = 0;
        var shorter = Math.Min(a.Length, b.Length);
        while (i < shorter && a[i] == b[i])
        {
            i++;
        }

        if (a.Length == b.Length)
        {
            return i == a.Length
                || a.AsSpan(i + 1).SequenceEqual(b.AsSpan(i + 1))
                || (i + 1 < a.Length && a[i] == b[i + 1] && a[i + 1] == b[i] && a.AsSpan(i + 2).SequenceEqual(b.AsSpan(i + 2)));
        }

        var (longer, other) = a.Length > b.Length ? (a, b) : (b, a);
        return longer.AsSpan(i + 1).SequenceEqual(other.AsSpan(i));
    }

    private static bool IsBoundary(string text, int i)
    {
        if (i == 0 || i >= text.Length)
        {
            return false;
        }

        var (previous, current) = (text[i - 1], text[i]);
        return (char.IsLower(previous) && char.IsUpper(current)) || char.IsDigit(previous) != char.IsDigit(current);
    }

    private static char FoldChar(char c)
    {
        if (c < 128)
        {
            return char.ToLowerInvariant(c);
        }

        var lower = char.ToLowerInvariant(c);
        if (char.IsSurrogate(lower))
        {
            return lower;
        }

        var decomposed = lower.ToString().Normalize(NormalizationForm.FormD);
        return CharUnicodeInfo.GetUnicodeCategory(decomposed[0]) == UnicodeCategory.NonSpacingMark ? lower : decomposed[0];
    }

    private static FrozenSet<string> Set(string words) =>
        words.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToFrozenSet(StringComparer.Ordinal);
}
