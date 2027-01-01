using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Testing;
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
