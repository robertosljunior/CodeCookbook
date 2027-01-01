using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CodeCookbook.Windows.Desktop;

/// <summary>
/// Ícone da bandeja. O Windows Forms cuida do ícone, inclusive de recriá-lo quando o Explorer reinicia, e
/// o menu usa o mesmo visual do restante do aplicativo.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon icon;
    private readonly ContextMenu menu;
    private readonly System.Drawing.Icon image;

    public TrayIcon(Action open, Action newRecipe, Action preferences, Action exit)
    {
        using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/CodeCookbook;component/Assets/CodeCookbook.ico")).Stream)
        {
            image = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        }

        menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        menu.Items.Add(Item("Abrir", open, isDefault: true));
        menu.Items.Add(Item("Nova receita", newRecipe));
        menu.Items.Add(Item("Preferências", preferences));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Sair", exit));

        icon = new Forms.NotifyIcon { Icon = image, Text = "CodeCookbook", Visible = true };
        icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                open();
            }
            else if (e.Button == Forms.MouseButtons.Right)
            {
                ShowMenu();
            }
        };
    }

    /// <summary>O texto do ícone mostra o atalho em vigor ou avisa que nenhum está ativo.</summary>
    public void Describe(string? hotkey) =>
        icon.Text = hotkey is null ? "CodeCookbook · sem atalho ativo" : $"CodeCookbook · {hotkey}";

    public void Dispose()
    {
        menu.IsOpen = false;

        // Sem ocultar antes, o ícone continuaria na bandeja até o ponteiro passar por cima dele.
        icon.Visible = false;
        icon.Dispose();
        image.Dispose();
    }

    private void ShowMenu()
    {
        menu.IsOpen = true;
        menu.Dispatcher.InvokeAsync(
            () =>
            {
                // Sem ser a janela ativa, o menu não fecharia com um clique fora nem aceitaria o teclado.
                if (PresentationSource.FromVisual(menu) is HwndSource source)
                {
                    NativeMethods.SetForegroundWindow(source.Handle);
                }

                menu.Focus();
            },
            DispatcherPriority.Input);
    }

    private static MenuItem Item(string text, Action action, bool isDefault = false)
    {
        var item = new MenuItem { Header = text, FontWeight = isDefault ? FontWeights.SemiBold : FontWeights.Normal };
        item.Click += (_, _) => action();
        return item;
    }
}
