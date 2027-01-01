using System.Globalization;
using System.Text;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Recipes;

/// <summary>Troca de um trecho. As posições valem para o texto antes de qualquer troca da mesma lista.</summary>
public readonly record struct TextEdit(int Start, int Length, string Replacement);

/// <summary>Palpite para o trecho selecionado. A pessoa pode mudar tudo antes de confirmar.</summary>
public sealed record ParameterSuggestion(string Value, ParameterType Type, int Occurrences);

/// <summary>
/// Transforma trechos de um código em campos, e campos de volta em texto. Com o mesmo valor do trecho
/// original, o resultado continua equivalente ao código que a pessoa colou.
/// </summary>
public static class Parametrizer
{
    /// <summary>Nulo quando a seleção não serve: vazia, cortando um texto, com várias linhas ou sobre um campo já criado.</summary>
    public static ParameterSuggestion? Suggest(string code, int start, int length, Output output)
    {
        var map = new CodeMap(code, output);
        if (map.Select(start, length) is not { } pick)
        {
            return null;
        }

        var type = map.GuessType(pick);
        return new(map.ValueOf(pick, type), type, map.FindAll(pick, type).Count);
    }

    /// <summary>
    /// Trocas que criam o campo. Quando o texto entre aspas inteiro vira campo, as aspas entram na troca e
    /// passam a ser geradas com o escape correto. Nos demais casos o estilo original é mantido.
    /// </summary>
    public static IReadOnlyList<TextEdit> Extract(
        string code, int start, int length, Output output, string parameterId, ParameterType type, bool everywhere)
    {
        var map = new CodeMap(code, output);
        if (map.Select(start, length) is not { } pick)
        {
            return [];
        }

        var edits = new List<TextEdit>();
        foreach (var place in everywhere ? map.FindAll(pick, type) : [pick])
        {
            var slot = map.Locate(place, type);
            if (edits.Count == 0 || edits[^1].Start + edits[^1].Length <= slot.Start)
            {
                edits.Add(new(slot.Start, slot.End - slot.Start, Template.Marker(parameterId, slot.Format)));
            }
        }

        return edits;
    }

    /// <summary>Motivo para o tipo escolhido não servir para o trecho. Nulo quando serve.</summary>
    public static string? ExplainMismatch(string code, int start, int length, ParameterType type, Output output)
    {
        var map = new CodeMap(code, output);
        return map.Select(start, length) is { } pick ? map.ExplainMismatch(pick, type) : null;
    }

    /// <summary>Diz o que acontece com o que cerca o trecho: aspas, delimitadores e prefixos de coluna. Vazio quando não há nada a dizer.</summary>
    public static string ExplainSurroundings(string code, int start, int length, ParameterType type, Output output)
    {
        var map = new CodeMap(code, output);
        if (map.Select(start, length) is not { } pick)
        {
            return "";
        }

        var slot = map.Locate(pick, type);
        var delimiters = slot.Format switch
        {
            "pyString" or "scalaString" or "sparkString" or "tsqlString" or "pyColumns" or "scalaColumns" =>
                "As aspas ao redor entram na troca e passam a ser geradas pelo campo.",
            "sparkTable" or "sparkColumns" => "O campo coloca as crases de novo.",
            "tsqlTable" or "tsqlColumns" => "O campo coloca os colchetes de novo.",
            "sparkName" => "Um nome com acento ou reservado sai com crases.",
            "tsqlName" => "Um nome com acento ou reservado sai com colchetes.",
            _ when slot.Start > 0 && slot.End < code.Length && code[slot.Start - 1] is '"' or '\'' && code[slot.End] is '"' or '\'' =>
                "As aspas ao redor continuam no código.",
            _ => "",
        };
        return type == ParameterType.Table && map.PrefixLeftBehind(pick) is { } prefix
            ? $"{delimiters} O prefixo {prefix}. continua igual nas colunas. Escreva AS {prefix} depois da tabela para ele valer com qualquer nome.".TrimStart()
            : delimiters;
    }

    /// <summary>O valor que o campo deve ter para reproduzir o código atual.</summary>
    public static string ValueOf(string code, int start, int length, ParameterType type, Output output)
    {
        var map = new CodeMap(code, output);
        return map.Select(start, length) is { } pick ? map.ValueOf(pick, type) : "";
    }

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

    /// <summary>Trocas que passam os campos para os formatos de outra linguagem. O que não tem equivalente fica como está.</summary>
    public static IReadOnlyList<TextEdit> Translate(string code, Output output) =>
    [
        .. Template.FindMarkers(code)
            .Select(m => (Marker: m, Format: TemplateFormats.EquivalentIn(m.Format, output)))
            .Where(m => m.Format is not null && m.Format != m.Marker.Format)
            .Select(m => new TextEdit(m.Marker.Start, m.Marker.Length, Template.Marker(m.Marker.ParameterId, m.Format!))),
    ];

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

        // Metade de um emoji faria Normalize lançar. EnumerateRunes a troca por um caractere comum.
        foreach (var c in string.Concat(label.EnumerateRunes()).Normalize(NormalizationForm.FormD).ToLowerInvariant())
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
}
