using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Windows.Controls;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Editor;
using CodeCookbook.Windows.Palette;
using CodeCookbook.Windows.Preferences;
using CodeCookbook.Windows.Storage;

namespace CodeCookbook.Windows;

/// <summary>
/// Liga as partes: bandeja, atalho, paleta, editor e preferências. Vive até a pessoa escolher Sair.
/// </summary>
public sealed partial class App : Application, IDisposable
{
    private static readonly TimeSpan ShortNotice = TimeSpan.FromMilliseconds(2200);
    private static readonly TimeSpan LongNotice = TimeSpan.FromMilliseconds(5000);

    private readonly SingleInstance instance;
    private readonly bool openOnStart;
    private DataFolder folder = null!;
    private UserData userData = null!;
    private RecipeLibrary library = null!;
    private GlobalHotkey hotkey = null!;
    private PaletteViewModel viewModel = null!;
    private PaletteWindow palette = null!;
    private TrayIcon? tray;
    private Toast toast = null!;
    private EditorWindow? editor;
    private PreferencesWindow? preferences;
    private bool isExitRequested;

    public App(SingleInstance instance, bool openOnStart)
    {
        this.instance = instance;
        this.openOnStart = openOnStart;
    }

    /// <summary>Verdadeiro depois de Sair. Até lá, fechar a paleta só a oculta.</summary>
    public static bool IsExiting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnexpectedError;
        ComCleanup.MoveToIdle();

        folder = new DataFolder(AppContext.BaseDirectory);
        folder.CleanInterruptedWrites();
        userData = new UserData(folder);
        library = new RecipeLibrary(folder);
        ThemeManager.Start(userData.Settings.Theme);

        hotkey = new GlobalHotkey();
        hotkey.Pressed += (_, _) => OpenPalette(OpenSource.Hotkey);
        var hotkeyProblem = hotkey.TryChange(HotkeyGesture.Parse(userData.Settings.Hotkey) ?? HotkeyGesture.Default);

        palette = CreatePalette();
        palette.Warm();
        toast = new Toast();
        toast.Warm();
        tray = new TrayIcon(() => OpenPalette(OpenSource.Pointer), () => OpenEditor(new(EditorIntent.New, null)), OpenPreferences, () => Exit());
        ApplySettings();

        // Só depois que tudo existe: um pedido de outra execução já encontra a paleta pronta.
        instance.Listen(() => Dispatcher.InvokeAsync(() => OpenPalette(OpenSource.Pointer)));
        Greet(hotkeyProblem);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (editor is { } open && !TryClose(open))
        {
            // O Windows mostra que há algo a salvar e deixa a pessoa decidir.
            e.Cancel = true;
        }
    }

    private PaletteWindow CreatePalette()
    {
        // A área de transferência pertence à janela da paleta, criada a seguir.
        var clipboard = new DeferredClipboard(() => palette.Handle);
        viewModel = new PaletteViewModel(library, userData, clipboard);
        viewModel.Copied += (_, copied) => OnCopied(copied);
        viewModel.EditorRequested += (_, request) => OpenEditor(request);
        viewModel.PreferencesRequested += (_, _) => OpenPreferences();

        var window = new PaletteWindow(viewModel) { PreferredSize = new(userData.Settings.Width, userData.Settings.Height) };
        window.Resized += (_, size) => userData.Save(userData.Settings with { Width = size.Width, Height = size.Height });
        return window;
    }

    private void Greet(string? hotkeyProblem)
    {
        var isFirstRun = !folder.ExistedAtStartup;
        if (hotkeyProblem is not null)
        {
            viewModel.Notice = new($"{hotkeyProblem} Enquanto isso, abra pelo ícone da bandeja.", "Escolher atalho", new(OpenPreferences));
        }
        else if (!folder.IsWritable)
        {
            viewModel.Notice = new($"{DataFolder.ReadOnlyMessage} Buscar e copiar continuam funcionando.");
        }
        else if (userData.Issues.Concat(library.Issues).ToList() is { Count: > 0 } issues)
        {
            viewModel.Notice = issues.Count == 1
                ? new(issues[0].Message)
                : new($"{issues.Count} arquivos não puderam ser lidos. Os originais não foram alterados.", "Ver quais", new(OpenPreferences));
        }

        if (isFirstRun || openOnStart)
        {
            viewModel.IsWelcomeVisible = isFirstRun && hotkey.Current is not null;
            OpenPalette(OpenSource.Pointer);
            return;
        }

        var monitor = WindowPlacement.ActiveMonitor(OpenSource.Pointer);
        if (hotkey.Current is { } gesture)
        {
            toast.Show("CodeCookbook está pronto", $"Abra com {gesture.Label}", monitor, ShortNotice);
        }
        else
        {
            toast.Show("CodeCookbook está na bandeja, sem atalho", hotkeyProblem ?? "", monitor, LongNotice, isWarning: true);
        }
    }

    // ---------------------------------------------------------------- paleta

    private void OpenPalette(OpenSource source)
    {
        if (preferences is { IsCapturingHotkey: true } window)
        {
            // A pessoa pressionou a combinação atual enquanto escolhia outra.
            window.StopCapture();
            return;
        }

        palette.Open(source);
    }

    private void OnCopied(CopiedRecipe copied)
    {
        // O monitor é lido antes de ocultar, para o aviso aparecer onde a pessoa estava olhando.
        var monitor = NativeMethods.MonitorFromWindow(palette.Handle, NativeMethods.MonitorDefaultToNearest);
        var problem = viewModel.Status;
        palette.HideAndReturnFocus();
        var hint = copied.PasteHint.Length > 0 ? $"Cole com Ctrl + V. {copied.PasteHint}." : "Cole com Ctrl + V.";
        toast.Show($"Copiado · {copied.OutputLabel}", problem?.Text ?? hint, monitor, problem is null ? ShortNotice : LongNotice);
    }

    // ---------------------------------------------------------------- editor

    private void OpenEditor(EditorRequest request)
    {
        if (editor is not null)
        {
            // Uma edição de cada vez. A que já está aberta pode ter mudanças não salvas.
            Show(editor);
            return;
        }

        var returnToPalette = palette.IsVisible;
        var monitor = MonitorForNewWindow();
        palette.Suspend();

        isExitRequested = false;
        var model = new EditorViewModel(library, request, userData.Settings.Preference.Output);
        model.StayRequested += (_, _) => isExitRequested = false;
        SavedRecipe? saved = null;
        model.Saved += (_, recipe) => saved = recipe;
        model.Deleted += (_, recipe) => userData.Forget(recipe.Id);
        editor = new EditorWindow(model);
        editor.Closed += (_, _) =>
        {
            editor = null;
            if (IsExiting)
            {
                return;
            }

            if (isExitRequested)
            {
                // A pessoa já tinha escolhido Sair e acabou de responder à pergunta do editor.
                Dispatcher.InvokeAsync(Exit);
                return;
            }

            if (saved is not null)
            {
                viewModel.Reveal(saved);
            }

            if (returnToPalette || saved is not null)
            {
                palette.Open(OpenSource.Pointer);
            }
        };
        WindowPlacement.Place(editor, monitor, new Size(editor.Width, editor.Height));
        editor.Show();
        Show(editor);
    }

    private nint MonitorForNewWindow() =>
        palette.IsVisible ? WindowPlacement.MonitorOf(palette) : WindowPlacement.ActiveMonitor(OpenSource.Pointer);

    private static bool TryClose(EditorWindow window)
    {
        window.Close();
        return !window.IsVisible;
    }

    // ---------------------------------------------------------------- preferências

    private void OpenPreferences()
    {
        if (preferences is not null)
        {
            Show(preferences);
            return;
        }

        var returnToPalette = palette.IsVisible;
        var monitor = MonitorForNewWindow();
        palette.Suspend();

        var model = new PreferencesViewModel(userData, folder, hotkey, library, ApplySettings);
        model.FolderRequested += (_, path) => OpenFolder(path);
        preferences = new PreferencesWindow(model);
        preferences.Closed += (_, _) =>
        {
            preferences = null;
            if (returnToPalette && !IsExiting)
            {
                palette.Open(OpenSource.Pointer);
            }
        };
        WindowPlacement.Place(preferences, monitor, new Size(preferences.Width, preferences.Height));
        preferences.Show();
        Show(preferences);
    }

    private void OpenFolder(string path)
    {
        try
        {
            System.IO.Directory.CreateDirectory(path);
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.IO.IOException or UnauthorizedAccessException)
        {
            toast.Show("Não foi possível abrir a pasta", path, WindowPlacement.ActiveMonitor(OpenSource.Pointer), LongNotice, isWarning: true);
        }
    }

    private void ApplySettings()
    {
        ThemeManager.Apply(userData.Settings.Theme);
        palette.HideWhenInactive = userData.Settings.HideWhenInactive;
        viewModel.HotkeyLabel = hotkey.Current?.Label ?? "";
        tray?.Describe(hotkey.Current?.Label);
        if (hotkey.Current is not null && viewModel.Notice?.ActionLabel == "Escolher atalho")
        {
            viewModel.Notice = null;
        }

        viewModel.Refresh(keepSelection: true);
    }

    // ---------------------------------------------------------------- encerramento

    private new void Exit()
    {
        if (IsExiting)
        {
            return;
        }

        isExitRequested = true;
        if (editor is { } open && !TryClose(open))
        {
            return;
        }

        IsExiting = true;
        Dispose();
        Shutdown();
    }

    /// <summary>A instância única é liberada antes do resto: reabrir logo em seguida precisa funcionar.</summary>
    public void Dispose()
    {
        instance.Dispose();
        hotkey?.Dispose();
        tray?.Dispose();
        ThemeManager.Stop();
    }

    private static void Show(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
        NativeMethods.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle);
    }

    /// <summary>
    /// Uma falha inesperada não apaga o que já foi salvo nem deixa o ícone órfão. A mensagem mostra só o
    /// tipo do erro: nada do que foi digitado vai para a tela ou para um arquivo.
    /// </summary>
    private void OnUnexpectedError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (tray is null)
        {
            // Sem o ícone não haveria como usar nem como encerrar o aplicativo.
            MessageBox.Show(
                $"O CodeCookbook não conseguiu abrir ({e.Exception.GetType().Name}). Seus arquivos não foram alterados.",
                "CodeCookbook", MessageBoxButton.OK, MessageBoxImage.Error);
            IsExiting = true;
            Dispose();
            Shutdown(1);
            return;
        }

        var answer = MessageBox.Show(
            $"Algo inesperado aconteceu ({e.Exception.GetType().Name}).\n\nContinuar usando o CodeCookbook? Escolha Não para encerrar.",
            "CodeCookbook", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer == MessageBoxResult.No)
        {
            IsExiting = true;
            Dispose();
            Shutdown(1);
        }
    }

    /// <summary>O identificador da janela só existe depois que ela é criada.</summary>
    private sealed class DeferredClipboard(Func<nint> owner) : IClipboard
    {
        public Task<bool> SetTextAsync(string text) => new ClipboardWriter(owner()).SetTextAsync(text);
    }
}
