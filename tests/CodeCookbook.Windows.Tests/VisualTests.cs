using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using CodeCookbook.Core.Highlighting;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;
using CodeCookbook.Testing;
using CodeCookbook.Windows.Controls;

namespace CodeCookbook.Windows.Tests;

/// <summary>Contraste dos temas e prévia: o que se vê precisa ser o texto inteiro, na posição certa.</summary>
public sealed class VisualTests
{
    private static readonly string[] Surfaces = ["WindowBrush", "PanelBrush", "RaisedBrush"];

    /// <summary>Texto sobre fundo, com 4,5:1 das WCAG 2.2 no nível AA.</summary>
    public static TheoryData<string, string> TextPairs()
    {
        var data = new TheoryData<string, string>();
        foreach (var surface in Surfaces)
        {
            foreach (var text in new[] { "TextBrush", "MutedBrush", "FaintBrush", "AccentBrush", "DangerBrush" })
            {
                data.Add(text, surface);
            }
        }

        foreach (var text in new[] { "TextBrush", "MutedBrush" })
        {
            data.Add(text, "HoverBrush");
            data.Add(text, "AccentSoftBrush");
        }

        foreach (var syntax in new[] { "TextBrush", "SyntaxKeywordBrush", "SyntaxFunctionBrush", "SyntaxStringBrush", "SyntaxNumberBrush", "SyntaxCommentBrush", "SyntaxIdentifierBrush", "SyntaxEscapeBrush" })
        {
            data.Add(syntax, "CodeBrush");
        }

        foreach (var value in new[] { "FaintBrush", "SyntaxKeywordBrush", "SyntaxStringBrush", "SyntaxNumberBrush", "SyntaxIdentifierBrush", "SyntaxCommentBrush", "SyntaxEscapeBrush" })
        {
            data.Add(value, "AccentSoftBrush");
        }

        data.Add("AccentBrush", "AccentSoftBrush");
        data.Add("OnAccentBrush", "AccentBrush");
        data.Add("OnAccentBrush", "AccentHoverBrush");
        data.Add("OnWarningBrush", "WarningBrush");
        data.Add("OnWarningBrush", "WarningHoverBrush");
        data.Add("WarningBrush", "WarningSoftBrush");
        data.Add("TextBrush", "WarningSoftBrush");
        data.Add("MutedBrush", "WarningSoftBrush");
        data.Add("DangerBrush", "DangerSoftBrush");
        return data;
    }

    [Theory]
    [MemberData(nameof(TextPairs))]
    public void Texto_tem_contraste_de_pelo_menos_4_5_nos_dois_temas(string text, string background)
    {
        foreach (var theme in new[] { "Dark", "Light" })
        {
            var ratio = Contrast(theme, text, background);
            Assert.True(ratio >= 4.5, $"{theme}: {text} sobre {background} tem {ratio:F2}:1");
        }
    }

    [Theory]
    [InlineData("StrongBrush", "WindowBrush")]
    [InlineData("StrongBrush", "PanelBrush")]
    [InlineData("StrongBrush", "RaisedBrush")]
    [InlineData("AccentBrush", "WindowBrush")]
    [InlineData("AccentBrush", "PanelBrush")]
    [InlineData("DangerBrush", "RaisedBrush")]
    public void Contorno_de_campo_e_foco_tem_contraste_de_pelo_menos_3(string line, string background)
    {
        foreach (var theme in new[] { "Dark", "Light" })
        {
            var ratio = Contrast(theme, line, background);
            Assert.True(ratio >= 3, $"{theme}: {line} sobre {background} tem {ratio:F2}:1");
        }
    }

    [Fact]
    public void Os_tres_temas_definem_as_mesmas_cores()
    {
        var expected = Keys("Dark");
        Assert.Equal(expected, Keys("Light"));
        Assert.Equal(expected, Keys("HighContrast"));

        static string[] Keys(string theme) => [.. Load(theme).Keys.Order(StringComparer.Ordinal)];
    }

    /// <summary>Nos temas de contraste do Windows, o fundo da linha escolhida é igual ao das outras.</summary>
    [Fact]
    public void Alto_contraste_marca_a_linha_escolhida_com_uma_borda()
    {
        var colors = Load("HighContrast");
        Assert.Contains("HighlightColor", colors["SelectedEdgeBrush"], StringComparison.Ordinal);
        Assert.DoesNotContain("HighlightColor", colors["WindowBrush"], StringComparison.Ordinal);
    }

    /// <summary>A linha vazia no fim já derrubou o desenho da prévia com quebra automática.</summary>
    [Theory]
    [InlineData("x = 1\n")]
    [InlineData("x = 1\n\n\n")]
    [InlineData("\n")]
    [InlineData("")]
    public void Codigo_que_termina_em_linha_vazia_e_desenhado(string code)
    {
        foreach (var output in new[] { Output.PythonSql, Output.PySpark, Output.Text })
        {
            var variant = new RecipeVariant { Output = output, Targets = [Target.Generic], Body = Template.Literal(code) };
            var recipe = new Recipe { Id = "pessoal.fim", Title = "Fim", Origin = RecipeOrigin.Personal, Variants = [variant] };
            var result = RecipeRenderer.Render(recipe, variant, Target.Generic);
            UiHost.Invoke(() =>
            {
                var view = new CodeView { Width = 300, Height = 120, Preview = new(result, output) };
                using var window = Show(view, 300, 120);
                var image = Photograph(window, 300, 120);
                Assert.Equal(code, view.Text);
                Assert.True(code.Length < 3 || HasInk(image, Rect.Union(Place(view, 0), Place(view, 4))), $"{output}: sem texto");
            });
        }
    }

    [Fact]
    public void Trechos_da_previa_cobrem_o_texto_com_sintaxe_e_origem()
    {
        var (recipe, values) = Duplicates("bronze..pedidos", "");
        foreach (var variant in recipe.Variants)
        {
            var result = RecipeRenderer.Render(recipe, variant, variant.Targets[0], values);
            var segments = CodeSegment.Split(new(result, variant.Output), result.PreviewText);
            Assert.Equal(0, segments[0].Start);
            Assert.Equal(result.PreviewText.Length, segments[^1].End);
            Assert.All(segments.Zip(segments.Skip(1)), p => Assert.Equal(p.First.End, p.Second.Start));
            Assert.Contains(segments, s => s.Origin == SpanKind.Invalid);
            Assert.Contains(segments, s => s.Origin == SpanKind.Missing);
            Assert.Contains(segments, s => s is { Origin: SpanKind.Code, Syntax: CodeTokenKind.Keyword });
        }
    }

    [Theory]
    [InlineData(Output.PySpark, 1.0)]
    [InlineData(Output.PySpark, 1.25)]
    [InlineData(Output.PySpark, 2.0)]
    [InlineData(Output.PythonSql, 1.0)]
    [InlineData(Output.PythonSql, 1.5)]
    [InlineData(Output.TSql, 1.0)]
    public void Toda_linha_da_previa_e_desenhada_na_tela(Output output, double scale)
    {
        var (recipe, values) = Duplicates("bronze.pedidos", "loja_id, pedido_id");
        var variant = recipe.Variants.Single(v => v.Output == output);
        var result = RecipeRenderer.Render(recipe, variant, variant.Targets[0], values);

        UiHost.Invoke(() =>
        {
            var view = new CodeView { Width = 560, Height = 300, Preview = new(result, output), LayoutTransform = new ScaleTransform(scale, scale) };
            using var window = Show(view, (int)(560 * scale), (int)(300 * scale));
            Assert.Equal(result.PreviewText, view.Text);
            Assert.Equal(output == Output.PythonSql ? TextWrapping.Wrap : TextWrapping.NoWrap, view.TextWrapping);

            // Cada linha visual com texto precisa ter tinta na altura em que a caixa diz que ela está.
            var image = Photograph(window, (int)(560 * scale), (int)(300 * scale));
            var rows = Enumerable.Range(0, view.Text.Length)
                .Where(i => !char.IsWhiteSpace(view.Text[i]))
                .Select(i => Place(view, i))
                .GroupBy(r => Math.Round(r.Top))
                .ToList();
            Assert.True(rows.Count >= (output == Output.PythonSql ? 3 : 4), $"{rows.Count} linhas");
            foreach (var row in rows)
            {
                var place = view.TransformToAncestor(window.RootVisual).TransformBounds(row.Aggregate(Rect.Union));
                Assert.True(HasInk(image, place), $"A linha em {row.Key} não foi desenhada.");
            }
        });
    }

    [Fact]
    public void Previa_longa_desenha_o_fim_depois_de_rolar()
    {
        var code = string.Join('\n', Enumerable.Range(1, 400).Select(i => $"valor_{i} = {i}"));
        var recipe = new Recipe
        {
            Id = "pessoal.longa",
            Title = "Longa",
            Origin = RecipeOrigin.Personal,
            Variants = [new() { Output = Output.PySpark, Targets = [Target.Generic], Body = Template.Literal(code) }],
        };
        var result = RecipeRenderer.Render(recipe, recipe.Variants[0], Target.Generic);
        UiHost.Invoke(() =>
        {
            var view = new CodeView { Width = 400, Height = 200, Preview = new(result, Output.PySpark) };
            using var window = Show(view, 400, 200);
            view.ScrollToEnd();
            view.UpdateLayout();
            var image = Photograph(window, 400, 200);
            var last = Place(view, code.Length - 1);
            Assert.InRange(last.Top, 0, 200);
            Assert.True(HasInk(image, last), "A última linha não foi desenhada.");
        });
    }

    /// <summary>Uma superfície do Windows que nunca aparece na tela de quem testa.</summary>
    private static HwndSource Show(FrameworkElement view, int width, int height)
    {
        (view.HorizontalAlignment, view.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);

        // WS_POPUP, sem moldura: a área desenhada é o tamanho pedido inteiro.
        var window = new HwndSource(new HwndSourceParameters("teste", width, height) { WindowStyle = unchecked((int)0x80000000) })
        {
            RootVisual = new Border { Background = Brushes.Black, Child = view },
        };
        view.UpdateLayout();
        return window;
    }

    private static RenderTargetBitmap Photograph(HwndSource window, int width, int height)
    {
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        image.Render(window.RootVisual);
        return image;
    }

    /// <summary>Da borda esquerda à direita. Sozinha, a posição de um caractere tem largura zero.</summary>
    private static Rect Place(TextBox box, int index) =>
        Rect.Union(box.GetRectFromCharacterIndex(index), box.GetRectFromCharacterIndex(index, trailingEdge: true));

    private static bool HasInk(BitmapSource image, Rect place)
    {
        place.Intersect(new Rect(0, 0, image.PixelWidth, image.PixelHeight));
        var (left, top) = ((int)place.Left, (int)place.Top);
        var area = new Int32Rect(
            left, top, Math.Min((int)Math.Ceiling(place.Right), image.PixelWidth) - left, Math.Min((int)Math.Ceiling(place.Bottom), image.PixelHeight) - top);
        var pixels = new byte[area.Width * area.Height * 4];
        image.CopyPixels(area, pixels, area.Width * 4, 0);

        // O fundo é escuro no tema usado pelos testes. Letra é qualquer pixel bem mais claro.
        return Enumerable.Range(0, pixels.Length / 4).Count(i => pixels[(i * 4) + 1] > 120) >= 8;
    }

    private static (Recipe Recipe, Dictionary<string, string> Values) Duplicates(string table, string keys)
    {
        var path = Path.Combine(TemporaryApp.RepositoryRoot, "catalog", "quality.duplicates.json");
        return (RecipeReader.Read(File.ReadAllText(path), RecipeOrigin.Factory).Recipe!, new() { ["tabela"] = table, ["chaves"] = keys });
    }

    private static double Contrast(string theme, string a, string b)
    {
        var colors = Load(theme);
        var (light, dark) = (Luminance(colors[a]), Luminance(colors[b]));
        return (Math.Max(light, dark) + 0.05) / (Math.Min(light, dark) + 0.05);
    }

    private static double Luminance(string hex)
    {
        static double Channel(string part)
        {
            var value = Convert.ToInt32(part, 16) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(hex[1..3])) + (0.7152 * Channel(hex[3..5])) + (0.0722 * Channel(hex[5..7]));
    }

    /// <summary>Lê o XAML do repositório como texto, sem depender do tema carregado.</summary>
    private static Dictionary<string, string> Load(string theme)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var file = Path.Combine(TemporaryApp.RepositoryRoot, "src", "CodeCookbook.Windows", "Themes", $"{theme}.xaml");
        return XDocument.Load(file).Root!.Elements().ToDictionary(e => e.Attribute(x + "Key")!.Value, e => e.Attribute("Color")!.Value);
    }
}
