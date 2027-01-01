using System.Globalization;
using System.Windows;
using System.Windows.Controls;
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
/// pendente aparece como lugar reservado.
/// </summary>
/// <remarks>
/// É uma caixa de texto comum com a letra transparente. Ela cuida de seleção, rolagem, Ctrl + C e leitor de
/// tela, e <see cref="CodeLayer"/> desenha as cores nas posições que ela informa. Um RichTextBox faria os
/// dois papéis, mas o FlowDocument encerra o processo quando a janela muda de escala entre monitores.
/// </remarks>
[TemplatePart(Name = LayerPart, Type = typeof(CodeLayer))]
public sealed class CodeView : TextBox
{
    private const string LayerPart = "PART_Layer";

    public static readonly DependencyProperty PreviewProperty = DependencyProperty.Register(
        nameof(Preview), typeof(CodePreview), typeof(CodeView), new PropertyMetadata(null, static (d, _) => ((CodeView)d).ShowPreview()));

    /// <summary>
    /// Mostra o código inteiro, com quebra de linha e sem rolagem própria. Na revisão de uma escrita, quem usa
    /// só o teclado lê tudo rolando a página.
    /// </summary>
    public static readonly DependencyProperty ShowsEverythingProperty = DependencyProperty.Register(
        nameof(ShowsEverything), typeof(bool), typeof(CodeView), new PropertyMetadata(false, static (d, _) => ((CodeView)d).ShowPreview()));

    /// <summary>A área de transferência estava ocupada. A janela mostra o aviso onde mostra os demais.</summary>
    public static readonly RoutedEvent CopyFailedEvent = EventManager.RegisterRoutedEvent(
        "CopyFailed", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(CodeView));

    public const string CopyFailedMessage = "Outro programa está usando a área de transferência. O trecho não foi copiado.";

    private CodeLayer? layer;

    public CodeView()
    {
        IsReadOnly = true;
        IsUndoEnabled = false;
        AcceptsReturn = true;
        DataObject.AddCopyingHandler(this, OnCopying);
    }

    public CodePreview? Preview
    {
        get => (CodePreview?)GetValue(PreviewProperty);
        set => SetValue(PreviewProperty, value);
    }

    public bool ShowsEverything
    {
        get => (bool)GetValue(ShowsEverythingProperty);
        set => SetValue(ShowsEverythingProperty, value);
    }

    internal IReadOnlyList<CodeSegment> Segments { get; private set; } = [];

    /// <summary>Posição do primeiro caractere de cada linha do texto.</summary>
    internal IReadOnlyList<int> LineStarts { get; private set; } = [0];

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        layer?.Detach();
        layer = GetTemplateChild(LayerPart) as CodeLayer;
        layer?.Attach(this, (ScrollViewer)GetTemplateChild("PART_ContentHost"));
    }

    private void ShowPreview()
    {
        var text = Preview?.Result.PreviewText ?? "";
        Segments = Preview is { } preview ? CodeSegment.Split(preview, text) : [];
        LineStarts = [0, .. Enumerable.Range(0, text.Length).Where(i => text[i] == '\n').Select(i => i + 1)];

        // SQL dentro de uma linha Python fica longo por natureza. Quebrar só na tela evita rolagem lateral
        // e não muda o texto copiado. Nas demais saídas a indentação importa, então não há quebra.
        TextWrapping = ShowsEverything || Preview?.Output == Output.PythonSql ? TextWrapping.Wrap : TextWrapping.NoWrap;
        HorizontalScrollBarVisibility = TextWrapping == TextWrapping.Wrap ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        Text = text;
    }

    /// <summary>Um trecho selecionado usa o mesmo caminho da cópia principal, com quebras de linha do Windows.</summary>
    private void OnCopying(object sender, DataObjectCopyingEventArgs e)
    {
        e.CancelCommand();
        if (!e.IsDragDrop && SelectedText is { Length: > 0 } text)
        {
            var window = Window.GetWindow(this);
            var owner = window is null ? nint.Zero : new System.Windows.Interop.WindowInteropHelper(window).Handle;
            _ = CopyAsync(new ClipboardWriter(owner), text);
        }
    }

    private async Task CopyAsync(ClipboardWriter clipboard, string text)
    {
        if (!await clipboard.SetTextAsync(text))
        {
            RaiseEvent(new RoutedEventArgs(CopyFailedEvent, this));
        }
    }
}

/// <summary>Trecho com uma só aparência: a sintaxe cruzada com a origem do texto.</summary>
internal readonly record struct CodeSegment(int Start, int Length, CodeTokenKind Syntax, SpanKind Origin)
{
    /// <summary>Acima disso o realce custa mais do que ajuda.</summary>
    private const int MaxHighlighted = 30_000;

    public int End => Start + Length;

    public static IReadOnlyList<CodeSegment> Split(CodePreview preview, string text)
    {
        var tokens = text.Length <= MaxHighlighted
            ? CodeHighlighter.Tokenize(text, preview.Output)
            : [new CodeToken(0, text.Length, CodeTokenKind.Text)];
        var segments = new List<CodeSegment>();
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
                segments.Add(new(position, end - position, tokens[tokenIndex].Kind, span.Kind));
                position = end;
            }
        }

        return segments;
    }
}

/// <summary>
/// Desenha o código colorido atrás da caixa de texto. A posição de cada linha vem da própria caixa, então
/// quebra, rolagem e escala são sempre as mesmas da seleção.
/// </summary>
/// <remarks>
/// O desenho acontece depois que o layout termina, e não em OnRender: durante o layout a caixa ainda informa
/// linhas e posições do texto anterior.
/// </remarks>
public sealed class CodeLayer : FrameworkElement
{
    /// <summary>Muda junto com o tema e provoca um novo desenho com as cores novas.</summary>
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register(
        "Ink", typeof(Brush), typeof(CodeLayer), new PropertyMetadata(Brushes.Black, static (d, _) => ((CodeLayer)d).Draw()));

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

    private readonly DrawingVisual drawing = new();
    private CodeView? box;
    private ScrollViewer? host;
    private Situation? drawn;

    public CodeLayer()
    {
        IsHitTestVisible = false;
        AddVisualChild(drawing);
        SetResourceReference(InkProperty, "TextBrush");
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) => drawing;

    internal void Attach(CodeView owner, ScrollViewer contentHost)
    {
        (box, host, drawn) = (owner, contentHost, null);
        owner.LayoutUpdated += OnLayoutUpdated;
    }

    internal void Detach()
    {
        if (box is not null)
        {
            box.LayoutUpdated -= OnLayoutUpdated;
        }

        (box, host) = (null, null);
    }

    /// <summary>Texto, rolagem, tamanho, escala e tema chegam por caminhos diferentes. Todos passam por um layout.</summary>
    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (box is { IsVisible: true } && drawn != Current())
        {
            Draw();
        }
    }

    private Situation? Current() => box is null || host is null
        ? null
        : new(
            box.Segments, host.HorizontalOffset, host.VerticalOffset, host.ViewportWidth, host.ViewportHeight, host.ExtentHeight,
            box.FontSize, TextOptions.GetTextFormattingMode(this), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void Draw()
    {
        if (box is not { IsVisible: true } || Current() is not { } now)
        {
            return;
        }

        using var context = drawing.RenderOpen();

        // A área visível exclui as barras de rolagem, que não têm fundo próprio. A folga à direita é para a
        // última letra de uma linha quebrada, que pode passar uma fração de pixel da largura medida pela caixa.
        context.PushClip(new RectangleGeometry(new Rect(0, 0, now.Width + (box.TextWrapping == TextWrapping.Wrap ? 3 : 0), now.Height)));
        var typeface = new Typeface(box.FontFamily, box.FontStyle, box.FontWeight, box.FontStretch);
        var isComplete = true;
        foreach (var (start, end, place) in VisibleLines(now.Height))
        {
            if (place.IsEmpty)
            {
                isComplete = false;
                break;
            }

            DrawLine(context, now, typeface, start, end, place);
        }

        context.Pop();

        // Sem todas as posições, o próximo layout tenta de novo.
        drawn = isComplete ? now : null;
    }

    /// <summary>
    /// Linhas como aparecem na tela, já com as quebras automáticas. Usa só a posição dos caracteres: os
    /// métodos de linha do TextBox supõem a altura padrão da fonte e erram com um entrelinhamento próprio.
    /// </summary>
    private IEnumerable<(int Start, int End, Rect Place)> VisibleLines(double height)
    {
        var (text, starts) = (box!.Text, box.LineStarts);
        for (var line = FirstVisibleLine(starts); line < starts.Count; line++)
        {
            var start = starts[line];
            var end = line + 1 < starts.Count ? starts[line + 1] - 1 : text.Length;
            do
            {
                var place = box.GetRectFromCharacterIndex(start);
                if (!place.IsEmpty && place.Top >= height)
                {
                    yield break;
                }

                // Uma linha vazia não tem onde quebrar. Procurar o fim dela leria além do texto.
                var stop = box.TextWrapping == TextWrapping.NoWrap || place.IsEmpty || start >= end ? end : EndOfRow(start, end, place.Top);
                yield return (start, stop, place);
                start = stop;
            }
            while (start < end);
        }
    }

    /// <summary>A última linha que começa no topo ou acima dele. As posições crescem, então a busca é binária.</summary>
    private int FirstVisibleLine(IReadOnlyList<int> starts)
    {
        var (low, high) = (0, starts.Count - 1);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (box!.GetRectFromCharacterIndex(starts[middle]) is { IsEmpty: false, Top: <= 0 })
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>Posição seguinte ao último caractere que ficou na mesma altura do primeiro.</summary>
    private int EndOfRow(int start, int end, double top)
    {
        var (low, high) = (start, end - 1);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (box!.GetRectFromCharacterIndex(middle).Top <= top + 1)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return Math.Max(start, low) + 1;
    }

    private void DrawLine(DrawingContext context, Situation now, Typeface typeface, int start, int end, Rect place)
    {
        if (end <= start)
        {
            return;
        }

        var text = box!.Text[start..end];
        var line = new FormattedText(
            text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, now.FontSize,
            (Brush)GetValue(InkProperty), null, now.Mode, now.PixelsPerDip);
        var origin = new Point(place.Left, place.Top + ((place.Height - line.Height) / 2));
        for (var i = FirstSegment(now.Segments, start); i < now.Segments.Count && now.Segments[i].Start < end; i++)
        {
            var part = now.Segments[i];
            var from = Math.Max(0, part.Start - start);
            var length = Math.Min(text.Length, part.End - start) - from;

            var (ink, background) = part.Origin switch
            {
                SpanKind.Missing => ("WarningBrush", "WarningSoftBrush"),
                SpanKind.Invalid => ("DangerBrush", "DangerSoftBrush"),
                SpanKind.Value => (SyntaxBrushes.GetValueOrDefault(part.Syntax), "AccentSoftBrush"),
                _ => (SyntaxBrushes.GetValueOrDefault(part.Syntax), null),
            };
            if (ink is not null && TryFindResource(ink) is Brush inkBrush)
            {
                line.SetForegroundBrush(inkBrush, from, length);
            }

            if (background is not null && TryFindResource(background) is Brush fill)
            {
                context.DrawGeometry(fill, null, line.BuildHighlightGeometry(origin, from, length));
            }
        }

        context.DrawText(line, origin);
    }

    /// <summary>O trecho que contém a posição. Os trechos são contíguos e cobrem o texto inteiro.</summary>
    private static int FirstSegment(IReadOnlyList<CodeSegment> segments, int position)
    {
        var (low, high) = (0, segments.Count - 1);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (segments[middle].End <= position)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>Tudo o que muda a posição ou a aparência do texto. Igual ao último desenho, não há o que refazer.</summary>
    private sealed record Situation(
        IReadOnlyList<CodeSegment> Segments,
        double Left,
        double Top,
        double Width,
        double Height,
        double Extent,
        double FontSize,
        TextFormattingMode Mode,
        double PixelsPerDip);
}
