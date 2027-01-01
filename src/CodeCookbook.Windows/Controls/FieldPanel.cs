using System.Windows;
using System.Windows.Controls;

namespace CodeCookbook.Windows.Controls;

/// <summary>
/// Dispõe os campos em duas colunas quando há espaço. Um campo sem par ocupa a linha inteira. A ordem de
/// leitura e de Tab continua a mesma da receita.
/// </summary>
public sealed class FieldPanel : Panel
{
    private const double TwoColumnWidth = 430;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? TwoColumnWidth : availableSize.Width;
        double height = 0;
        foreach (var (children, childWidth) in Rows(width))
        {
            double row = 0;
            foreach (var child in children)
            {
                child.Measure(new Size(childWidth, double.PositiveInfinity));
                row = Math.Max(row, child.DesiredSize.Height);
            }

            height += row;
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double top = 0;
        foreach (var (children, childWidth) in Rows(finalSize.Width))
        {
            var height = children.Max(c => c.DesiredSize.Height);
            for (var i = 0; i < children.Length; i++)
            {
                children[i].Arrange(new Rect(i * childWidth, top, childWidth, height));
            }

            top += height;
        }

        return finalSize;
    }

    private IEnumerable<(UIElement[] Children, double Width)> Rows(double width)
    {
        var columns = width >= TwoColumnWidth ? 2 : 1;
        for (var i = 0; i < InternalChildren.Count; i += columns)
        {
            var row = InternalChildren.Cast<UIElement>().Skip(i).Take(columns).ToArray();
            yield return (row, width / row.Length);
        }
    }
}
