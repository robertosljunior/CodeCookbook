using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace CodeCookbook.Windows.Desktop;

/// <summary>
/// Atalho global registrado em uma janela de mensagens invisível. Não há captura de teclado: o Windows
/// avisa somente quando a combinação escolhida é pressionada.
/// </summary>
public sealed class GlobalHotkey : IDisposable
{
    private static readonly nint MessageOnly = -3;

    private readonly HwndSource window;
    private int nextId = 1;
    private int? activeId;

    public GlobalHotkey()
    {
        window = new HwndSource(new HwndSourceParameters("CodeCookbook.Atalho") { ParentWindow = MessageOnly, WindowStyle = 0 });
        window.AddHook(OnMessage);
    }

    public event EventHandler? Pressed;

    /// <summary>Combinação em vigor. Nula quando nenhuma pôde ser registrada.</summary>
    public HotkeyGesture? Current { get; private set; }

    /// <summary>
    /// Troca a combinação. A anterior só é liberada depois que a nova funciona, então um conflito nunca
    /// deixa a pessoa sem atalho. Devolve a explicação do problema, ou nulo.
    /// </summary>
    public string? TryChange(HotkeyGesture gesture)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        if (gesture == Current)
        {
            return null;
        }

        if (gesture.Explain() is { } problem)
        {
            return problem;
        }

        // Os valores de ModifierKeys são os mesmos de MOD_ALT, MOD_CONTROL, MOD_SHIFT e MOD_WIN.
        var id = nextId;
        var modifiers = (uint)gesture.Modifiers | NativeMethods.ModNoRepeat;
        if (!NativeMethods.RegisterHotKey(window.Handle, id, modifiers, gesture.VirtualKey))
        {
            return Marshal.GetLastPInvokeError() == NativeMethods.ErrorHotkeyAlreadyRegistered
                ? $"{gesture.Label} já está em uso por outro programa."
                : $"O Windows não permitiu usar {gesture.Label}.";
        }

        Release();
        (activeId, Current) = (id, gesture);
        nextId = nextId % 1000 + 1;
        return null;
    }

    /// <summary>Verifica se uma combinação está livre, sem mantê-la registrada.</summary>
    public bool IsAvailable(HotkeyGesture gesture)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        if (gesture == Current)
        {
            return true;
        }

        if (gesture.Explain() is not null
            || !NativeMethods.RegisterHotKey(window.Handle, 2000, (uint)gesture.Modifiers | NativeMethods.ModNoRepeat, gesture.VirtualKey))
        {
            return false;
        }

        NativeMethods.UnregisterHotKey(window.Handle, 2000);
        return true;
    }

    public void Dispose()
    {
        Release();
        window.Dispose();
    }

    private void Release()
    {
        if (activeId is { } id)
        {
            NativeMethods.UnregisterHotKey(window.Handle, id);
            (activeId, Current) = (null, null);
        }
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == NativeMethods.WmHotkey && wParam == activeId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return nint.Zero;
    }
}
