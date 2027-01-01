using System.Reflection;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Windows.Controls;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Storage;

namespace CodeCookbook.Windows.Preferences;

/// <summary>
/// Preferências com efeito imediato. Não há botão de salvar, e uma falha de gravação é sempre mostrada.
/// </summary>
public sealed class PreferencesViewModel : ObservableObject
{
    private readonly UserData userData;
    private readonly DataFolder folder;
    private readonly GlobalHotkey hotkey;
    private readonly RecipeLibrary library;
    private readonly Action onChanged;
    private bool isCapturing;
    private string? hotkeyProblem;
    private string? status;

    public PreferencesViewModel(UserData userData, DataFolder folder, GlobalHotkey hotkey, RecipeLibrary library, Action onChanged)
    {
        this.userData = userData;
        this.folder = folder;
        this.hotkey = hotkey;
        this.library = library;
        this.onChanged = onChanged;

        Platforms =
        [
            PlatformChoice("Microsoft Fabric", Platform.Fabric),
            PlatformChoice("Databricks", Platform.Databricks),
            PlatformChoice("Todos", null),
        ];
        Outputs = [.. Vocabulary.Outputs.Where(o => o.Output != Output.Text).Select(o => new Choice(
            o.Label,
            () => Current.Preference.Output == o.Output,
            () => Save(Current with { Preference = Current.Preference with { Output = o.Output } })))];
        Themes =
        [
            ThemeOption("Igual ao Windows", ThemeChoice.System),
            ThemeOption("Escuro", ThemeChoice.Dark),
            ThemeOption("Claro", ThemeChoice.Light),
        ];
        ClearRecent = new(
            () =>
            {
                var result = userData.ClearRecent();
                Status = result.Saved ? "Recentes limpos." : result.Message;
                onChanged();
            },
            () => userData.Recent.Count > 0);
        OpenDataFolder = new(() => FolderRequested?.Invoke(this, folder.Path));

        // Uma combinação pode ter falhado na inicialização. Quem abre esta janela precisa ver o motivo.
        if (hotkey.Current is null)
        {
            var saved = HotkeyGesture.Parse(Current.Hotkey) ?? HotkeyGesture.Default;
            HotkeyProblem = saved.Explain() ?? $"{saved.Label} não pôde ser ativado quando o CodeCookbook abriu. Escolha uma combinação.";
        }
    }

    public event EventHandler<string>? FolderRequested;

    // ---------------------------------------------------------------- atalho

    /// <summary>Teclas do atalho em vigor, uma por item.</summary>
    public IReadOnlyList<string> HotkeyParts => hotkey.Current?.Parts ?? [];

    public bool HasHotkey => hotkey.Current is not null;

    public string HotkeyName => IsCapturing
        ? "Pressione a nova combinação. Esc cancela."
        : hotkey.Current is { } gesture ? $"Atalho atual: {gesture.Label}. Pressione Enter para trocar." : "Nenhum atalho ativo. Pressione Enter para escolher.";

    public bool IsCapturing
    {
        get => isCapturing;
        set
        {
            if (Set(ref isCapturing, value))
            {
                Notify(nameof(HotkeyName));
            }
        }
    }

    public string? HotkeyProblem
    {
        get => hotkeyProblem;
        private set
        {
            if (Set(ref hotkeyProblem, value))
            {
                Notify(nameof(Alternatives));
                Notify(nameof(HasAlternatives));
            }
        }
    }

    /// <summary>Combinações livres neste momento, oferecidas só quando há um problema.</summary>
    public IReadOnlyList<HotkeyOption> Alternatives => HotkeyProblem is null
        ? []
        : [.. HotkeyGesture.Alternatives.Prepend(HotkeyGesture.Default)
            .Where(g => g != hotkey.Current && hotkey.IsAvailable(g))
            .Take(3)
            .Select(g => new HotkeyOption(g.Label, new(() => TryChange(g))))];

    public bool HasAlternatives => Alternatives.Count > 0;

    /// <summary>A combinação anterior continua valendo se a nova não puder ser registrada.</summary>
    public bool TryChange(HotkeyGesture gesture)
    {
        ArgumentNullException.ThrowIfNull(gesture);

        IsCapturing = false;
        var problem = hotkey.TryChange(gesture);
        if (problem is null)
        {
            HotkeyProblem = null;
            Save(Current with { Hotkey = gesture.Id });
        }
        else
        {
            HotkeyProblem = hotkey.Current is { } active ? $"{problem} O atalho continua sendo {active.Label}." : problem;
        }

        Notify(nameof(HotkeyParts));
        Notify(nameof(HasHotkey));
        Notify(nameof(HotkeyName));
        return problem is null;
    }

    // ---------------------------------------------------------------- demais opções

    public IReadOnlyList<Choice> Platforms { get; }

    public IReadOnlyList<Choice> Outputs { get; }

    public IReadOnlyList<Choice> Themes { get; }

    public bool HideWhenInactive
    {
        get => Current.HideWhenInactive;
        set
        {
            Save(Current with { HideWhenInactive = value });
            Notify();
        }
    }

    public ActionCommand ClearRecent { get; }

    public ActionCommand OpenDataFolder { get; }

    public string DataPath => folder.Path;

    public string DataSummary => library.PersonalCount switch
    {
        0 => "Preferências, favoritos e suas receitas ficam nesta pasta, junto do aplicativo.",
        1 => "Preferências, favoritos e 1 receita sua ficam nesta pasta, junto do aplicativo.",
        var n => $"Preferências, favoritos e {n} receitas suas ficam nesta pasta, junto do aplicativo.",
    };

    public string? FolderProblem => folder.IsWritable ? null : DataFolder.ReadOnlyMessage;

    /// <summary>Arquivos que não puderam ser lidos. Nenhum deles foi alterado.</summary>
    public IReadOnlyList<string> Issues => [.. userData.Issues.Concat(library.Issues).Select(i => i.Message)];

    public bool HasIssues => Issues.Count > 0;

    public string VersionLabel { get; } =
        $"CodeCookbook {typeof(PreferencesViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]} · Licença MIT";

    public string? Status
    {
        get => status;
        private set => Set(ref status, value);
    }

    private Settings Current => userData.Settings;

    private Choice PlatformChoice(string label, Platform? platform) => new(
        label,
        () => Current.Preference.Platform == platform,
        () => Save(Current with { Preference = Current.Preference with { Platform = platform } }));

    private Choice ThemeOption(string label, ThemeChoice theme) => new(
        label,
        () => Current.Theme == theme,
        () => Save(Current with { Theme = theme }));

    private void Save(Settings settings)
    {
        var result = userData.Save(settings);
        Status = result.Saved ? null : $"Vale até fechar o aplicativo. {result.Message}";
        Choice.RefreshAll(Platforms.Concat(Outputs).Concat(Themes));
        Notify(nameof(FolderProblem));
        onChanged();
    }
}

public sealed record HotkeyOption(string Label, ActionCommand Use);
