using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Search;

namespace CodeCookbook.Windows.Palette;

/// <summary>Restrição em vigor, mostrada com um botão para removê-la.</summary>
public sealed record FilterChip(string Label, bool IsFromText, ActionCommand Remove)
{
    public string AccessibleName => $"Remover filtro {Label}";

    public string Hint => IsFromText
        ? "Filtro reconhecido no texto. Remova aqui ou apague a palavra. Use aspas para buscar a palavra em si."
        : "Mostra somente receitas com esta característica.";
}

public sealed record EmptyAction(string Label, ActionCommand Command);

/// <summary>Explica uma lista vazia e oferece saídas que preservam o texto digitado.</summary>
public sealed record EmptyState(string Title, string Message, IReadOnlyList<EmptyAction> Actions);

public enum StatusKind
{
    Info,
    Problem,
}

public sealed record StatusMessage(string Text, StatusKind Kind, string? ActionLabel = null, ActionCommand? Action = null);

/// <summary>Aviso que fica no alto da paleta até ser resolvido ou dispensado.</summary>
public sealed record Notice(string Text, string? ActionLabel = null, ActionCommand? Action = null);

/// <summary>Dica de teclado do rodapé, conforme o passo atual.</summary>
public sealed record KeyHint(string Keys, string Label);

/// <summary>Cópia concluída. Não carrega o código nem os valores preenchidos.</summary>
public sealed record CopiedRecipe(string Title, string OutputLabel, string PasteHint);

public enum EditorIntent
{
    New,
    Edit,
    Duplicate,
}

/// <summary>Pedido para abrir o editor. Em uma receita nova o título pode vir da busca sem resultado.</summary>
public sealed record EditorRequest(EditorIntent Intent, Recipe? Recipe, string? SuggestedTitle = null, VariantChoice? Choice = null);
