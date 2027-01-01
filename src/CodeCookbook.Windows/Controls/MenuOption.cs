namespace CodeCookbook.Windows.Controls;

/// <summary>Uma opção de filtro, preferência ou ação, com a quantidade de receitas que ela traria.</summary>
public sealed class MenuOption(string label, int? count, bool isSelected, Action toggle) : ObservableObject
{
    private bool isSelected = isSelected;

    public string Label { get; } = label;

    public int? Count { get; } = count;

    public string AccessibleName => Count is { } n ? $"{Label}, {n} {(n == 1 ? "receita" : "receitas")}" : Label;

    /// <summary>A mudança vem do clique ou da barra de espaço. O menu é reconstruído em seguida.</summary>
    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (Set(ref isSelected, value))
            {
                toggle();
            }
        }
    }
}

public sealed record MenuGroup(string Title, IReadOnlyList<MenuOption> Options);
