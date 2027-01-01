using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Search;

/// <summary>Uma saída com o destino em que ela será validada e copiada.</summary>
public sealed record VariantChoice(RecipeVariant Variant, Target Target);

/// <summary>
/// Regra única de compatibilidade entre filtros, preferência e variantes. A busca e as abas da paleta
/// usam o mesmo objeto, então uma aba nunca oferece algo que o filtro excluiu.
/// </summary>
public sealed class VariantSelector
{
    private const int MaxVariants = 32;
    private const int OtherPlatform = 100;

    private readonly SearchFilters filters;
    private readonly SearchPreference preference;
    private readonly HashSet<Target>? targets;

    public VariantSelector(SearchFilters filters, SearchPreference preference)
    {
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentNullException.ThrowIfNull(preference);
        this.filters = filters;
        this.preference = preference;
        targets = AllowedTargets(filters);
    }

    /// <summary>
    /// Destinos aceitos pelos filtros. Nulo quando não há restrição, caso em que receitas sem destino
    /// também valem.
    /// </summary>
    public static HashSet<Target>? AllowedTargets(SearchFilters filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        if (filters.Platforms.Count + filters.Targets.Count == 0)
        {
            return null;
        }

        return [.. Vocabulary.Targets
            .Where(t => filters.Platforms.Count == 0 || filters.Platforms.Contains(t.Platform))
            .Where(t => filters.Targets.Count == 0 || filters.Targets.Contains(t.Target))
            .Select(t => t.Target)];
    }

    /// <summary>Um bit por variante que atende a todos os filtros ao mesmo tempo.</summary>
    public uint AllowedMask(Recipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        uint mask = 0;
        for (var v = 0; v < Math.Min(recipe.Variants.Count, MaxVariants); v++)
        {
            var variant = recipe.Variants[v];
            if ((filters.Outputs.Count == 0 || filters.Outputs.Contains(variant.Output))
                && (targets is null || variant.Targets.Any(targets.Contains)))
            {
                mask |= 1u << v;
            }
        }

        return mask;
    }

    /// <summary>
    /// Saídas compatíveis, uma por linguagem, na ordem do vocabulário. Cada uma vem com o destino
    /// preferido entre os que os filtros aceitam.
    /// </summary>
    public IReadOnlyList<VariantChoice> Compatible(Recipe recipe)
    {
        var best = new SortedDictionary<Output, (VariantChoice Choice, int Rank)>();
        foreach (var (variant, target, rank) in Candidates(recipe, uint.MaxValue))
        {
            if (!best.TryGetValue(variant.Output, out var current) || rank < current.Rank)
            {
                best[variant.Output] = (new(variant, target), rank);
            }
        }

        return [.. best.Values.Select(b => b.Choice)];
    }

    /// <summary>A saída sugerida: plataforma preferida primeiro, depois a linguagem mais próxima da preferida.</summary>
    /// <param name="recipe">Receita procurada.</param>
    /// <param name="among">Um bit por variante que pode ser sugerida, além do que os filtros já exigem.</param>
    public VariantChoice? Choose(Recipe recipe, uint among = uint.MaxValue)
    {
        (RecipeVariant? Variant, Target Target, int Rank) best = (null, default, int.MaxValue);
        foreach (var candidate in Candidates(recipe, among))
        {
            if (candidate.Rank < best.Rank)
            {
                best = candidate;
            }
        }

        return best.Variant is null ? null : new(best.Variant, best.Target);
    }

    /// <summary>Zero quando plataforma e linguagem são as preferidas. Usado para desempatar resultados.</summary>
    public int PreferenceRank(RecipeVariant variant, Target target)
    {
        ArgumentNullException.ThrowIfNull(variant);
        return (MatchesPlatform(target) ? 0 : 2) + (variant.Output == preference.Output ? 0 : 1);
    }

    private IEnumerable<(RecipeVariant Variant, Target Target, int Rank)> Candidates(Recipe recipe, uint among)
    {
        var allowed = AllowedMask(recipe) & among;
        for (var v = 0; v < Math.Min(recipe.Variants.Count, MaxVariants); v++)
        {
            if ((allowed & (1u << v)) == 0)
            {
                continue;
            }

            var variant = recipe.Variants[v];
            foreach (var target in variant.Targets)
            {
                if (targets is null || targets.Contains(target))
                {
                    var rank = (MatchesPlatform(target) ? 0 : OtherPlatform) + OutputPreference.Distance(preference.Output, variant.Output);
                    yield return (variant, target, rank);
                }
            }
        }
    }

    private bool MatchesPlatform(Target target) =>
        preference.Platform is not { } platform || target.Info().Platform == platform;
}
