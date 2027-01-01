using System.Text;
using System.Text.RegularExpressions;

namespace CodeCookbook.Core.Recipes;

public abstract record TemplateSegment;

public sealed record LiteralSegment(string Text) : TemplateSegment;

public sealed record MarkerSegment(string ParameterId, string Format) : TemplateSegment;

/// <summary>
/// Corpo de uma variante separado em literais e marcadores <c>{{campo|formato}}</c>.
/// O texto é lido uma única vez. Não há expressões, laços nem avaliação.
/// </summary>
/// <remarks>
/// <c>{{!campo|formato}}</c> representa o literal <c>{{campo|formato}}</c>. Isso permite parametrizar um
/// trecho que já continha Jinja sem confundir o texto original com um marcador.
/// </remarks>
public sealed partial class Template
{
    private readonly HashSet<string> parameterIds;

    private Template(string source, bool isLiteral, IReadOnlyList<TemplateSegment> segments)
    {
        Source = source;
        IsLiteral = isLiteral;
        Segments = segments;
        parameterIds = [.. segments.OfType<MarkerSegment>().Select(m => m.ParameterId)];
    }

    /// <summary>Texto como está guardado no JSON, com quebras de linha LF.</summary>
    public string Source { get; }

    /// <summary>Em modo literal nenhuma sequência de chaves é interpretada.</summary>
    public bool IsLiteral { get; }

    public IReadOnlyList<TemplateSegment> Segments { get; }

    public IEnumerable<MarkerSegment> Markers => Segments.OfType<MarkerSegment>();

    public bool UsesParameter(string id) => parameterIds.Contains(id);

    public static Template Literal(string text)
    {
        var source = NormalizeLineBreaks(text);
        return new Template(source, isLiteral: true, [new LiteralSegment(source)]);
    }

    public static Template Parse(string text)
    {
        var source = NormalizeLineBreaks(text);
        var segments = new List<TemplateSegment>();
        var literal = new StringBuilder();
        var position = 0;

        foreach (Match match in MarkerPattern().Matches(source))
        {
            literal.Append(source, position, match.Index - position);
            position = match.Index + match.Length;

            var escapes = match.Groups["escape"].Length;
            var (id, format) = (match.Groups["id"].Value, match.Groups["format"].Value);
            if (escapes > 0)
            {
                literal.Append("{{").Append('!', escapes - 1).Append(id).Append('|').Append(format).Append("}}");
                continue;
            }

            if (literal.Length > 0)
            {
                segments.Add(new LiteralSegment(literal.ToString()));
                literal.Clear();
            }

            segments.Add(new MarkerSegment(id, format));
        }

        literal.Append(source, position, source.Length - position);
        if (literal.Length > 0)
        {
            segments.Add(new LiteralSegment(literal.ToString()));
        }

        return new Template(source, isLiteral: false, segments);
    }

    /// <summary>Prepara um texto literal para o modo de modelo sem mudar o que ele produz.</summary>
    public static string EscapeLiteral(string text) =>
        MarkerPattern().Replace(NormalizeLineBreaks(text), static m => string.Concat("{{!", m.ValueSpan[2..]));

    /// <summary>As mesmas mudanças de <see cref="EscapeLiteral"/>, uma a uma, para quem edita em uma caixa de texto.</summary>
    public static IReadOnlyList<TextEdit> EscapeEdits(string text) =>
        [.. MarkerPattern().Matches(text).Select(static m => new TextEdit(m.Index + 2, 0, "!"))];

    /// <summary>Desfaz <see cref="EscapeEdits"/> quando o último campo é removido.</summary>
    public static IReadOnlyList<TextEdit> UnescapeEdits(string text) =>
        [.. MarkerPattern().Matches(text).Where(static m => m.Groups["escape"].Length > 0).Select(static m => new TextEdit(m.Index + 2, 1, ""))];

    public static string Marker(string parameterId, string format) => $"{{{{{parameterId}|{format}}}}}";

    /// <summary>Marcadores com a posição no texto. Os literais escapados ficam de fora.</summary>
    public static IEnumerable<(int Start, int Length, string ParameterId, string Format)> FindMarkers(string text) =>
        MarkerPattern().Matches(text)
            .Where(static m => m.Groups["escape"].Length == 0)
            .Select(static m => (m.Index, m.Length, m.Groups["id"].Value, m.Groups["format"].Value));

    /// <summary>Lugares ocupados por marcadores, inclusive os escapados. Nenhum deles pode virar outro campo.</summary>
    public static IReadOnlyList<(int Start, int End)> MarkerRanges(string text) =>
        [.. MarkerPattern().Matches(text).Select(static m => (m.Index, m.Index + m.Length))];

    /// <summary>
    /// Chaves duplas que citam um destes campos sem formar um marcador, como <c>{{ tabela }}</c>. Sairiam no código
    /// copiado como se fossem texto.
    /// </summary>
    public static IReadOnlyList<string> FindMalformedMarkers(string text, IReadOnlyCollection<string> parameterIds)
    {
        var valid = MarkerPattern().Matches(text).Select(static m => m.Index).ToHashSet();
        return [.. BracesPattern().Matches(text).Where(m => !valid.Contains(m.Index) && parameterIds.Contains(m.Groups["id"].Value)).Select(static m => m.Value)];
    }

    /// <summary>Nomes citados entre chaves duplas. Um campo novo evita esses nomes para não mudar o sentido do código.</summary>
    public static IEnumerable<string> NamesInBraces(string text) => BracesPattern().Matches(text).Select(static m => m.Groups["id"].Value);

    /// <summary>
    /// Chaves duplas que sobraram fora de um marcador bem formado. No catálogo distribuído isso é erro
    /// de autoria. Em receita pessoal é código legítimo, como Jinja ou f-string.
    /// </summary>
    public bool HasStrayBraces() =>
        Segments.OfType<LiteralSegment>().Any(s =>
            s.Text.Contains("{{", StringComparison.Ordinal) || s.Text.Contains("}}", StringComparison.Ordinal));

    public static string NormalizeLineBreaks(string text) =>
        text.Contains('\r', StringComparison.Ordinal)
            ? text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n')
            : text;

    [GeneratedRegex(@"\{\{(?<escape>!*)(?<id>[A-Za-z_][A-Za-z0-9_]*)\|(?<format>[A-Za-z][A-Za-z0-9]*)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex MarkerPattern();

    [GeneratedRegex(@"\{\{\s*(?<id>[A-Za-z_][A-Za-z0-9_]*)[^{}\n]*\}{0,2}", RegexOptions.CultureInvariant)]
    private static partial Regex BracesPattern();
}
