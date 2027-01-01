using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Rendering;

public enum SpanKind
{
    /// <summary>Texto fixo da receita.</summary>
    Code,

    /// <summary>Trecho produzido a partir de um campo válido.</summary>
    Value,

    /// <summary>Lugar reservado para um campo obrigatório vazio.</summary>
    Missing,

    /// <summary>Texto digitado que ainda não é válido para o destino.</summary>
    Invalid,
}

public sealed record RenderSpan(string Text, SpanKind Kind, string? ParameterId = null);

/// <summary>
/// Resultado único consumido pela prévia e pela cópia. <see cref="Code"/> só existe quando todos os
/// campos são válidos, então não há como copiar uma saída parcial.
/// </summary>
public sealed class RenderResult
{
    internal RenderResult(IReadOnlyList<RenderSpan> spans, IReadOnlyList<ParameterIssue> issues, IReadOnlyList<ParameterAdvice> advices)
    {
        Spans = spans;
        Issues = issues;
        Advices = advices;
        Code = issues.Count == 0 ? string.Concat(spans.Select(s => s.Text)) : null;
    }

    public string? Code { get; }

    public IReadOnlyList<RenderSpan> Spans { get; }

    /// <summary>Problemas na ordem dos campos. O primeiro é o que a interface destaca.</summary>
    public IReadOnlyList<ParameterIssue> Issues { get; }

    /// <summary>Valores aceitos que merecem conferência. Não impedem a cópia.</summary>
    public IReadOnlyList<ParameterAdvice> Advices { get; }

    public bool IsValid => Code is not null;

    /// <summary>Texto da prévia, com lugares reservados quando há campos pendentes.</summary>
    public string PreviewText => Code ?? string.Concat(Spans.Select(s => s.Text));
}

public static class RecipeRenderer
{
    private static readonly Dictionary<string, string> NoValues = [];

    /// <summary>
    /// Renderiza em uma passagem. Os valores entram como texto final e nunca são reinterpretados como modelo.
    /// </summary>
    public static RenderResult Render(
        Recipe recipe, RecipeVariant variant, Target target, IReadOnlyDictionary<string, string>? values = null)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentNullException.ThrowIfNull(variant);
        if (!variant.Targets.Contains(target))
        {
            throw new ArgumentException($"A saída {variant.Output} não é oferecida para {target}.", nameof(target));
        }

        values ??= NoValues;
        var readings = new Dictionary<string, ParameterReading>(StringComparer.Ordinal);
        var issues = new List<ParameterIssue>();
        var advices = new List<ParameterAdvice>();
        var parameters = recipe.ParametersOf(variant);

        foreach (var parameter in parameters)
        {
            var reading = ParameterReader.Read(parameter, values.GetValueOrDefault(parameter.Id), target);
            if (reading.Value is { } text && QuotedText.Explain(variant, parameter, text.Text) is { } misfit)
            {
                reading = new(null, new ParameterIssue(parameter.Id, IssueKind.Invalid, misfit));
            }

            if (reading.Value is { } value)
            {
                foreach (var otherId in parameter.DistinctFrom)
                {
                    if (!readings.TryGetValue(otherId, out var other) || other.Value is not { } otherValue)
                    {
                        continue;
                    }

                    var compared = recipe.FindParameter(otherId)!;
                    if (ParameterReader.CheckDistinct(parameter, value, compared, otherValue) is { } conflict)
                    {
                        reading = new(null, conflict);
                        break;
                    }

                    reading = reading with { Advice = reading.Advice ?? ParameterReader.AdviseSameTable(parameter, value, compared, otherValue) };
                }
            }

            readings[parameter.Id] = reading;
            if (reading.Issue is { } issue)
            {
                issues.Add(issue);
            }
            else if (reading.Advice is { } advice)
            {
                advices.Add(advice);
            }
        }

        var spans = new List<RenderSpan>(variant.Body.Segments.Count + 2);
        foreach (var segment in variant.Body.Segments)
        {
            switch (segment)
            {
                case LiteralSegment literal:
                    spans.Add(new(literal.Text, SpanKind.Code));
                    break;
                case MarkerSegment marker:
                    AddMarker(spans, marker, recipe, readings, values);
                    break;
            }
        }

        return new RenderResult(variant.Wrapper == Wrapper.SparkSqlPython ? WrapInSparkSql(spans, variant.Binding) : spans, issues, advices);
    }

    private static void AddMarker(
        List<RenderSpan> spans,
        MarkerSegment marker,
        Recipe recipe,
        Dictionary<string, ParameterReading> readings,
        IReadOnlyDictionary<string, string> values)
    {
        // A leitura do contrato já garantiu que o campo e o formato existem.
        var format = TemplateFormats.Find(marker.Format)
            ?? throw new InvalidOperationException($"Formato desconhecido: {marker.Format}.");
        var reading = readings[marker.ParameterId];

        if (reading.Value is { } value)
        {
            spans.Add(new(format.Apply(value), SpanKind.Value, marker.ParameterId));
        }
        else if (reading.Issue is { Kind: IssueKind.Invalid })
        {
            var typed = Template.NormalizeLineBreaks(values.GetValueOrDefault(marker.ParameterId) ?? "").Trim().Replace('\n', ' ');
            spans.Add(new(typed.Length <= 80 ? typed : string.Concat(typed.AsSpan(0, 79), "…"), SpanKind.Invalid, marker.ParameterId));
        }
        else if (reading.Issue is not null)
        {
            var label = recipe.FindParameter(marker.ParameterId)!.Label;
            spans.Add(new($"‹{label.ToLowerInvariant()}›", SpanKind.Missing, marker.ParameterId));
        }
    }

    private static List<RenderSpan> WrapInSparkSql(List<RenderSpan> sql, string? binding)
    {
        var spans = new List<RenderSpan>(sql.Count + 2)
        {
            new(binding is null ? "spark.sql(\"" : $"{binding} = spark.sql(\"", SpanKind.Code),
        };
        spans.AddRange(sql.Select(s => s with { Text = TemplateFormats.EscapeDoubleQuoted(s.Text) }));
        spans.Add(new("\")", SpanKind.Code));
        return spans;
    }
}
