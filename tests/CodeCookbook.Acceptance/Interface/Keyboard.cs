using System.Runtime.InteropServices;

namespace CodeCookbook.Acceptance.Interface;

/// <summary>O foco foi para uma janela que não participa do teste. Nada mais é digitado.</summary>
internal sealed class FocusLostException(string message) : Exception(message);

/// <summary>
/// Teclado real, pelo mesmo caminho do teclado físico. Antes de cada tecla confere se a janela em primeiro
/// plano pertence ao teste, para nunca digitar em um programa de quem está usando o computador.
/// </summary>
internal sealed class Keyboard(Func<IReadOnlyCollection<uint>> allowedProcesses)
{
    public const ushort Control = 0x11;
    public const ushort Alt = 0x12;
    public const ushort Shift = 0x10;
    public const ushort Space = 0x20;
    public const ushort Enter = 0x0D;
    public const ushort Escape = 0x1B;
    public const ushort Tab = 0x09;
    public const ushort Back = 0x08;
    public const ushort Up = 0x26;
    public const ushort Down = 0x28;
    public const ushort End = 0x23;
    public const ushort Insert = 0x2D;
    public const ushort F12 = 0x7B;

    /// <summary>Pressiona uma combinação. A última tecla é a principal e as anteriores são modificadores.</summary>
    public void Press(params ushort[] keys)
    {
        EnsureFocus();
        SendCombination(keys);
    }

    /// <summary>Repetições automáticas de uma combinação mantida pressionada.</summary>
    public void Hold(int repeats, params ushort[] keys)
    {
        EnsureFocus();
        var inputs = keys[..^1].Select(k => Key(k, up: false))
            .Concat(Enumerable.Repeat(Key(keys[^1], up: false), repeats))
            .Concat(keys.Reverse().Select(k => Key(k, up: true)));
        Send([.. inputs]);
    }

    public void Type(string text, int pause = 0)
    {
        foreach (var character in text)
        {
            EnsureFocus();
            SendCharacter(character);
            if (pause > 0)
            {
                Thread.Sleep(pause);
            }
        }
    }

    private static void SendCombination(ushort[] keys) =>
        Send([.. keys.Select(k => Key(k, up: false)), .. keys.Reverse().Select(k => Key(k, up: true))]);

    private static void SendCharacter(char character)
    {
        var thread = Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out _);
        var code = Win32.VkKeyScanEx(character, Win32.GetKeyboardLayout(thread));
        var (key, state) = ((ushort)(code & 0xFF), code >> 8);
        if (code == -1 || state > 1)
        {
            // O leiaute ativo não tem a tecla direta. O Windows entrega o caractere sem tecla.
            Send([Character(character, up: false), Character(character, up: true)]);
            return;
        }

        SendCombination(state == 1 ? [Shift, key] : [key]);
    }

    private void EnsureFocus()
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (allowedProcesses().Contains(Win32.ProcessOf(Win32.GetForegroundWindow())))
            {
                return;
            }

            Thread.Sleep(10);
        }

        throw new FocusLostException("outra janela recebeu o foco; o teste parou de digitar");
    }

    private static Win32.Input Key(ushort key, bool up) => new()
    {
        Type = Win32.InputKeyboard,
        Key = key,
        Scan = (ushort)Win32.MapVirtualKey(key, 0),
        Flags = up ? Win32.KeyUp : 0,
    };

    private static Win32.Input Character(char character, bool up) => new()
    {
        Type = Win32.InputKeyboard,
        Scan = character,
        Flags = Win32.Unicode | (up ? Win32.KeyUp : 0),
    };

    private static void Send(Win32.Input[] inputs)
    {
        if (Win32.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32.Input>()) != inputs.Length)
        {
            throw new InvalidOperationException("O Windows recusou a entrada de teclado. A sessão pode estar bloqueada.");
        }
    }

    /// <summary>Uma entrada vazia dá a este processo o direito de escolher a janela em primeiro plano.</summary>
    public static void BringToFront(nint window)
    {
        _ = Win32.SendInput(1, [default], Marshal.SizeOf<Win32.Input>());
        Win32.SetForegroundWindow(window);
    }
}
