using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using CodeCookbook.Testing;

namespace CodeCookbook.Acceptance.Interface;

/// <summary>Janela que faz o papel do notebook da pessoa: recebe o foco de volta e o código colado.</summary>
internal sealed class Notebook : IDisposable
{
    private readonly Window window;
    private readonly TextBox editor;

    public Notebook()
    {
        (window, editor, Handle) = UiHost.Invoke(() =>
        {
            var text = new TextBox { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, FontSize = 14 };
            var host = new Window
            {
                Title = "Editor vazio usado pelo teste do CodeCookbook",
                Width = 620,
                Height = 360,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = text,
                ShowInTaskbar = true,
            };
            host.Show();
            return (host, text, new WindowInteropHelper(host).Handle);
        });
    }

    public nint Handle { get; }

    public string Text => UiHost.Invoke(() => editor.Text);

    public bool IsForeground => Win32.GetForegroundWindow() == Handle;

    /// <summary>Limpa o texto e volta a ser a janela ativa, como alguém clicando no notebook.</summary>
    public void Use()
    {
        UiHost.Invoke(editor.Clear);
        for (var attempt = 0; attempt < 20 && !IsForeground; attempt++)
        {
            Keyboard.BringToFront(Handle);
            Thread.Sleep(25);
        }

        if (!IsForeground)
        {
            throw new FocusLostException("o Windows não permitiu ativar a janela do teste");
        }

        UiHost.Invoke(() => editor.Focus());
    }

    public void MoveTo(MonitorArea monitor) => Win32.SetWindowPos(
        Handle, nint.Zero, monitor.Work.Left + 120, monitor.Work.Top + 120, 0, 0, Win32.PositionOnly);

    public void Dispose() => UiHost.Invoke(window.Close);
}
