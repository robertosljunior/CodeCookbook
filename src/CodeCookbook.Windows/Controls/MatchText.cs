using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using TextRange = CodeCookbook.Core.Search.TextRange;

namespace CodeCookbook.Windows.Controls;

/// <summary>Texto com os trechos encontrados pela busca em destaque.</summary>
public sealed class MatchText : TextBlock
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(string), typeof(MatchText), new PropertyMetadata("", OnChanged));

    public static readonly DependencyProperty MatchesProperty = DependencyProperty.Register(
        nameof(Matches), typeof(IReadOnlyList<TextRange>), typeof(MatchText), new PropertyMetadata(Array.Empty<TextRange>(), OnChanged));

    public string Source
    {
        get => (string)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public IReadOnlyList<TextRange> Matches
    {
        get => (IReadOnlyList<TextRange>)GetValue(MatchesProperty);
        set => SetValue(MatchesProperty, value);
    }

    private static void OnChanged(DependencyObject element, DependencyPropertyChangedEventArgs e) => ((MatchText)element).Rebuild();

    private void Rebuild()
    {
        Inlines.Clear();
        var text = Source ?? "";
        var position = 0;
        foreach (var range in Matches ?? [])
        {
            if (range.Start < position || range.Start + range.Length > text.Length)
            {
                continue;
            }

            if (range.Start > position)
            {
                Inlines.Add(new Run(text[position..range.Start]));
            }

            var match = new Run(text.Substring(range.Start, range.Length));
            match.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
            Inlines.Add(match);
            position = range.Start + range.Length;
        }

        if (position < text.Length)
        {
            Inlines.Add(new Run(text[position..]));
        }
    }
}
