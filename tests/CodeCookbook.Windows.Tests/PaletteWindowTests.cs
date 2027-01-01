using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Testing;
using CodeCookbook.Windows.Controls;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Palette;

namespace CodeCookbook.Windows.Tests;

/// <summary>A janela de verdade, sem aparecer na tela: o que ela desenha e em que ordem.</summary>
public sealed class PaletteWindowTests : IDisposable
{
    private readonly TemporaryApp app = new();

    public void Dispose() => app.Dispose();

    [Fact]
    public void Biblioteca_grande_so_desenha_as_linhas_visiveis()
    {
        for (var i = 0; i < 300; i++)
        {
            app.WriteData($"recipes/{i}.json", RecipeWriter.Write(TemporaryApp.Personal($"pessoal.carga{i}", $"Conferir carga {i}")));
        }

        Run((session, window) =>
        {
            session.Search("conferir carga");
            Settle(window);
            Assert.Equal(300, session.Palette.Results.Count);
            Assert.InRange(Drawn(window), 5, 15);

            session.Palette.MoveSelection(250);
            Settle(window);
            Assert.Same(session.Palette.Results[250], session.Palette.Selected);
            Assert.NotNull(window.ResultList.ItemContainerGenerator.ContainerFromIndex(250));
            Assert.InRange(Drawn(window), 5, 15);
        });
    }

    [Fact]
    public void Detalhe_e_desenhado_depois_da_lista_e_Enter_nao_espera_por_ele() => Run((session, window) =>
    {
        var palette = session.Palette;
        session.Search("duplicadas");
        Settle(window);
        var previous = palette.ShownDetail;
        Assert.Same(palette.Detail, previous);

        session.Search("ultimo por chave");
        Assert.NotSame(previous, palette.Detail);
        Assert.Same(previous, palette.ShownDetail);

        _ = palette.UseSelectionAsync();
        Assert.Same(palette.Detail, palette.ShownDetail);
        Assert.Same(palette.Detail!.Fields.First(), (FocusManager.GetFocusedElement(window) as TextBox)?.DataContext);

        session.Search("qwertyuiop");
        Assert.Null(palette.Detail);
        Assert.Null(palette.ShownDetail);
    });

    /// <summary>O espaço que sobra em uma tela de 1366 × 768 com escala de 125%, 150% e 200%.</summary>
    [Theory]
    [InlineData(980, 550)]
    [InlineData(894, 456)]
    [InlineData(667, 338)]
    public void Em_tela_baixa_todo_campo_e_o_codigo_continuam_visiveis(double width, double height) => Run((session, window) =>
    {
        var palette = session.Palette;
        (window.Width, window.Height) = (width, height);
        palette.BrowseCatalog.Execute(null);
        Settle(window);

        var recipes = 0;
        foreach (var item in palette.Results.ToList())
        {
            palette.Selected = item;
            Settle(window);
            if (palette.Detail!.RequiredFields.Count == 0)
            {
                continue;
            }

            _ = palette.UseSelectionAsync();
            Settle(window);
            var boxes = Descendants<TextBox>(window.FieldScroller).Where(b => palette.Detail.RequiredFields.Contains(b.DataContext)).ToList();
            Assert.Equal(palette.Detail.RequiredFields, boxes.Select(b => b.DataContext));
            foreach (var box in boxes)
            {
                box.BringIntoView();
                Settle(window);
                Assert.True(Bounds(window.FieldScroller, window).Contains(Bounds(box, window)), $"{item.Title}: {((FieldViewModel)box.DataContext).Label} fora da tela");
            }

            Assert.True(Bounds(window.DetailPane, window).Contains(Bounds(window.PreviewPane, window)), $"{item.Title}: código cortado");
            Assert.True(window.Preview.ActualHeight >= 50, $"{item.Title}: {window.Preview.ActualHeight:0} de altura para o código");
            Assert.True(Fits(window.PrimaryAction), $"{item.Title}: botão principal cortado");
            Assert.True(window.ListPane.IsVisible || Fits(window.BackButton), $"{item.Title}: sem botão para voltar à lista");
            Assert.Equal(item.Recipe.Effect == Effect.Write || height >= 400, window.BadgeRow.IsVisible);

            // Um campo opcional também precisa poder ser alcançado.
            palette.Detail.ShowOptional = true;
            Settle(window);
            foreach (var box in Descendants<TextBox>(window.FieldScroller).Where(b => b.DataContext is FieldViewModel))
            {
                box.BringIntoView();
                Settle(window);
                Assert.True(Bounds(window.FieldScroller, window).Contains(Bounds(box, window)), $"{item.Title}: {((FieldViewModel)box.DataContext).Label} fora da tela");
            }

            palette.Back();
            Settle(window);
            recipes++;
        }

        Assert.Equal(session.Library.Index.Recipes.Count(r => r.Parameters.Any(p => p.Required)), recipes);

        bool Fits(FrameworkElement element) => element.IsVisible && Bounds(window.Root, window).Contains(Bounds(element, window));
    });

    [Theory]
    [InlineData(1120, 720)]
    [InlineData(667, 338)]
    public void Revisao_da_escrita_pode_ser_lida_ate_o_fim_sem_mouse(double width, double height) => Run((session, window) =>
    {
        (window.Width, window.Height) = (width, height);
        session.Search("upsert");
        session.Choose(Output.SparkSql);
        foreach (var (id, text) in new[] { ("origem", "stg.pedidos"), ("destino", "curado.pedidos"), ("chaves", "id"), ("atualizar", "a, b, c, d, e, f, g, h") })
        {
            session.Fill(id, text);
        }

        _ = session.Palette.RunPrimaryAsync();
        Settle(window);
        Assert.True(session.Palette.IsReviewing);
        Assert.False(window.SearchBox.IsTabStop);
        Assert.Same(window.PrimaryAction, FocusManager.GetFocusedElement(window));
        Assert.True(Bounds(window.Root, window).Contains(Bounds(window.PrimaryAction, window)), "botão cortado");

        // O texto inteiro cabe na própria caixa, então só a revisão rola. Page Down chega ao fim.
        var writing = Descendants<CodeView>(window.ReviewScroller).First(v => v.Text.StartsWith("MERGE INTO", StringComparison.Ordinal));
        Assert.True(writing.ExtentHeight <= writing.ViewportHeight + 1, $"{writing.ExtentHeight:0} de código em {writing.ViewportHeight:0}");
        Assert.True(writing.ExtentWidth <= writing.ViewportWidth + 1, $"{writing.ExtentWidth:0} de largura em {writing.ViewportWidth:0}");
        for (var page = 0; page < 40; page++)
        {
            Press(window, Key.PageDown);
        }

        Settle(window);
        Assert.Equal(window.ReviewScroller.ScrollableHeight, window.ReviewScroller.VerticalOffset, 1.0);
        session.Palette.Back();
        Assert.True(window.SearchBox.IsTabStop);
    });

    [Fact]
    public void Clique_escolhe_a_linha_e_dois_cliques_usam_a_linha_clicada() => Run((session, window) =>
    {
        session.Palette.BrowseCatalog.Execute(null);
        Settle(window);
        var target = session.Palette.Results.Single(r => r.Recipe.Id == "spark.version");
        Assert.NotSame(target, session.Palette.Selected);
        window.ResultList.ScrollIntoView(target);
        Settle(window);

        var row = (ListBoxItem)window.ResultList.ItemContainerGenerator.ContainerFromItem(target);
        row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
        Assert.Same(target, session.Palette.Selected);
        Assert.Same(window.SearchBox, FocusManager.GetFocusedElement(window));
        Assert.Empty(session.Clipboard.Texts);

        row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });
        Assert.Equal("spark.version", Assert.Single(session.Clipboard.Texts));
    });

    [Fact]
    public void Segurar_Enter_nao_atravessa_os_campos_nem_a_revisao() => Run((session, window) =>
    {
        session.Search("upsert");
        foreach (var (id, text) in new[] { ("origem", "stg.pedidos"), ("destino", "curado.pedidos"), ("chaves", "id"), ("atualizar", "status") })
        {
            session.Fill(id, text);
        }

        _ = session.Palette.RunPrimaryAsync();
        Settle(window);
        Assert.True(session.Palette.IsReviewing);
        Assert.True(Press(window, Key.Return, isRepeat: true));
        Assert.Empty(session.Clipboard.Texts);
    });

    [Fact]
    public void Faixa_de_aviso_nao_esconde_o_codigo_em_tela_baixa() => Run((session, window) =>
    {
        (window.Width, window.Height) = (894, 560);
        session.Search("duplicadas");
        session.Palette.Notice = new(
            "Ctrl + Alt + Espaço já está em uso por outro programa. Escolha outra combinação nas preferências. Enquanto isso, abra pelo ícone da bandeja.",
            "Escolher atalho");
        _ = session.Palette.UseSelectionAsync();
        Settle(window);
        Assert.True(window.NoticeArea.ActualHeight > 40, $"{window.NoticeArea.ActualHeight:0}");
        Assert.True(window.Preview.ActualHeight >= 50, $"{window.Preview.ActualHeight:0} de altura para o código, com {window.NoticeArea.ActualHeight:0} de aviso");
        Assert.True(Bounds(window.DetailPane, window).Contains(Bounds(window.PreviewPane, window)));
    });

    [Fact]
    public void Fechar_o_aviso_devolve_o_teclado_ao_campo_ou_a_revisao() => Run((session, window) =>
    {
        session.Search("merge");
        _ = session.Palette.UseSelectionAsync();
        Settle(window);
        var box = Descendants<TextBox>(window.FieldScroller).ElementAt(1);
        box.Focus();
        Dismiss();
        Assert.Same(box, FocusManager.GetFocusedElement(window));

        foreach (var (id, value) in new[] { ("origem", "stg.pedidos"), ("destino", "curado.pedidos"), ("chaves", "loja_id"), ("atualizar", "status") })
        {
            session.Fill(id, value);
        }

        session.Palette.Primary.Execute(null);
        Settle(window);
        Assert.True(session.Palette.IsReviewing);
        Dismiss();
        Assert.True(session.Palette.IsReviewing);
        Assert.Same(window.PrimaryAction, FocusManager.GetFocusedElement(window));

        void Dismiss()
        {
            session.Palette.Notice = new("Aviso", "Detalhe");
            Settle(window);
            var close = Descendants<Button>(window.NoticeArea).Single(b => ReferenceEquals(b.Command, session.Palette.DismissNotice));
            close.Focus();
            Assert.Same(close, FocusManager.GetFocusedElement(window));
            close.Command.Execute(null);
            Settle(window);
            Assert.Null(session.Palette.Notice);
        }
    });

    [Fact]
    public void Codigo_maior_que_a_area_e_rolado_pelo_teclado_e_o_rodape_explica() => Run((session, window) =>
    {
        (window.Width, window.Height) = (894, 456);
        session.Search("colunas nulos");
        session.Choose(Output.TSql);
        session.Fill("tabela", "dbo.pedidos");
        session.Fill("colunas", "a, b, c, d, e, f, g, h, i, j, k, l");
        window.Preview.Focus();
        Settle(window);
        Assert.True(session.Palette.IsCodeCut);
        Assert.Contains(session.Palette.Hints, h => h.Label == "Rolar o código");
        Assert.Equal(0, window.Preview.VerticalOffset);
        Press(window, Key.PageDown);
        Settle(window);
        Assert.True(window.Preview.VerticalOffset > 0);
    });

    /// <summary>Passa pelo mesmo tratamento de uma tecla de verdade. Verdadeiro quando a janela a consumiu.</summary>
    private static bool Press(PaletteWindow window, Key key, bool isRepeat = false)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(args, [isRepeat]);
        window.RaiseEvent(args);
        return args.Handled;
    }

    private static Rect Bounds(FrameworkElement element, Visual within) =>
        element.TransformToAncestor(within).TransformBounds(new Rect(element.RenderSize));

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
            .Select(i => VisualTreeHelper.GetChild(root, i))
            .SelectMany(c => Descendants<T>(c).Prepend(c as T))
            .OfType<T>();

    private void Run(Action<Session, PaletteWindow> test) => UiHost.Invoke(() =>
    {
        var session = app.Open();
        var window = new PaletteWindow(session.Palette) { ShowActivated = false };
        WindowPlacement.Cloak(new WindowInteropHelper(window).EnsureHandle(), true);
        window.Show();
        try
        {
            Settle(window);
            test(session, window);
        }
        finally
        {
            window.Hide();
        }
    });

    private static int Drawn(PaletteWindow window) =>
        Enumerable.Range(0, window.ResultList.Items.Count).Count(i => window.ResultList.ItemContainerGenerator.ContainerFromIndex(i) is not null);

    private static void Settle(DispatcherObject window) => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
}
