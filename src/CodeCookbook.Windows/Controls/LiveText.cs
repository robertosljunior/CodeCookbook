using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CodeCookbook.Windows.Controls;

/// <summary>
/// Texto que o leitor de tela anuncia quando muda. Só declarar a região viva não basta: o aplicativo precisa
/// avisar que o conteúdo mudou.
/// </summary>
public sealed class LiveText : TextBlock
{
    static LiveText() => TextProperty.OverrideMetadata(typeof(LiveText), new FrameworkPropertyMetadata("", static (d, _) => ((LiveText)d).Announce()));

    private void Announce()
    {
        if (Text.Length > 0 && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            // O texto pode mudar antes de o pai ficar visível. Espera o layout para o elemento já existir na árvore.
            Dispatcher.InvokeAsync(
                () => UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged),
                DispatcherPriority.Background);
        }
    }
}
