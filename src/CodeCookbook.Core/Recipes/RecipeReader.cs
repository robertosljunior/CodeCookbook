using System.Collections.Frozen;
using System.Text.Json;
using System.Text.RegularExpressions;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Recipes;

/// <summary>Resultado da leitura de um arquivo de receita. Um erro nunca derruba as demais receitas.</summary>
public sealed record RecipeReadResult(Recipe? Recipe, IReadOnlyList<string> Errors, bool IsNewerVersion = false)
{
    public bool IsValid => Recipe is not null;
}

/// <summary>
/// Lê e valida o contrato v1. A leitura é manual para que cada problema aponte o campo em português
/// e para não depender de reflexão na abertura do aplicativo.
/// </summary>
public static partial class RecipeReader
{
    private static readonly FrozenDictionary<string, ParameterType> ParameterTypes = new Dictionary<string, ParameterType>
    {
        ["table"] = ParameterType.Table,
        ["column"] = ParameterType.Column,
        ["columns"] = ParameterType.Columns,
        ["integer"] = ParameterType.Integer,
        ["path"] = ParameterType.Path,
        ["text"] = ParameterType.Text,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenSet<string> PythonKeywords = new[]
    {
        "False", "None", "True", "and", "as", "assert", "async", "await", "break", "class", "continue", "def", "del",
        "elif", "else", "except", "finally", "for", "from", "global", "if", "import", "in", "is", "lambda", "nonlocal",
        "not", "or", "pass", "raise", "return", "try", "while", "with", "yield", "spark",
    }.ToFrozenSet(StringComparer.Ordinal);

    public static string TypeId(ParameterType type) => ParameterTypes.First(p => p.Value == type).Key;

    public static RecipeReadResult Read(string json, RecipeOrigin origin)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        }
        catch (JsonException ex)
        {
            var line = ex.LineNumber is { } n ? $" na linha {n + 1}" : "";
            return new(null, [$"O arquivo não é um JSON válido{line}."]);
        }

        using (document)
        {
            try
            {
                return new Reader(origin).Read(document.RootElement);
            }
            catch (InvalidOperationException)
            {
                // O JSON pode conter metade de um par UTF-16, como \ud83d sozinho. Só a leitura do texto descobre.
                return new(null, ["O arquivo tem um texto com um caractere danificado."]);
            }
        }
    }

    public static bool IsValidId(string id) => id.Length <= 80 && IdPattern().IsMatch(id);

    public static bool IsValidParameterId(string id) => id.Length <= 40 && ParameterIdPattern().IsMatch(id);

    /// <summary>
    /// Regras entre campos já lidos. O editor de receitas pessoais usa a mesma função antes de salvar.
    /// </summary>
    public static IReadOnlyList<string> Validate(Recipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        var errors = new List<string>();
        if (!IsValidId(recipe.Id))
        {
            errors.Add("O identificador da receita é inválido.");
        }

        if (string.IsNullOrWhiteSpace(recipe.Title))
        {
            errors.Add("Informe um título.");
        }
        else if (recipe.Title.Length > 120 || recipe.Title.Any(char.IsControl))
        {
            errors.Add("O título precisa ter uma linha e até 120 caracteres.");
        }

        ValidateParameters(recipe, errors);
        ValidateVariants(recipe, recipe.Variants, "variants", errors);
        if (recipe.Review?.Diagnostic is { } diagnostic)
        {
            ValidateVariants(recipe, diagnostic.Variants, "review.diagnostic.variants", errors);
        }

        if (recipe.Origin == RecipeOrigin.Factory)
        {
            if (recipe.Effect == Effect.Write && recipe.Review is not { Preconditions.Count: > 0 })
            {
                errors.Add("Receita de escrita do catálogo precisa de precondições em review.");
            }

            if (recipe.Effect == Effect.Unknown)
            {
                errors.Add("Receita do catálogo precisa declarar o efeito.");
            }

            errors.AddRange(recipe.Parameters
                .Where(p => !recipe.Variants.Any(v => v.Body.UsesParameter(p.Id)))
                .Select(p => $"O campo “{p.Id}” não é usado por nenhuma saída."));
        }

        return errors;
    }

    private static void ValidateParameters(Recipe recipe, List<string> errors)
    {
        var seen = new Dictionary<string, RecipeParameter>(StringComparer.Ordinal);
        foreach (var parameter in recipe.Parameters)
        {
            if (!IsValidParameterId(parameter.Id))
            {
                errors.Add($"O identificador de campo “{parameter.Id}” é inválido. Use letras sem acento, números e sublinhado.");
            }

            if (string.IsNullOrWhiteSpace(parameter.Label))
            {
                errors.Add($"O campo “{parameter.Id}” precisa de um rótulo.");
            }

            foreach (var otherId in parameter.DistinctFrom)
            {
                if (!seen.TryGetValue(otherId, out var other))
                {
                    errors.Add($"“{parameter.Id}” se compara com “{otherId}”, que precisa ser declarado antes dele.");
                }
                else if (ComparisonFamily(parameter.Type) is not { } family || family != ComparisonFamily(other.Type))
                {
                    errors.Add($"“{parameter.Id}” e “{otherId}” têm tipos que não podem ser comparados.");
                }
            }

            if (parameter.Min > parameter.Max)
            {
                errors.Add($"Os limites do campo “{parameter.Id}” estão invertidos.");
            }
            else if (parameter.Min is null && parameter.Max < RecipeParameter.DefaultMin)
            {
                errors.Add($"O campo “{parameter.Id}” tem máximo {parameter.Max}, mas sem min o menor valor é {RecipeParameter.DefaultMin}. Informe min.");
            }

            if (parameter.MaxParts is { } parts && (parameter.Type != ParameterType.Table || parts < 1))
            {
                errors.Add($"O limite de partes do campo “{parameter.Id}” só vale para tabelas e começa em 1.");
            }

            if (parameter.Type == ParameterType.Text && recipe.Origin == RecipeOrigin.Factory)
            {
                errors.Add($"O campo “{parameter.Id}” usa texto livre, permitido somente em receitas pessoais.");
            }

            if (!seen.TryAdd(parameter.Id, parameter))
            {
                errors.Add($"Há dois campos com o identificador “{parameter.Id}”.");
            }
        }
    }

    private static char? ComparisonFamily(ParameterType type) => type switch
    {
        ParameterType.Table => 't',
        ParameterType.Column or ParameterType.Columns => 'c',
        _ => null,
    };

    private static void ValidateVariants(Recipe recipe, IReadOnlyList<RecipeVariant> variants, string path, List<string> errors)
    {
        if (variants.Count == 0)
        {
            errors.Add($"Falta ao menos uma saída em {path}.");
        }

        var pairs = new HashSet<(Output, Target)>();
        foreach (var variant in variants)
        {
            var name = variant.Output.Info().Label;
            if (variant.Targets.Count == 0)
            {
                errors.Add($"{name} precisa de ao menos um destino.");
            }

            foreach (var target in variant.Targets)
            {
                if (!Vocabulary.CanRun(variant.Output, target))
                {
                    errors.Add($"{name} não roda em {target.Info().Label}.");
                }

                if (!pairs.Add((variant.Output, target)))
                {
                    errors.Add($"Há duas saídas {name} para {target.Info().Label}.");
                }

                if (recipe.Effect == Effect.Write && target == Target.FabricEndpoint)
                {
                    errors.Add("O SQL analytics endpoint é somente leitura e não recebe receitas de escrita.");
                }

                if (recipe.Origin == RecipeOrigin.Factory && target == Target.Generic)
                {
                    errors.Add($"{name} precisa de um destino real no catálogo distribuído.");
                }
            }

            if (recipe.Origin == RecipeOrigin.Factory && variant.Output == Output.Text)
            {
                errors.Add("“Outra linguagem” é permitida somente em receitas pessoais.");
            }

            if (variant.Body.Source.Length == 0)
            {
                errors.Add($"{name} está sem código.");
            }

            if (variant.Binding is { } binding && (!ParameterIdPattern().IsMatch(binding) || PythonKeywords.Contains(binding)))
            {
                errors.Add($"“{binding}” não serve como nome de variável Python.");
            }

            ValidateMarkers(recipe, variant, name, errors);
        }
    }

    private static void ValidateMarkers(Recipe recipe, RecipeVariant variant, string name, List<string> errors)
    {
        // Uma saída derivada usa o modelo da saída de origem, então o formato precisa servir à origem.
        var output = variant.DeriveFrom ?? variant.Output;
        foreach (var marker in variant.Body.Markers)
        {
            var parameter = recipe.FindParameter(marker.ParameterId);
            if (parameter is null)
            {
                errors.Add($"{name} usa o campo “{marker.ParameterId}”, que não foi declarado.");
                continue;
            }

            if (TemplateFormats.Find(marker.Format) is not { } format)
            {
                errors.Add($"{name} usa o formato desconhecido “{marker.Format}”.");
                continue;
            }

            if (!format.Accepts.Contains(parameter.Type))
            {
                errors.Add($"O formato “{format.Name}” não aceita o campo “{parameter.Id}”.");
            }

            if (!format.Outputs.Contains(output))
            {
                errors.Add($"O formato “{format.Name}” não serve para {output.Info().Label}.");
            }

            if (!parameter.Required && !format.AllowsMissing)
            {
                errors.Add($"O campo opcional “{parameter.Id}” precisa de um formato que aceite ausência.");
            }
        }

        if (recipe.Origin == RecipeOrigin.Factory && variant.Body.HasStrayBraces())
        {
            errors.Add($"{name} tem chaves duplas fora de um marcador válido.");
        }
        else if (!variant.Body.IsLiteral)
        {
            errors.AddRange(Template.FindMalformedMarkers(variant.Body.Source, [.. recipe.Parameters.Select(p => p.Id)])
                .Select(m => $"{name} tem “{m}”, que cita um campo fora do padrão {{{{campo|formato}}}} e sairia como texto."));
        }
    }

    [GeneratedRegex(@"\A[a-z][a-z0-9]*(?:[._-][a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ParameterIdPattern();

    private sealed class Reader(RecipeOrigin origin)
    {
        private readonly List<string> errors = [];

        public RecipeReadResult Read(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new(null, ["O arquivo precisa conter um objeto JSON."]);
            }

            var version = Int(root, "schemaVersion") ?? 0;
            if (version > Recipe.CurrentSchemaVersion)
            {
                return new(null, [$"A receita usa o formato {version}, mais novo que o suportado por esta versão do aplicativo."], IsNewerVersion: true);
            }

            if (version < 1)
            {
                return new(null, ["Falta schemaVersion ou o valor é inválido."]);
            }

            var parameters = Objects(root, "parameters").Select(ReadParameter).OfType<RecipeParameter>().ToList();
            var recipe = new Recipe
            {
                Id = String(root, "id", required: true),
                Revision = Int(root, "revision") ?? 1,
                Title = String(root, "title", required: true).Trim(),
                Summary = String(root, "summary"),
                Category = String(root, "category"),
                Aliases = Strings(root, "aliases"),
                Tags = Strings(root, "tags"),
                Effect = ReadEffect(root),
                Parameters = parameters,
                Variants = ReadVariants(root, "variants", parameters.Count > 0),
                Review = ReadReview(root, parameters.Count > 0),
                Origin = origin,
            };

            if (errors.Count == 0)
            {
                errors.AddRange(Validate(recipe));
            }

            return errors.Count == 0 ? new(recipe, []) : new(null, errors);
        }

        private Effect ReadEffect(JsonElement root)
        {
            var id = String(root, "effect");
            if (id.Length == 0)
            {
                return Effect.Unknown;
            }

            if (!Vocabulary.TryParseEffect(id, out var effect))
            {
                errors.Add($"O efeito “{id}” é desconhecido.");
            }

            return effect;
        }

        private RecipeParameter? ReadParameter(JsonElement element)
        {
            var typeId = String(element, "type", required: true);
            if (!ParameterTypes.TryGetValue(typeId, out var type))
            {
                errors.Add($"O tipo de campo “{typeId}” é desconhecido.");
                return null;
            }

            var id = String(element, "id", required: true);
            return new RecipeParameter
            {
                Id = id,
                Label = String(element, "label") is { Length: > 0 } label ? label : id,
                Type = type,
                Required = Bool(element, "required") ?? true,
                Example = String(element, "example"),
                Help = String(element, "help"),
                Reserved = Strings(element, "reserved"),
                DistinctFrom = Strings(element, "distinctFrom"),
                Min = Int(element, "min"),
                Max = Int(element, "max"),
                MaxParts = Int(element, "maxParts"),
                ByTarget = ReadHints(element),
            };
        }

        private FrozenDictionary<Target, ParameterHint> ReadHints(JsonElement element)
        {
            if (!element.TryGetProperty("byTarget", out var hints) || hints.ValueKind == JsonValueKind.Null)
            {
                return FrozenDictionary<Target, ParameterHint>.Empty;
            }

            if (hints.ValueKind != JsonValueKind.Object)
            {
                errors.Add("O campo byTarget precisa ser um objeto.");
                return FrozenDictionary<Target, ParameterHint>.Empty;
            }

            var byTarget = new Dictionary<Target, ParameterHint>();
            foreach (var item in hints.EnumerateObject())
            {
                if (!Vocabulary.TryParseTarget(item.Name, out var target) || item.Value.ValueKind != JsonValueKind.Object)
                {
                    errors.Add($"byTarget tem uma entrada inválida em “{item.Name}”.");
                    continue;
                }

                byTarget[target] = new(String(item.Value, "example"), String(item.Value, "help"));
            }

            return byTarget.ToFrozenDictionary();
        }

        private List<RecipeVariant> ReadVariants(JsonElement parent, string name, bool hasParameters)
        {
            var drafts = new List<(RecipeVariant Variant, Output? DeriveFrom)>();
            foreach (var element in Objects(parent, name))
            {
                var outputId = String(element, "output", required: true);
                if (!Vocabulary.TryParseOutput(outputId, out var output))
                {
                    errors.Add($"A saída “{outputId}” é desconhecida.");
                    continue;
                }

                var targets = new List<Target>();
                foreach (var targetId in Strings(element, "targets"))
                {
                    if (Vocabulary.TryParseTarget(targetId, out var target))
                    {
                        targets.Add(target);
                    }
                    else
                    {
                        errors.Add($"O destino “{targetId}” é desconhecido.");
                    }
                }

                var draft = new RecipeVariant
                {
                    Output = output,
                    Targets = targets,
                    Body = Template.Literal(""),
                    Binding = String(element, "binding") is { Length: > 0 } binding ? binding : null,
                    Note = String(element, "note"),
                };

                if (Has(element, "deriveFrom"))
                {
                    drafts.Add(ReadDerived(element, draft));
                }
                else
                {
                    var text = String(element, "template", required: true);
                    drafts.Add((draft with { Body = IsTemplate(element, hasParameters) ? Template.Parse(text) : Template.Literal(text) }, null));
                }
            }

            return [.. drafts.Select(d => d.DeriveFrom is { } source ? Resolve(d.Variant, source, drafts) : d.Variant)];
        }

        private (RecipeVariant, Output?) ReadDerived(JsonElement element, RecipeVariant draft)
        {
            var sourceId = String(element, "deriveFrom");
            var wrapper = String(element, "wrapper");
            if (Has(element, "template"))
            {
                errors.Add($"{draft.Output.Info().Label} declara template e deriveFrom ao mesmo tempo.");
            }

            if (wrapper != "sparkSqlPython" || sourceId != "spark-sql" || draft.Output != Output.PythonSql)
            {
                errors.Add("O único invólucro permitido é sparkSqlPython, de spark-sql para python-sql.");
                return (draft, null);
            }

            return (draft with { Wrapper = Wrapper.SparkSqlPython, DeriveFrom = Output.SparkSql }, Output.SparkSql);
        }

        /// <summary>A origem precisa ter modelo próprio, o que impede cadeias e referências circulares.</summary>
        private RecipeVariant Resolve(RecipeVariant variant, Output source, List<(RecipeVariant Variant, Output? DeriveFrom)> drafts)
        {
            var match = drafts.FirstOrDefault(d =>
                d.DeriveFrom is null && d.Variant.Output == source && variant.Targets.All(d.Variant.Targets.Contains));
            if (match.Variant is null)
            {
                errors.Add($"{variant.Output.Info().Label} deriva de {source.Info().Label}, mas não há essa saída com modelo próprio para os mesmos destinos.");
                return variant;
            }

            return variant with { Body = match.Variant.Body };
        }

        /// <summary>
        /// O catálogo é sempre modelo. Um trecho pessoal é literal, a menos que declare o modo de modelo
        /// ou campos a preencher.
        /// </summary>
        private bool IsTemplate(JsonElement element, bool hasParameters)
        {
            switch (String(element, "mode"))
            {
                case "template":
                    return true;
                case "literal":
                    return false;
                case "":
                    return origin == RecipeOrigin.Factory || hasParameters;
                case var unknown:
                    errors.Add($"O modo “{unknown}” é desconhecido.");
                    return false;
            }
        }

        private RecipeReview? ReadReview(JsonElement root, bool hasParameters)
        {
            if (!root.TryGetProperty("review", out var element) || element.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            RecipeDiagnostic? diagnostic = null;
            if (element.TryGetProperty("diagnostic", out var inner) && inner.ValueKind == JsonValueKind.Object)
            {
                diagnostic = new RecipeDiagnostic
                {
                    Title = String(inner, "title", required: true),
                    Summary = String(inner, "summary"),
                    Variants = ReadVariants(inner, "variants", hasParameters),
                };
            }

            return new RecipeReview
            {
                Preconditions = Strings(element, "preconditions"),
                Warning = String(element, "warning"),
                Diagnostic = diagnostic,
            };
        }

        /// <summary>Nulo conta como ausente, como nos demais campos opcionais.</summary>
        private static bool Has(JsonElement parent, string name) => parent.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null;

        private string String(JsonElement parent, string name, bool required = false)
        {
            if (parent.TryGetProperty(name, out var value))
            {
                if (value.ValueKind == JsonValueKind.String)
                {
                    var text = value.GetString()!;
                    if (!required || !string.IsNullOrWhiteSpace(text))
                    {
                        return text;
                    }
                }
                else if (value.ValueKind != JsonValueKind.Null)
                {
                    errors.Add($"O campo {name} precisa ser um texto.");
                    return "";
                }
            }

            if (required)
            {
                errors.Add($"Falta o campo {name}.");
            }

            return "";
        }

        private int? Int(JsonElement parent, string name)
        {
            if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            {
                return number;
            }

            errors.Add($"O campo {name} precisa ser um número inteiro.");
            return null;
        }

        private bool? Bool(JsonElement parent, string name)
        {
            if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return value.GetBoolean();
            }

            errors.Add($"O campo {name} precisa ser verdadeiro ou falso.");
            return null;
        }

        private List<string> Strings(JsonElement parent, string name)
        {
            var items = new List<string>();
            foreach (var item in Items(parent, name))
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    errors.Add($"A lista {name} precisa conter somente textos.");
                }
                else if (item.GetString()!.Trim() is { Length: > 0 } text)
                {
                    items.Add(text);
                }
            }

            return items;
        }

        private IEnumerable<JsonElement> Objects(JsonElement parent, string name)
        {
            foreach (var item in Items(parent, name))
            {
                if (item.ValueKind == JsonValueKind.Object)
                {
                    yield return item;
                }
                else
                {
                    errors.Add($"A lista {name} precisa conter somente objetos.");
                }
            }
        }

        private JsonElement.ArrayEnumerator Items(JsonElement parent, string name)
        {
            if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                return default;
            }

            if (value.ValueKind == JsonValueKind.Array)
            {
                return value.EnumerateArray();
            }

            errors.Add($"O campo {name} precisa ser uma lista.");
            return default;
        }
    }
}
