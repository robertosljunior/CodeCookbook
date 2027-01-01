using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Search;

namespace CodeCookbook.Windows.Palette;

/// <summary>Linha da lista. Mostra a saída que será copiada, para que nada mude de linguagem sem aviso.</summary>
public sealed class ResultItem(SearchHit hit, VariantChoice choice, IReadOnlyList<TextRange> matches, string? section, bool isFavorite)
    : ObservableObject
{
    private VariantChoice choice = choice;
    private bool isFavorite = isFavorite;

    public Recipe Recipe => hit.Recipe;

    public string Title => hit.Recipe.Title;

    public IReadOnlyList<TextRange> Matches { get; } = matches;

    public string Summary => hit.Recipe.Summary;

    /// <summary>Termo que trouxe a receita quando ele não está no título, como "dedup".</summary>
    public string? MatchedAlias => hit.MatchedAlias;

    /// <summary>Título da seção, presente somente na primeira linha dela.</summary>
    public string? Section { get; } = section;

    public VariantChoice Choice
    {
        get => choice;
        set
        {
            if (Set(ref choice, value))
            {
                Notify(nameof(OutputLabel));
                Notify(nameof(AccessibleName));
            }
        }
    }

    public string OutputLabel => Choice.Variant.Output.Info().Label;

    public bool IsWrite => Recipe.Effect == Effect.Write;

    public bool IsPersonal => Recipe.IsPersonal;

    public bool IsFavorite
    {
        get => isFavorite;
        set => Set(ref isFavorite, value);
    }

    /// <summary>Lido pelo leitor de tela ao mover a seleção.</summary>
    public string AccessibleName => string.Join(", ", new[]
    {
        Title,
        OutputLabel,
        IsWrite ? Recipe.Effect.Label() : null,
        IsPersonal ? "receita pessoal" : null,
        IsFavorite ? "favorita" : null,
    }.OfType<string>());

    public override string ToString() => AccessibleName;
}
