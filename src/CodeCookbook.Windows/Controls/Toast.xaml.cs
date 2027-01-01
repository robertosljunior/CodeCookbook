using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CodeCookbook.Windows.Desktop;
using StrokeIcon = CodeCookbook.Windows.Controls.Icon;

namespace CodeCookbook.Windows.Controls;

/// <summary>
/// Confirmação discreta no canto do monitor em uso. Nunca recebe foco nem cliques, então não atrapalha
/// quem já voltou para o editor. Uma única janela é reaproveitada.
/// </summary>
public partial class Toast : Window
{
    private const double EdgeDistance = 18;
    private readonly DispatcherTimer timer;
    private nint handle;

    public Toast()
    {
        InitializeComponent();
        timer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
        timer.Tick += (_, _) => FadeOut();
    }

    /// <summary>Cria a janela antes do primeiro uso, sem mostrá-la.</summary>
    public void Warm() => handle = new WindowInteropHelper(this).EnsureHandle();

    public void Show(string title, string text, nint monitor, TimeSpan duration, bool isWarning = false)
    {
        timer.Stop();
        BeginAnimation(OpacityProperty, null);
        Headline.Text = title;
        Detail.Text = text;
        Detail.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Mark.SetResourceReference(StrokeIcon.DataProperty, isWarning ? "IconInfo" : "IconCheck");

        Opacity = 0;
        if (!IsVisible)
        {
            Show();
        }

        UpdateLayout();
        MoveTo(monitor);
        Opacity = 1;
        if (SystemParameters.ClientAreaAnimation)
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
        }

        Announce();
        timer.Interval = duration;
        timer.Start();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        handle = new WindowInteropHelper(this).Handle;
        var style = NativeMethods.GetWindowLong(handle, NativeMethods.GwlExStyle);
        _ = NativeMethods.SetWindowLong(
            handle,
            NativeMethods.GwlExStyle,
            style | NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow | NativeMethods.WsExTransparent);
        ThemeManager.Attach(this);
    }

    private void FadeOut()
    {
        timer.Stop();
        if (!SystemParameters.ClientAreaAnimation)
        {
            Hide();
            return;
        }

        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160));
        fade.Completed += (_, _) =>
        {
            // Um aviso novo pode ter chegado durante a saída do anterior.
            if (!timer.IsEnabled)
            {
                Hide();
            }
        };
        BeginAnimation(OpacityProperty, fade);
    }

    private void MoveTo(nint monitor)
    {
        if (!WindowPlacement.TryGetWorkArea(monitor, out var work, out var scale))
        {
            return;
        }

        // Ao mudar de monitor a escala muda, e com ela o tamanho. A segunda passada usa o tamanho final.
        for (var pass = 0; pass < 2; pass++)
        {
            var width = (int)Math.Ceiling(ActualWidth * scale);
            var height = (int)Math.Ceiling(ActualHeight * scale);
            var margin = (int)(EdgeDistance * scale);
            NativeMethods.SetWindowPos(
                handle, nint.Zero, work.Right - width - margin, work.Bottom - height - margin, 0, 0,
                NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate | NativeMethods.SwpNoSize);
            UpdateLayout();
        }
    }

    private void Announce()
    {
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            UIElementAutomationPeer.CreatePeerForElement(Headline)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
