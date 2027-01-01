using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace CodeCookbook.Windows.Desktop;

/// <summary>De onde veio o pedido para abrir. Define em qual monitor a paleta aparece.</summary>
public enum OpenSource
{
    Hotkey,
    Pointer,
}

/// <summary>Posicionamento em pixels físicos, para acertar quando os monitores têm escalas diferentes.</summary>
internal static class WindowPlacement
{
    private const double TopFraction = 0.16;
    private const int MarginDip = 8;

    public static nint ActiveMonitor(OpenSource source)
    {
        if (source == OpenSource.Hotkey)
        {
            var foreground = NativeMethods.GetForegroundWindow();
            if (foreground != nint.Zero && !IsShell(foreground))
            {
                return NativeMethods.MonitorFromWindow(foreground, NativeMethods.MonitorDefaultToNearest);
            }
        }

        return NativeMethods.GetCursorPos(out var point)
            ? NativeMethods.MonitorFromPoint(point, NativeMethods.MonitorDefaultToNearest)
            : NativeMethods.MonitorFromWindow(nint.Zero, 1);
    }

    /// <summary>O monitor em que a janela está. Serve para abrir outra janela ao lado dela.</summary>
    public static nint MonitorOf(Window window) =>
        NativeMethods.MonitorFromWindow(new WindowInteropHelper(window).Handle, NativeMethods.MonitorDefaultToNearest);

    /// <summary>Centraliza no terço superior e limita o tamanho à área útil do monitor.</summary>
    public static void Place(Window window, nint monitor, Size desired)
    {
        if (!TryGetWorkArea(monitor, out var work, out var scale))
        {
            return;
        }

        var handle = new WindowInteropHelper(window).EnsureHandle();
        var margin = (int)(MarginDip * scale);
        var width = Math.Min((int)(desired.Width * scale), work.Width - (2 * margin));
        var height = Math.Min((int)(desired.Height * scale), work.Height - (2 * margin));
        var left = work.Left + ((work.Width - width) / 2);
        var top = work.Top + Math.Min((int)(work.Height * TopFraction), (work.Height - height) / 2);

        // Ao cruzar monitores o Windows envia WM_DPICHANGED e pode redimensionar. Repetir fixa o resultado.
        for (var pass = 0; pass < 2; pass++)
        {
            NativeMethods.SetWindowPos(handle, nint.Zero, left, top, width, height, NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate);
        }
    }

    public static bool TryGetWorkArea(nint monitor, out NativeMethods.Rect work, out double scale)
    {
        var info = new NativeMethods.MonitorInfo { Size = (uint)Marshal.SizeOf<NativeMethods.MonitorInfo>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            (work, scale) = (default, 1);
            return false;
        }

        work = info.Work;
        scale = NativeMethods.GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
        return true;
    }

    /// <summary>Cantos, sombra e cor da moldura no Windows 11. No Windows 10 as chamadas são ignoradas.</summary>
    public static void ApplyFrame(nint handle, bool dark, int borderColor)
    {
        SetAttribute(handle, NativeMethods.DwmaWindowCornerPreference, NativeMethods.DwmCornerRound);
        SetAttribute(handle, NativeMethods.DwmaUseImmersiveDarkMode, dark ? 1 : 0);
        SetAttribute(handle, NativeMethods.DwmaBorderColor, borderColor);
    }

    /// <summary>Oculta a composição sem ocultar a janela. Permite preparar a primeira exibição sem piscar.</summary>
    public static void Cloak(nint handle, bool cloaked) => SetAttribute(handle, NativeMethods.DwmaCloak, cloaked ? 1 : 0);

    private static void SetAttribute(nint handle, int attribute, int value) =>
        NativeMethods.DwmSetWindowAttribute(handle, attribute, in value, sizeof(int));

    /// <summary>Área de trabalho, barras de tarefas e painel de ícones ocultos.</summary>
    public static unsafe bool IsShell(nint window)
    {
        if (window == NativeMethods.GetShellWindow())
        {
            return true;
        }

        var buffer = stackalloc char[64];
        var length = NativeMethods.GetClassName(window, buffer, 64);
        return new string(buffer, 0, Math.Max(0, length)) is "WorkerW" or "Progman" or "Shell_TrayWnd"
            or "Shell_SecondaryTrayWnd" or "TopLevelWindowForOverflowXamlIsland" or "NotifyIconOverflowWindow";
    }
}
