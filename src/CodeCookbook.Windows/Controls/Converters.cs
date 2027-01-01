using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CodeCookbook.Windows.Controls;

public abstract class OneWayConverter : IValueConverter
{
    public abstract object Convert(object? value, Type targetType, object? parameter, CultureInfo culture);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visível quando falso.</summary>
public sealed class InverseVisibilityConverter : OneWayConverter
{
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>Visível quando há texto ou objeto. Com o parâmetro <c>inverse</c>, quando não há.</summary>
public sealed class TextVisibilityConverter : OneWayConverter
{
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null or "" == parameter is "inverse" ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>Visível quando a quantidade é maior que zero.</summary>
public sealed class CountVisibilityConverter : OneWayConverter
{
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is > 0 ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>Verdadeiro quando há texto.</summary>
public sealed class HasTextConverter : OneWayConverter
{
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is string { Length: > 0 };
}

/// <summary>Altura disponível menos uma margem, para um conteúdo que preenche a janela e rola quando não cabe.</summary>
public sealed class FillHeightConverter : OneWayConverter
{
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // "margem" ou "margem|mínimo".
        var parts = (parameter as string ?? "0").Split('|').Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        return value is double height ? Math.Max(parts.ElementAtOrDefault(1), height - parts[0]) : parts.ElementAtOrDefault(1);
    }
}
