using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CodeCookbook.Windows.Controls;

/// <summary>
/// Menu desenhado dentro da própria janela. Evita uma segunda janela do sistema, então o foco do teclado é
/// o comum e abrir o menu não conta como sair da paleta.
/// </summary>
public partial class MenuLayer : UserControl
{
    private const double Gap = 6;

    public static readonly DependencyProperty GroupsProperty = DependencyProperty.Register(
        nameof(Groups), typeof(IReadOnlyList<MenuGroup>), typeof(MenuLayer),
        new PropertyMetadata(Array.Empty<MenuGroup>(), static (d, _) => ((MenuLayer)d).OnGroupsChanged()));

    private FrameworkElement? anchor;
    private string? focusedLabel;

    public MenuLayer() => InitializeComponent();

    public event EventHandler? Closed;

    public IReadOnlyList<MenuGroup> Groups
    {
        get => (IReadOnlyList<MenuGroup>)GetValue(GroupsProperty);
        set => SetValue(GroupsProperty, value);
    }

    public bool IsOpen => Visibility == Visibility.Visible;

    public void OpenBelow(FrameworkElement owner, string explanation)
    {
        anchor = owner;
        focusedLabel = null;
        Explanation.Text = explanation;
        Visibility = Visibility.Visible;
        UpdateLayout();

        var position = owner.TranslatePoint(new Point(0, owner.ActualHeight + Gap), this);
        Panel.MaxHeight = Math.Max(140, ActualHeight - position.Y - 10);
        Panel.UpdateLayout();
        var left = Math.Max(8, Math.Min(position.X, ActualWidth - Panel.ActualWidth - 8));
        Panel.Margin = new Thickness(left, position.Y, 0, 0);
        FocusOption();
    }

    /// <summary>Fecha e devolve o foco ao botão que abriu o menu.</summary>
    public void Close(bool restoreFocus = true)
    {
        if (!IsOpen)
        {
            return;
        }

        Visibility = Visibility.Collapsed;
        if (restoreFocus)
        {
            anchor?.Focus();
        }

        Closed?.Invoke(this, EventArgs.Empty);
    }

    private void OnGroupsChanged()
    {
        if (IsOpen)
        {
            // Marcar uma opção refaz as contagens. O foco volta para a mesma opção.
            Dispatcher.InvokeAsync(FocusOption, DispatcherPriority.Loaded);
        }
    }

    private void FocusOption()
    {
        var options = Descendants<ToggleButton>(Panel).ToList();
        var target = options.Find(o => o.DataContext is MenuOption option && option.Label == focusedLabel)
            ?? options.Find(o => o.IsChecked == true)
            ?? options.FirstOrDefault();
        target?.Focus();
    }

    private void OnOptionFocused(object sender, KeyboardFocusChangedEventArgs e) =>
        focusedLabel = ((sender as FrameworkElement)?.DataContext as MenuOption)?.Label;

    private void OnOutsideClick(object sender, MouseButtonEventArgs e)
    {
        Close();
        e.Handled = true;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }
}
