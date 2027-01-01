using System.Windows.Input;

namespace CodeCookbook.Windows.Desktop;

/// <summary>Combinação do atalho global. O texto salvo é estável e independe do idioma do teclado.</summary>
public sealed record HotkeyGesture(ModifierKeys Modifiers, Key Key)
{
    private static readonly (ModifierKeys Modifier, string Id, string Label)[] ModifierNames =
    [
        (ModifierKeys.Control, "Ctrl", "Ctrl"),
        (ModifierKeys.Alt, "Alt", "Alt"),
        (ModifierKeys.Shift, "Shift", "Shift"),
        (ModifierKeys.Windows, "Win", "Win"),
    ];

    private static readonly Dictionary<Key, string> KeyLabels = new()
    {
        [Key.Space] = "Espaço",
        [Key.Return] = "Enter",
        [Key.Prior] = "Page Up",
        [Key.Next] = "Page Down",
        [Key.Insert] = "Insert",
        [Key.Home] = "Home",
        [Key.End] = "End",
        [Key.Up] = "↑",
        [Key.Down] = "↓",
        [Key.Left] = "←",
        [Key.Right] = "→",
    };

    public static HotkeyGesture Default { get; } = new(ModifierKeys.Control | ModifierKeys.Alt, Key.Space);

    /// <summary>Sugestões oferecidas quando o atalho atual pertence a outro programa.</summary>
    public static IReadOnlyList<HotkeyGesture> Alternatives { get; } =
    [
        new(ModifierKeys.Alt | ModifierKeys.Shift, Key.Space),
        new(ModifierKeys.Control | ModifierKeys.Alt, Key.Insert),
        // Por último: esconde a ajuda de parâmetros do VS Code e do Visual Studio.
        new(ModifierKeys.Control | ModifierKeys.Shift, Key.Space),
    ];

    /// <summary>Forma salva em settings.json, como <c>Ctrl+Alt+Space</c>.</summary>
    public string Id => string.Join('+', ModifierNames.Where(m => Modifiers.HasFlag(m.Modifier)).Select(m => m.Id).Append(KeyId(Key)));

    /// <summary>Forma exibida, como <c>Ctrl + Alt + Espaço</c>.</summary>
    public string Label => string.Join(" + ", Parts);

    /// <summary>Uma tecla por item, para desenhar cada uma como tecla.</summary>
    public IReadOnlyList<string> Parts =>
        [.. ModifierNames.Where(m => Modifiers.HasFlag(m.Modifier)).Select(m => m.Label), KeyLabel(Key)];

    public uint VirtualKey => (uint)KeyInterop.VirtualKeyFromKey(Key);

    public static HotkeyGesture? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            var match = Array.Find(ModifierNames, m => string.Equals(m.Id, part, StringComparison.OrdinalIgnoreCase));
            if (match.Id is null)
            {
                return null;
            }

            modifiers |= match.Modifier;
        }

        var keyText = parts[^1] is [var digit] && char.IsAsciiDigit(digit) ? $"D{digit}" : parts[^1];
        return Enum.TryParse<Key>(keyText, ignoreCase: true, out var key) && Enum.IsDefined(key) && !IsModifier(key) && key != Key.None
            ? new(modifiers, key)
            : null;
    }

    /// <summary>
    /// Explica por que uma combinação não serve. Nulo quando pode ser registrada. Não consulta se outro
    /// programa já a usa, pois só o registro responde isso.
    /// </summary>
    public string? Explain()
    {
        if (Modifiers.HasFlag(ModifierKeys.Windows))
        {
            return "Combinações com a tecla Windows são reservadas ao sistema. Use Ctrl ou Alt.";
        }

        if (Key == Key.F12)
        {
            return "F12 é reservado pelo Windows para depuração. Escolha outra tecla.";
        }

        var isFunctionKey = Key is >= Key.F1 and <= Key.F24;
        if (Modifiers == ModifierKeys.None && !isFunctionKey)
        {
            return "Use ao menos Ctrl ou Alt junto com outra tecla.";
        }

        if (Modifiers == ModifierKeys.Shift && !isFunctionKey)
        {
            return "Shift sozinho é usado para digitar. Acrescente Ctrl ou Alt.";
        }

        if (Modifiers == ModifierKeys.Control && Key is Key.C or Key.V or Key.X or Key.Z or Key.A or Key.S or Key.F or Key.Return)
        {
            return "Esse atalho já tem função em quase todo programa. Acrescente Alt ou Shift.";
        }

        return (Modifiers & ~ModifierKeys.Shift) == (ModifierKeys.Control | ModifierKeys.Alt)
            && KeyboardText.TypedWithAltGr(VirtualKey, Modifiers.HasFlag(ModifierKeys.Shift)) is { } typed
            ? $"No seu teclado essa combinação digita “{typed}” com AltGr. Escolha outra."
            : null;
    }

    public static bool IsModifier(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
        or Key.LWin or Key.RWin or Key.System or Key.ImeProcessed or Key.DeadCharProcessed;

    private static string KeyId(Key key) => key switch
    {
        // Return e Prior têm dois nomes na enumeração. Fixar evita variação entre versões.
        Key.Return => "Return",
        Key.Prior => "PageUp",
        Key.Next => "PageDown",
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        _ => key.ToString(),
    };

    private static string KeyLabel(Key key) => KeyLabels.GetValueOrDefault(key) ?? KeyId(key);
}

/// <summary>
/// Consulta os layouts instalados. Em ABNT2, AltGr equivale a Ctrl + Alt, então um atalho global como
/// Ctrl + Alt + Q impediria a pessoa de digitar a barra.
/// </summary>
internal static class KeyboardText
{
    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;

    /// <summary>Não altera o estado do teclado. Disponível desde o Windows 10 1607.</summary>
    private const uint KeepKeyboardState = 1 << 2;

    public static unsafe string? TypedWithAltGr(uint virtualKey, bool withShift)
    {
        var count = NativeMethods.GetKeyboardLayoutList(0, null);
        if (count <= 0)
        {
            return null;
        }

        var layouts = stackalloc nint[count];
        count = NativeMethods.GetKeyboardLayoutList(count, layouts);

        var state = stackalloc byte[256];
        new Span<byte>(state, 256).Clear();
        state[VkControl] = state[VkMenu] = 0x80;
        state[VkShift] = withShift ? (byte)0x80 : (byte)0;
        var buffer = stackalloc char[8];
        for (var i = 0; i < count; i++)
        {
            var scan = NativeMethods.MapVirtualKeyEx(virtualKey, 0, layouts[i]);
            var length = NativeMethods.ToUnicodeEx(virtualKey, scan, state, buffer, 8, KeepKeyboardState, layouts[i]);
            if (length != 0 && !char.IsControl(buffer[0]) && buffer[0] != ' ')
            {
                return new string(buffer, 0, Math.Max(1, length));
            }
        }

        return null;
    }
}
