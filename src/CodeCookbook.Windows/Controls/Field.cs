using System.Windows;
using System.Windows.Controls;

namespace CodeCookbook.Windows.Controls;

/// <summary>Propriedades anexadas dos campos de texto: dica, estado de erro e colagem de listas.</summary>
public static class Field
{
    /// <summary>Exemplo mostrado com o campo vazio. Nunca é usado como valor.</summary>
    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached(
        "Hint", typeof(string), typeof(Field), new PropertyMetadata(""));

    public static readonly DependencyProperty HasProblemProperty = DependencyProperty.RegisterAttached(
        "HasProblem", typeof(bool), typeof(Field), new PropertyMetadata(false));

    /// <summary>
    /// O campo de uma linha do WPF descarta tudo depois da primeira quebra. Em uma lista de colunas isso
    /// perderia dados em silêncio, então quebras e tabulações viram vírgulas antes de colar.
    /// </summary>
    public static readonly DependencyProperty AcceptsListProperty = DependencyProperty.RegisterAttached(
        "AcceptsList", typeof(bool), typeof(Field), new PropertyMetadata(false, OnAcceptsListChanged));

    public static string GetHint(DependencyObject element) => (string)element.GetValue(HintProperty);

    public static void SetHint(DependencyObject element, string value) => element.SetValue(HintProperty, value);

    public static bool GetHasProblem(DependencyObject element) => (bool)element.GetValue(HasProblemProperty);

    public static void SetHasProblem(DependencyObject element, bool value) => element.SetValue(HasProblemProperty, value);

    public static bool GetAcceptsList(DependencyObject element) => (bool)element.GetValue(AcceptsListProperty);

    public static void SetAcceptsList(DependencyObject element, bool value) => element.SetValue(AcceptsListProperty, value);

    /// <summary>
    /// Uma linha do Excel chega com tabulações e uma quebra final. Só essa quebra final é descartada:
    /// um separador a mais continua aparecendo como vírgula sobrando, e a validação o explica.
    /// </summary>
    public static string ListFromClipboard(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (lines.EndsWith('\n'))
        {
            lines = lines[..^1];
        }

        return string.Join(", ", lines.Split('\n', '\t').Select(c => c.Trim()));
    }

    private static void OnAcceptsListChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBox box)
        {
            return;
        }

        DataObject.RemovePastingHandler(box, OnPasting);
        if (e.NewValue is true)
        {
            DataObject.AddPastingHandler(box, OnPasting);
        }
    }

    private static void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.SourceDataObject.GetData(DataFormats.UnicodeText) is string text && text.AsSpan().ContainsAny('\n', '\r', '\t'))
        {
            e.DataObject = new DataObject(DataFormats.UnicodeText, ListFromClipboard(text));
        }
    }
}
