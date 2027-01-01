using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Storage;
using Microsoft.Win32;

namespace CodeCookbook.Windows;

/// <summary>
/// Troca o dicionário de cores em uso. Com a opção "Igual ao Windows" acompanha o sistema na hora, e o
/// alto contraste do Windows sempre tem prioridade sobre a escolha do aplicativo.
/// </summary>
internal static class ThemeManager
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static readonly List<WeakReference<Window>> Windows = [];
    private static ResourceDictionary? active;
    private static ThemeChoice choice;

    public static bool IsDark { get; private set; }

    public static void Start(ThemeChoice initial)
    {
        Apply(initial);
        SystemEvents.UserPreferenceChanged += OnSystemChanged;
    }

    public static void Stop() => SystemEvents.UserPreferenceChanged -= OnSystemChanged;

    public static void Apply(ThemeChoice next)
    {
        choice = next;
        IsDark = next switch
        {
            ThemeChoice.Dark => true,
            ThemeChoice.Light => false,
            _ => SystemUsesDark(),
        };
        var name = SystemParameters.HighContrast ? "HighContrast" : IsDark ? "Dark" : "Light";
        var source = new Uri($"pack://application:,,,/CodeCookbook;component/Themes/{name}.xaml");
        if (active?.Source != source)
        {
            var dictionary = new ResourceDictionary { Source = source };
            var merged = Application.Current.Resources.MergedDictionaries;

            // Acrescenta antes de remover: nenhum pincel fica sem definição no meio da troca.
            merged.Insert(0, dictionary);
            if (active is not null)
            {
                merged.Remove(active);
            }

            active = dictionary;
        }

        foreach (var window in LiveWindows())
        {
            ApplyFrame(window);
        }
    }

    /// <summary>Mantém a moldura da janela de acordo com o tema enquanto ela existir.</summary>
    public static void Attach(Window window)
    {
        Windows.Add(new(window));
        ApplyFrame(window);
    }

    private static List<Window> LiveWindows()
    {
        Windows.RemoveAll(w => !w.TryGetTarget(out _));
        return [.. Windows.Select(w => w.TryGetTarget(out var window) ? window : null).OfType<Window>()];
    }

    private static void ApplyFrame(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != nint.Zero && window.TryFindResource("BorderBrush") is SolidColorBrush { Color: var color })
        {
            // COLORREF guarda azul, verde e vermelho nessa ordem.
            WindowPlacement.ApplyFrame(handle, IsDark, color.R | (color.G << 8) | (color.B << 16));
        }
    }

    private static void OnSystemChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.Accessibility or UserPreferenceCategory.VisualStyle)
        {
            Application.Current?.Dispatcher.InvokeAsync(() => Apply(choice));
        }
    }

    /// <summary>Somente leitura. O aplicativo nunca grava no Registro.</summary>
    private static bool SystemUsesDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return false;
        }
    }
}
