using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Testing;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Editor;
using CodeCookbook.Windows.Palette;

namespace CodeCookbook.Windows.Tests;

/// <summary>A janela do editor, sem aparecer na tela: para onde o foco vai e o que cada tecla pode fazer.</summary>
public sealed class EditorWindowTests : IDisposable
{
    private readonly TemporaryApp app = new();

    public void Dispose() => app.Dispose();

    [Fact]
    public void Excluir_comeca_em_Voltar_e_segurar_Enter_nao_confirma() => Run((session, model, window) =>
    {
        model.DeleteCommand.Execute(null);
        Settle(window);
        Assert.True(model.Question!.IsDestructive);
        Assert.Same(window.QuestionDismiss, FocusManager.GetFocusedElement(window));
        Assert.True(Press(window, Key.Return, isRepeat: true));
        Assert.NotNull(model.Question);
        Assert.NotNull(session.Library.Find("pessoal.teste"));
    });

    [Fact]
    public void Desistir_de_fechar_devolve_o_foco_ao_codigo() => Run((_, model, window) =>
    {
        window.CodeBox.Focus();
        model.Code = "y = 2";
        window.Close();
        Settle(window);
        Assert.False(model.Question!.IsDestructive);
        Assert.Same(window.QuestionConfirm, FocusManager.GetFocusedElement(window));

        Press(window, Key.Escape);
        Settle(window);
        Assert.Null(model.Question);
        Assert.Same(window.CodeBox, FocusManager.GetFocusedElement(window));
        Assert.Equal("y = 2", model.Code);
    });

    [Fact]
    public void Fechar_com_a_janela_minimizada_traz_a_pergunta_para_a_tela() => Run((_, model, window) =>
    {
        model.Code = "y = 2";
        window.WindowState = WindowState.Minimized;
        window.Close();
        Settle(window);
        Assert.NotNull(model.Question);
        Assert.Equal(WindowState.Normal, window.WindowState);
    });

    private void Run(Action<Session, EditorViewModel, EditorWindow> test) => UiHost.Invoke(() =>
    {
        var session = app.Open();
        var recipe = TemporaryApp.Personal("pessoal.teste", "Teste");
        Assert.True(session.Library.Save(recipe).Saved);
        var model = new EditorViewModel(session.Library, new(EditorIntent.Edit, recipe), Output.PySpark);
        var window = new EditorWindow(model) { ShowActivated = false, ShowInTaskbar = false };
        WindowPlacement.Cloak(new WindowInteropHelper(window).EnsureHandle(), true);
        window.Show();
        try
        {
            Settle(window);
            test(session, model, window);
        }
        finally
        {
            window.ForceClose();
        }
    });

    private static bool Press(EditorWindow window, Key key, bool isRepeat = false)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(args, [isRepeat]);
        window.RaiseEvent(args);
        return args.Handled;
    }

    private static void Settle(DispatcherObject window) => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
}
