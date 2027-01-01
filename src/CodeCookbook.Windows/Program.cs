using System.Windows;
using CodeCookbook.Windows.Desktop;

namespace CodeCookbook.Windows;

/// <summary>Entrada do aplicativo. Decide se esta execução fica ou se só pede à existente que abra.</summary>
public static class Program
{
    private const int TakeoverAttempts = 5;
    private static readonly TimeSpan AnswerTimeout = TimeSpan.FromMilliseconds(700);

    [STAThread]
    public static int Main(string[] args)
    {
        // Nenhum argumento é repassado à outra instância nem interpretado como conteúdo.
        var openOnStart = Array.Exists(args, a => string.Equals(a, "--abrir", StringComparison.OrdinalIgnoreCase));
        SingleInstance? instance;
        try
        {
            instance = AcquireOrSignal();
        }
        catch (UnauthorizedAccessException)
        {
            MessageBox.Show(
                "O CodeCookbook já está aberto como administrador. Use o ícone dele perto do relógio.",
                "CodeCookbook", MessageBoxButton.OK, MessageBoxImage.Information);
            return 0;
        }

        if (instance is null)
        {
            return 0;
        }

        using var app = new App(instance, openOnStart);
        app.InitializeComponent();
        return app.Run();
    }

    /// <summary>
    /// Nulo quando outra instância respondeu. Se ela existe mas não responde, estava encerrando, e vale
    /// tentar assumir o lugar. Assim Sair seguido de uma nova abertura sempre funciona.
    /// </summary>
    private static SingleInstance? AcquireOrSignal()
    {
        for (var attempt = 0; attempt < TakeoverAttempts; attempt++)
        {
            var instance = SingleInstance.Acquire();
            if (instance.IsFirst)
            {
                return instance;
            }

            var answered = instance.RequestOpen(AnswerTimeout);
            instance.Dispose();
            if (answered)
            {
                return null;
            }
        }

        return null;
    }
}
