namespace CodeCookbook.Windows.Desktop;

/// <summary>Lembra qual janela estava em uso para devolver o foco a ela depois da cópia.</summary>
internal sealed class ForegroundReturn
{
    private nint previous;

    public void Remember()
    {
        var window = NativeMethods.GetForegroundWindow();
        if (window != nint.Zero && IsOurs(window))
        {
            return;
        }

        // Ao abrir pela bandeja, a janela ativa pode ser a barra de tarefas, que não recebe código.
        previous = window != nint.Zero && !WindowPlacement.IsShell(window) ? window : nint.Zero;
    }

    /// <summary>O Windows pode recusar. Nesse caso ele mesmo ativa a próxima janela visível.</summary>
    public void Restore()
    {
        if (previous != nint.Zero && NativeMethods.IsWindow(previous) && NativeMethods.IsWindowVisible(previous))
        {
            NativeMethods.SetForegroundWindow(previous);
        }

        previous = nint.Zero;
    }

    private static bool IsOurs(nint window)
    {
        _ = NativeMethods.GetWindowThreadProcessId(window, out var process);
        return process == Environment.ProcessId;
    }
}
