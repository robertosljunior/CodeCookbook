using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Search;

/// <summary>
/// Foco: muda a ordem e a variante sugerida, nunca esconde resultados. Plataforma nula significa "Todos".
/// </summary>
public sealed record SearchPreference(Platform? Platform, Output Output)
{
    public static SearchPreference Default { get; } = new(Recipes.Platform.Fabric, Output.PySpark);
}

/// <summary>
/// Restrições escolhidas por clique. Categorias diferentes se combinam por interseção e valores da
/// mesma categoria por união, sempre sobre a mesma variante.
/// </summary>
public sealed record SearchFilters
{
    public static SearchFilters None { get; } = new();

    public IReadOnlyList<Platform> Platforms { get; init; } = [];

    public IReadOnlyList<Target> Targets { get; init; } = [];

    public IReadOnlyList<Output> Outputs { get; init; } = [];

    public IReadOnlyList<string> Categories { get; init; } = [];

    public IReadOnlyList<Effect> Effects { get; init; } = [];

    public bool FavoritesOnly { get; init; }

    public bool PersonalOnly { get; init; }

    public bool IsEmpty =>
        Platforms.Count + Targets.Count + Outputs.Count + Categories.Count + Effects.Count == 0 && !FavoritesOnly && !PersonalOnly;
}

public sealed record SearchRequest
{
    public string Text { get; init; } = "";

    public SearchFilters Filters { get; init; } = SearchFilters.None;

    public SearchPreference Preference { get; init; } = SearchPreference.Default;

    /// <summary>IDs favoritos na ordem de exibição.</summary>
    public IReadOnlyList<string> Favorites { get; init; } = [];

    /// <summary>IDs das últimas cópias, da mais nova para a mais antiga.</summary>
    public IReadOnlyList<string> Recent { get; init; } = [];

    /// <summary>Lista o catálogo inteiro quando a busca está vazia.</summary>
    public bool BrowseAll { get; init; }
}

public enum HitSection
{
    Results,
    Approximate,
    Favorites,
    Recent,
    Suggestions,
    All,
}

/// <summary>Faixas de relevância, da mais forte para a mais fraca. Nada promove um item de faixa.</summary>
public enum MatchBand
{
    /// <summary>Título, alias ou função principal igual ao que foi digitado.</summary>
    Exact,

    /// <summary>Todos os termos no título ou nos aliases.</summary>
    Title,

    /// <summary>Todos os termos no título ou nos aliases, algum deles por sinônimo.</summary>
    Synonym,

    /// <summary>Algum termo ainda incompleto.</summary>
    Prefix,

    /// <summary>Algum termo apenas em marcador ou categoria.</summary>
    Tag,

    /// <summary>Algum termo apenas no resumo ou no nome de um campo.</summary>
    Summary,

    /// <summary>Algum termo apenas no corpo do código.</summary>
    Code,

    /// <summary>Algum termo com uma letra de diferença.</summary>
    Typo,

    /// <summary>Faltou algum termo.</summary>
    Partial,

    /// <summary>Lista sem texto de busca.</summary>
    None,
}

/// <summary>Uma tarefa com a variante e o destino que a interface vai mostrar e copiar.</summary>
public sealed record SearchHit(
    Recipe Recipe,
    RecipeVariant Variant,
    Target Target,
    HitSection Section,
    MatchBand Band,
    double Score,
    string? MatchedAlias);

public readonly record struct TextRange(int Start, int Length);

/// <summary>Dois filtros que nenhuma receita poderia satisfazer juntos.</summary>
public sealed record FilterConflict(string First, string Second);

public sealed record SearchResponse
{
    public required ParsedQuery Query { get; init; }

    public required IReadOnlyList<SearchHit> Hits { get; init; }

    /// <summary>Filtros clicados somados aos reconhecidos no texto.</summary>
    public required SearchFilters EffectiveFilters { get; init; }

    public FilterConflict? Conflict { get; init; }

    /// <summary>Termos sem correspondência. Preenchido quando a lista é aproximada.</summary>
    public IReadOnlyList<string> UnmatchedTerms { get; init; } = [];

    /// <summary>Palavra final ignorada por ser o começo de um filtro conhecido.</summary>
    public string? PendingFilter { get; init; }

    internal IReadOnlyDictionary<string, int> MatchedTokens { get; init; } = new Dictionary<string, int>();

    /// <summary>Trechos do texto exibido que explicam por que o item apareceu.</summary>
    public IReadOnlyList<TextRange> Highlight(string text)
    {
        if (MatchedTokens.Count == 0 || string.IsNullOrEmpty(text))
        {
            return [];
        }

        var ranges = new List<TextRange>();
        foreach (var token in SearchText.Segments(text))
        {
            if (MatchedTokens.TryGetValue(token.Text, out var length))
            {
                ranges.Add(new(token.Start, Math.Min(length, token.Length)));
            }
        }

        return ranges;
    }
}

/// <summary>Por que uma busca com filtros não trouxe nada e o que a resolveria.</summary>
public sealed record EmptyExplanation(
    int WithoutFilters,
    IReadOnlyList<(Target Target, int Count)> OtherTargets);
