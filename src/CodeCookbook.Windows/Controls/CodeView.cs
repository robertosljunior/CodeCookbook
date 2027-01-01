using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using CodeCookbook.Core.Highlighting;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;
using CodeCookbook.Windows.Desktop;

namespace CodeCookbook.Windows.Controls;

/// <summary>O que a prévia mostra: exatamente o resultado que a cópia usa, com a linguagem para o realce.</summary>
public sealed record CodePreview(RenderResult Result, Output Output);

/// <summary>
/// Prévia somente leitura com realce de sintaxe. Os valores preenchidos ganham fundo próprio, e um campo
/// pendente aparece como lugar reservado. Seleção e Ctrl + C continuam funcionando, sempre como texto puro.
/// </summary>
public sealed class CodeView : RichTextBox
{
    /// <summary>Acima disso o realce custa mais do que ajuda.</summary>
    private const int MaxHighlighted = 30_000;

    public static readonly DependencyProperty PreviewProperty = DependencyProperty.Register(
        nameof(Preview), typeof(CodePreview), typeof(CodeView), new PropertyMetadata(null, static (d, _) => ((CodeView)d).Rebuild()));

    private static readonly Dictionary<CodeTokenKind, string> SyntaxBrushes = new()
    {
        [CodeTokenKind.Keyword] = "SyntaxKeywordBrush",
        [CodeTokenKind.Function] = "SyntaxFunctionBrush",
        [CodeTokenKind.String] = "SyntaxStringBrush",
        [CodeTokenKind.Number] = "SyntaxNumberBrush",
        [CodeTokenKind.Comment] = "SyntaxCommentBrush",
        [CodeTokenKind.Identifier] = "SyntaxIdentifierBrush",
        [CodeTokenKind.Escape] = "SyntaxEscapeBrush",
    };

    public CodeView()
    {
        IsReadOnly = true;
        IsUndoEnabled = false;
        IsReadOnlyCaretVisible = false;
        AcceptsTab = false;
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        Padding = new Thickness(0);
        FocusVisualStyle = null;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        SetResourceReference(ForegroundProperty, "TextBrush");
        SetResourceReference(FontFamilyProperty, "CodeFont");
        SetResourceReference(SelectionBrushProperty, "SelectionBrush");
        SetResourceReference(ContextMenuProperty, "ReadOnlyTextMenu");
        DataObject.AddCopyingHandler(this, OnCopying);
    }

    public CodePreview? Preview
    {
        get => (CodePreview?)GetValue(PreviewProperty);
        set => SetValue(PreviewProperty, value);
    }

    /// <summary>Ao mudar de monitor a janela troca o modo de texto, e com ele a largura das linhas.</summary>
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == TextOptions.TextFormattingModeProperty && Preview is not null)
        {
            Rebuild();
        }
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        // Com Ctrl o RichTextBox mudaria o zoom só desta caixa, sem caminho visível de volta.
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
        }

        base.OnPreviewMouseWheel(e);
    }

    private void Rebuild()
    {
        var paragraph = new Paragraph { Margin = new Thickness(0), LineHeight = FontSize * 1.55 };
        var longestLine = "";
        if (Preview is { } preview)
        {
            var text = preview.Result.PreviewText;
            AddRuns(paragraph, preview, text);
            longestLine = text.Split('\n').MaxBy(l => l.Length) ?? "";
        }

        // SQL dentro de uma linha Python fica longo por natureza. Quebrar só na tela evita rolagem lateral
        // e não muda o texto copiado. Nas demais saídas a indentação importa, então não há quebra.
        var wraps = Preview?.Output == Output.PythonSql;
        Document = new FlowDocument(paragraph)
        {
            PagePadding = new Thickness(0),
            PageWidth = wraps ? double.NaN : Math.Max(200, Measure(longestLine) + 24),
            TextAlignment = TextAlignment.Left,
        };
    }

    /// <summary>Largura real da linha mais longa. Uma estimativa quebraria linhas ou mostraria rolagem à toa.</summary>
    private double Measure(string line) => new FormattedText(
        line, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyle, FontWeights.Bold, FontStretch),
        FontSize, Brushes.Black, null, TextOptions.GetTextFormattingMode(this), VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;

    private static void AddRuns(Paragraph paragraph, CodePreview preview, string text)
    {
        var tokens = text.Length <= MaxHighlighted
            ? CodeHighlighter.Tokenize(text, preview.Output)
            : [new CodeToken(0, text.Length, CodeTokenKind.Text)];

        // Cruza as duas divisões do mesmo texto: sintaxe e origem do trecho.
        var tokenIndex = 0;
        var position = 0;
        foreach (var span in preview.Result.Spans)
        {
            var spanEnd = position + span.Text.Length;
            while (position < spanEnd)
            {
                while (tokens[tokenIndex].Start + tokens[tokenIndex].Length <= position)
                {
                    tokenIndex++;
                }

                var end = Math.Min(spanEnd, tokens[tokenIndex].Start + tokens[tokenIndex].Length);
                AddRun(paragraph, text[position..end], tokens[tokenIndex].Kind, span.Kind);
                position = end;
            }
        }
    }

    private static void AddRun(Paragraph paragraph, string text, CodeTokenKind syntax, SpanKind origin)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                paragraph.Inlines.Add(new LineBreak());
            }

            if (lines[i].Length == 0)
            {
                continue;
            }

            var run = new Run(lines[i]);
            var (foreground, background) = origin switch
            {
                SpanKind.Missing => ("WarningBrush", "WarningSoftBrush"),
                SpanKind.Invalid => ("DangerBrush", "DangerSoftBrush"),
                SpanKind.Value => (SyntaxBrushes.GetValueOrDefault(syntax), "AccentSoftBrush"),
                _ => (SyntaxBrushes.GetValueOrDefault(syntax), null),
            };
            if (foreground is not null)
            {
                run.SetResourceReference(TextElement.ForegroundProperty, foreground);
            }

            if (background is not null)
            {
                run.SetResourceReference(TextElement.BackgroundProperty, background);
            }

            paragraph.Inlines.Add(run);
        }
    }

    /// <summary>Um trecho selecionado vai para a área de transferência sem cores nem formatação.</summary>
    private void OnCopying(object sender, DataObjectCopyingEventArgs e)
    {
        e.CancelCommand();
        if (!e.IsDragDrop && Selection.Text is { Length: > 0 } text)
        {
            var window = Window.GetWindow(this);
            var owner = window is null ? nint.Zero : new System.Windows.Interop.WindowInteropHelper(window).Handle;
            _ = new ClipboardWriter(owner).SetTextAsync(text);
        }
    }
}
