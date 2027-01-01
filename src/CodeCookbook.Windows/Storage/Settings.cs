using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Search;

namespace CodeCookbook.Windows.Storage;

public enum ThemeChoice
{
    System,
    Dark,
    Light,
}

/// <summary>Preferências persistidas. Não contém consultas, parâmetros nem código.</summary>
public sealed record Settings
{
    public const int CurrentSchemaVersion = 1;

    public const string DefaultHotkey = "Ctrl+Alt+Space";

    public string Hotkey { get; init; } = DefaultHotkey;

    public SearchPreference Preference { get; init; } = SearchPreference.Default;

    public ThemeChoice Theme { get; init; } = ThemeChoice.System;

    /// <summary>Oculta a paleta ao clicar em outra janela, a menos que haja campos preenchidos.</summary>
    public bool HideWhenInactive { get; init; } = true;

    public double Width { get; init; } = 980;

    public double Height { get; init; } = 620;
}

internal static class SettingsVocabulary
{
    public static string PlatformId(Platform? platform) => platform is { } value ? value.Info().Id : "all";

    public static Platform? ParsePlatform(string id, Platform? fallback) => id switch
    {
        "all" => null,
        "fabric" => Platform.Fabric,
        "databricks" => Platform.Databricks,
        _ => fallback,
    };

    public static string ThemeId(ThemeChoice theme) => theme switch
    {
        ThemeChoice.Dark => "dark",
        ThemeChoice.Light => "light",
        _ => "system",
    };

    public static ThemeChoice ParseTheme(string id) => id switch
    {
        "dark" => ThemeChoice.Dark,
        "light" => ThemeChoice.Light,
        _ => ThemeChoice.System,
    };
}
