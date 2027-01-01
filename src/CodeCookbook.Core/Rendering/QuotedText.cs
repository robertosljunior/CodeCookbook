using System.Text;
using CodeCookbook.Core.Highlighting;
using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Rendering;

/// <summary>
/// Texto livre no formato <c>plain</c> entra no código como foi digitado. Quando a receita já escreve as aspas ao
/// redor, alguns caracteres fechariam o texto, virariam escape ou abririam uma expressão. Eles são recusados
/// com o motivo, para que o valor nunca vire código.
/// </summary>
internal static class QuotedText
{
    /// <summary>Um algarismo não abre aspas nem serve de prefixo, então o modelo pode ser lido como código.</summary>
    private const char Placeholder = '0';

    /// <summary>Motivo para o valor não caber no lugar que a receita reservou. Nulo quando cabe.</summary>
    public static string? Explain(RecipeVariant variant, RecipeParameter parameter, string text)
    {
        if (parameter.Type is not (ParameterType.Text or ParameterType.Path))
        {
            return null;
        }

        var skeleton = new StringBuilder();
        var places = new List<int>();
        foreach (var segment in variant.Body.Segments)
        {
            if (segment is LiteralSegment literal)
            {
                skeleton.Append(literal.Text);
                continue;
            }

            if (segment is MarkerSegment { Format: "plain" } marker && marker.ParameterId == parameter.Id)
            {
                places.Add(skeleton.Length);
            }

            skeleton.Append(Placeholder);
        }

        if (places.Count == 0)
        {
            return null;
        }

        var code = skeleton.ToString();
        var output = variant.DeriveFrom ?? variant.Output;
        foreach (var literal in CodeHighlighter.Literals(code, output))
        {
            foreach (var place in places.Where(p => literal.ContentStart <= p && p < literal.ContentEnd))
            {
                if (Explain(text, parameter.Example, code, literal, output, endsLiteral: place + 1 == literal.ContentEnd) is { } problem)
                {
                    return problem;
                }

                if (InnerText(code, literal, place, output) is { } inner && !HasLoneQuote(parameter.Example, code[inner.ContentEnd])
                    && Explain(text, parameter.Example, code, inner, output, endsLiteral: place + 1 == inner.ContentEnd) is { } innerProblem)
                {
                    return innerProblem;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// O <c>'São Paulo'</c> de <c>df.filter("cidade = 'São Paulo'")</c>. Só o argumento direto de <c>spark.sql</c> é lido
    /// como SQL, mas um par de aspas dentro de outro quase sempre é um texto de SQL ou JSON, e a regra é a mesma.
    /// </summary>
    private static CodeLiteral? InnerText(string code, CodeLiteral outer, int place, Output output)
    {
        if (output is Output.SparkSql or Output.TSql || outer.IsNested || outer.Has(LiteralTraits.HoldsSql))
        {
            return null;
        }

        foreach (var quote in "'\"")
        {
            if (quote == code[outer.ContentEnd] && !outer.Has(LiteralTraits.Triple))
            {
                continue;
            }

            var opening = -1;
            for (var i = outer.ContentStart; i < outer.ContentEnd; i++)
            {
                if (code[i] == '\\' && !outer.Has(LiteralTraits.Raw))
                {
                    i++;
                }
                else if (code[i] == quote && opening >= 0)
                {
                    if (opening < place && place < i)
                    {
                        return new(opening, opening + 1, i, i + 1, LiteralTraits.Nested);
                    }

                    opening = -1;
                }
                else if (code[i] == quote && (i == outer.ContentStart || !char.IsLetterOrDigit(code[i - 1])))
                {
                    // O apóstrofo de "copo d'água" não abre um texto.
                    opening = i;
                }
            }
        }

        return null;
    }

    /// <summary>O trecho original já tinha a aspa sozinha, então quem preenche cuida dela do mesmo jeito.</summary>
    private static bool HasLoneQuote(string example, char quote) =>
        example.Replace(new string(quote, 2), "", StringComparison.Ordinal).Contains(quote, StringComparison.Ordinal);

    private static string? Explain(string text, string example, string code, CodeLiteral literal, Output output, bool endsLiteral)
    {
        var quote = code[literal.ContentEnd];
        var isSql = literal.IsNested || output is Output.SparkSql or Output.TSql;
        if (output == Output.Scala && !literal.IsNested && quote == '\'')
        {
            return text.Length == 1 || (text[0] == '\\' && example.StartsWith('\\')) ? null : "Entre aspas simples, o Scala aceita um único caractere.";
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (c == '\\')
            {
                if (literal.Has(LiteralTraits.Raw))
                {
                    // Em r"..." do Python, uma barra no fim protegeria a aspa que fecha o texto.
                    if (next != '\0' || !endsLiteral || output is not (Output.PySpark or Output.PythonSql or Output.Python) || literal.IsNested)
                    {
                        continue;
                    }
                }
                else if (next != '\0' && example.Contains('\\', StringComparison.Ordinal))
                {
                    // O trecho original já usava escapes, então quem preenche escreve do mesmo jeito.
                    i++;
                    continue;
                }

                return Refuse("a barra invertida (\\)");
            }

            if (c == quote)
            {
                // Em SQL a aspa dobrada é um escape. No Spark 3.5 ela junta dois textos, então só vale se já era assim.
                if (isSql && next == quote && (output == Output.TSql || example.Contains(new string(quote, 2), StringComparison.Ordinal)))
                {
                    i++;
                    continue;
                }

                // Entre três aspas, uma aspa no meio do texto não fecha nada.
                if (literal.Has(LiteralTraits.Triple) && i > 0 && next != '\0' && next != quote)
                {
                    continue;
                }

                return Refuse(quote == '"' ? "a aspa dupla (\")" : "a aspa simples (')");
            }

            if (literal.Has(LiteralTraits.Interpolated) && !example.Contains(c, StringComparison.Ordinal))
            {
                var isScala = output == Output.Scala;
                if (isScala ? c == '$' : c is '{' or '}')
                {
                    return Refuse(isScala ? "o cifrão ($)" : $"a chave ({c})");
                }
            }
        }

        return null;
    }

    private static string Refuse(string character) => $"O valor fica entre aspas no código, onde {character} tem outro sentido. Tire esse caractere.";
}
