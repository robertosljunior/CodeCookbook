namespace CodeCookbook.Windows.Controls;

/// <summary>
/// Opção de escolha única, como uma linguagem ou um tema. O objeto permanece o mesmo quando a seleção
/// muda, então quem navega pelo teclado não perde o foco.
/// </summary>
public sealed class Choice(string label, Func<bool> isSelected, Action select) : ObservableObject
{
    public string Label { get; } = label;

    public bool IsSelected
    {
        get => isSelected();
        set
        {
            if (value && !isSelected())
            {
                select();
            }

            Notify();
        }
    }

    public static void RefreshAll(IEnumerable<Choice> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        foreach (var choice in choices)
        {
            choice.Notify(nameof(IsSelected));
        }
    }
}
