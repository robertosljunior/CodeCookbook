using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace CodeCookbook.Core.Recipes;

/// <summary>Grava uma receita pessoal no contrato v1, em JSON legível.</summary>
public static class RecipeWriter
{
    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,

        // Arquivo local em UTF-8. Mantém acentos e crases legíveis para quem abrir no editor.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Write(Recipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", Recipe.CurrentSchemaVersion);
            writer.WriteString("id", recipe.Id);
            writer.WriteNumber("revision", recipe.Revision);
            writer.WriteString("title", recipe.Title);
            writer.WriteString("summary", recipe.Summary);
            writer.WriteString("category", recipe.Category);
            WriteStrings(writer, "aliases", recipe.Aliases);
            WriteStrings(writer, "tags", recipe.Tags);
            writer.WriteString("effect", recipe.Effect.Id());

            writer.WriteStartArray("parameters");
            foreach (var parameter in recipe.Parameters)
            {
                WriteParameter(writer, parameter);
            }

            writer.WriteEndArray();
            WriteVariants(writer, recipe.Variants);
            if (recipe.Review is { } review)
            {
                WriteReview(writer, review);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    private static void WriteParameter(Utf8JsonWriter writer, RecipeParameter parameter)
    {
        writer.WriteStartObject();
        writer.WriteString("id", parameter.Id);
        writer.WriteString("label", parameter.Label);
        writer.WriteString("type", RecipeReader.TypeId(parameter.Type));
        writer.WriteBoolean("required", parameter.Required);
        WriteOptional(writer, "example", parameter.Example);
        WriteOptional(writer, "help", parameter.Help);
        if (parameter.Reserved.Count > 0)
        {
            WriteStrings(writer, "reserved", parameter.Reserved);
        }

        if (parameter.DistinctFrom.Count > 0)
        {
            WriteStrings(writer, "distinctFrom", parameter.DistinctFrom);
        }

        if (parameter.Min is { } min)
        {
            writer.WriteNumber("min", min);
        }

        if (parameter.Max is { } max)
        {
            writer.WriteNumber("max", max);
        }

        if (parameter.MaxParts is { } parts)
        {
            writer.WriteNumber("maxParts", parts);
        }

        if (parameter.ByTarget.Count > 0)
        {
            writer.WriteStartObject("byTarget");
            foreach (var (target, hint) in parameter.ByTarget.OrderBy(p => p.Key))
            {
                writer.WriteStartObject(target.Info().Id);
                WriteOptional(writer, "example", hint.Example);
                WriteOptional(writer, "help", hint.Help);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static void WriteVariants(Utf8JsonWriter writer, IReadOnlyList<RecipeVariant> variants)
    {
        writer.WriteStartArray("variants");
        foreach (var variant in variants)
        {
            writer.WriteStartObject();
            writer.WriteString("output", variant.Output.Info().Id);
            WriteStrings(writer, "targets", variant.Targets.Select(t => t.Info().Id));
            if (variant.DeriveFrom is { } source)
            {
                writer.WriteString("deriveFrom", source.Info().Id);
                writer.WriteString("wrapper", "sparkSqlPython");
                WriteOptional(writer, "binding", variant.Binding);
            }
            else
            {
                writer.WriteString("mode", variant.Body.IsLiteral ? "literal" : "template");
                writer.WriteString("template", variant.Body.Source);
            }

            WriteOptional(writer, "note", variant.Note);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteReview(Utf8JsonWriter writer, RecipeReview review)
    {
        writer.WriteStartObject("review");
        WriteStrings(writer, "preconditions", review.Preconditions);
        WriteOptional(writer, "warning", review.Warning);
        if (review.Diagnostic is { } diagnostic)
        {
            writer.WriteStartObject("diagnostic");
            writer.WriteString("title", diagnostic.Title);
            WriteOptional(writer, "summary", diagnostic.Summary);
            WriteVariants(writer, diagnostic.Variants);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteStrings(Utf8JsonWriter writer, string name, IEnumerable<string> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }
}
