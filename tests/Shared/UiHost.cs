using System.Windows;
using System.Windows.Threading;
using CodeCookbook.Windows;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Storage;

namespace CodeCookbook.Testing;

/// <summary>
/// Hospeda as janelas reais em uma thread própria, com os recursos visuais do aplicativo. Usa uma
/// <see cref="Application"/> vazia de propósito: a do produto registraria o atalho, criaria o ícone da
/// bandeja e abriria a paleta na tela de quem está testando.
/// </summary>
internal static class UiHost
{
    private static readonly string[] Dictionaries = ["Icons", "Controls"];

    private static readonly Lazy<Dispatcher> Ui = new(Start);

    public static void Invoke(Action action) => Ui.Value.Invoke(action);

    public static T Invoke<T>(Func<T> function) => Ui.Value.Invoke(function);

    public static Task InvokeAsync(Func<Task> action) => Ui.Value.InvokeAsync(action).Task.Unwrap();

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (var name in Dictionaries)
                {
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri($"pack://application:,,,/CodeCookbook;component/Themes/{name}.xaml"),
                    });
                }

                ThemeManager.Apply(ThemeChoice.Dark);
                ComCleanup.MoveToIdle();
                ready.SetResult(Dispatcher.CurrentDispatcher);
            }
            catch (Exception ex)
            {
                ready.SetException(ex);
                return;
            }

            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Interface",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    }
}
