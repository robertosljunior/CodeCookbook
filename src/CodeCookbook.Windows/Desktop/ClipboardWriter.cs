using System.Runtime.InteropServices;

namespace CodeCookbook.Windows.Desktop;

public interface IClipboard
{
    /// <summary>Verdadeiro somente quando o texto chegou à área de transferência.</summary>
    Task<bool> SetTextAsync(string text);
}

/// <summary>
/// Grava texto Unicode puro. Usa Win32 diretamente para saber se cada etapa funcionou e para que o
/// conteúdo continue disponível depois que o aplicativo é encerrado. Nunca lê o que já estava copiado.
/// </summary>
public sealed class ClipboardWriter(nint owner) : IClipboard
{
    private const int Attempts = 12;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(40);

    public async Task<bool> SetTextAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var windowsText = ToWindowsLineBreaks(text);
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            if (attempt > 0)
            {
                // Outro programa está com a área de transferência aberta. Costuma durar milissegundos.
                await Task.Delay(Pause);
            }

            if (TrySetText(windowsText))
            {
                return true;
            }
        }

        return false;
    }

    internal static string ToWindowsLineBreaks(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);

    private bool TrySetText(string text)
    {
        if (!NativeMethods.OpenClipboard(owner))
        {
            return false;
        }

        var memory = nint.Zero;
        try
        {
            var bytes = (nuint)((text.Length + 1) * sizeof(char));
            memory = NativeMethods.GlobalAlloc(NativeMethods.GmemMoveable, bytes);
            if (memory == nint.Zero)
            {
                return false;
            }

            var target = NativeMethods.GlobalLock(memory);
            if (target == nint.Zero)
            {
                return false;
            }

            Marshal.Copy(text.ToCharArray(), 0, target, text.Length);
            Marshal.WriteInt16(target, text.Length * sizeof(char), 0);
            NativeMethods.GlobalUnlock(memory);

            // O conteúdo anterior só é descartado depois que o novo está pronto.
            if (!NativeMethods.EmptyClipboard()
                || NativeMethods.SetClipboardData(NativeMethods.CfUnicodeText, memory) == nint.Zero)
            {
                return false;
            }

            // O Windows passou a ser dono da memória.
            memory = nint.Zero;
            return true;
        }
        finally
        {
            if (memory != nint.Zero)
            {
                NativeMethods.GlobalFree(memory);
            }

            NativeMethods.CloseClipboard();
        }
    }
}
