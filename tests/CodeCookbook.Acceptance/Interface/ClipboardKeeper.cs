using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using CodeCookbook.Testing;

namespace CodeCookbook.Acceptance.Interface;

/// <summary>
/// Guarda em memória o que a pessoa tinha copiado e devolve ao final. O conteúdo nunca é mostrado nem gravado.
/// </summary>
internal sealed class ClipboardKeeper : IDisposable
{
    private readonly DataObject? saved;
    private readonly int lost;

    public ClipboardKeeper() => (saved, lost) = UiHost.Invoke(Snapshot);

    public static string Text => UiHost.Invoke(() => Retry(Clipboard.GetText));

    public static uint Sequence => Win32.GetClipboardSequenceNumber();

    public static void Put(string text) => UiHost.Invoke(() => Retry(() =>
    {
        Clipboard.SetDataObject(text, copy: true);
        return true;
    }));

    /// <summary>Simula outro programa com a área de transferência aberta.</summary>
    public static IDisposable Block() => new Blocker();

    public void Dispose()
    {
        UiHost.Invoke(() => Retry(() =>
        {
            if (saved is null)
            {
                Clipboard.Clear();
            }
            else
            {
                Clipboard.SetDataObject(saved, copy: true);
            }

            return true;
        }));
        Console.WriteLine(lost == 0
            ? "A área de transferência voltou ao que era antes do teste."
            : $"A área de transferência voltou ao que era, exceto {lost} formato(s) que o Windows não deixou copiar.");
    }

    private static (DataObject? Data, int Lost) Snapshot()
    {
        var current = Retry(Clipboard.GetDataObject);
        var formats = current?.GetFormats(autoConvert: false) ?? [];
        var copy = new DataObject();
        var lost = 0;
        foreach (var format in formats)
        {
            try
            {
                if (current!.GetData(format, autoConvert: false) is { } value)
                {
                    copy.SetData(format, value is MemoryStream stream ? new MemoryStream(stream.ToArray()) : value, autoConvert: false);
                }
            }
            catch (Exception ex) when (ex is COMException or ExternalException or OutOfMemoryException or InvalidOperationException or NotSupportedException)
            {
                lost++;
            }
        }

        return (formats.Length == 0 ? null : copy, lost);
    }

    private static T Retry<T>(Func<T> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return action();
            }
            catch (COMException) when (attempt < 25)
            {
                Thread.Sleep(20);
            }
        }
    }

    private sealed class Blocker : IDisposable
    {
        private readonly HwndSource owner;

        public Blocker()
        {
            owner = UiHost.Invoke(() => new HwndSource(new HwndSourceParameters("Bloqueio") { WindowStyle = 0 }));
            if (!UiHost.Invoke(() => Win32.OpenClipboard(owner.Handle)))
            {
                throw new InvalidOperationException("O teste não conseguiu abrir a área de transferência.");
            }
        }

        public void Dispose() => UiHost.Invoke(() =>
        {
            Win32.CloseClipboard();
            owner.Dispose();
        });
    }
}
