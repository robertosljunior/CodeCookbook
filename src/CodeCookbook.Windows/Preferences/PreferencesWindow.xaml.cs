using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CodeCookbook.Windows.Desktop;

namespace CodeCookbook.Windows.Preferences;

public partial class PreferencesWindow : Window
{
    private readonly PreferencesViewModel viewModel;

    public PreferencesWindow(PreferencesViewModel viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += (_, _) => HotkeyButton.Focus();
    }

    public bool IsCapturingHotkey => viewModel.IsCapturing;

    public void StopCapture() => viewModel.IsCapturing = false;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeManager.Attach(this);
        TextOptions.SetTextFormattingMode(this, VisualTreeHelper.GetDpi(this).PixelsPerDip < 1.5 ? TextFormattingMode.Display : TextFormattingMode.Ideal);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!e.Handled && !viewModel.IsCapturing && e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void OnCapture(object sender, RoutedEventArgs e) => viewModel.IsCapturing = !viewModel.IsCapturing;

    private void OnHotkeyLostFocus(object sender, KeyboardFocusChangedEventArgs e) => viewModel.IsCapturing = false;

    /// <summary>Só lê o teclado enquanto este botão tem foco e a pessoa pediu para trocar.</summary>
    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        if (!viewModel.IsCapturing)
        {
            return;
        }

        // Com Alt pressionado o WPF entrega a tecla em SystemKey.
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            return;
        }

        e.Handled = true;
        if (HotkeyGesture.IsModifier(key) || e.IsRepeat)
        {
            return;
        }

        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            viewModel.IsCapturing = false;
            return;
        }

        viewModel.TryChange(new(Keyboard.Modifiers, key));
    }
}
