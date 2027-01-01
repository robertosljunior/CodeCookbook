using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Windows;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Editor;
using CodeCookbook.Windows.Palette;
using CodeCookbook.Windows.Preferences;
using CodeCookbook.Windows.Storage;

namespace CodeCookbook.Acceptance;

/// <summary>
/// Desenha as janelas reais do aplicativo em PNG. Elas ficam ocultas pelo compositor do Windows, então
/// nada aparece na tela de quem está usando o computador.
/// </summary>
internal static class Gallery
{
    public static int Run(string output)
    {
        Directory.CreateDirectory(output);
        var failure = 0;
        var thread = new Thread(() =>
        {
            try
            {
                Draw(output);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                failure = 1;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return failure;
    }

    private static void Draw(string output)
    {
        using var instance = SingleInstance.Acquire($"Galeria.{Guid.NewGuid():N}");
        using var app = new App(instance, openOnStart: false);
        app.InitializeComponent();

        foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
        {
            ThemeManager.Apply(theme);
            var suffix = theme == ThemeChoice.Dark ? "escuro" : "claro";
            DrawPalette(output, suffix);
            DrawOtherWindows(output, suffix);
        }
    }

    private static void DrawPalette(string output, string suffix)
    {
        using var workspace = new Workspace();
        var (window, model, _, _) = Palette(workspace, 980, 620);

        model.IsWelcomeVisible = true;
        model.HotkeyLabel = HotkeyGesture.Default.Label;
        Save(window, output, $"01-repouso-{suffix}");
        model.IsWelcomeVisible = false;

        model.Query = "duplicdas";
        Save(window, output, $"02-busca-{suffix}");

        Fill(model, ("tabela", "bronze.pedidos"), ("chaves", "loja_id, pedido_id"));
        model.IsAdjusting = true;
        Save(window, output, $"03-campos-{suffix}");
        Save(window, output, $"03-campos-{suffix}-150", scale: 1.5);

        model.CycleVariant(2);
        Save(window, output, $"04-sql-em-python-{suffix}");

        Fill(model, ("tabela", "bronze..pedidos"), ("chaves", "id, ID"));
        model.Detail!.RevealProblems();
        Save(window, output, $"05-correcao-{suffix}");
        model.Reset();

        model.Query = "databricks spark sql duplicadas";
        Save(window, output, $"06-filtros-no-texto-{suffix}");

        model.Query = "xyzabc";
        Save(window, output, $"07-sem-resultado-{suffix}");
        window.Close();

        var (small, smallModel, _, _) = Palette(workspace, 520, 480);
        smallModel.Query = "duplicadas";
        Save(small, output, $"08-estreita-lista-{suffix}");
        smallModel.IsAdjusting = true;
        Save(small, output, $"09-estreita-campos-{suffix}");
        small.Close();
    }

    private static void DrawOtherWindows(string output, string suffix)
    {
        using var workspace = new Workspace();
        var folder = new DataFolder(workspace.Root);
        var userData = new UserData(folder);
        var library = new RecipeLibrary(folder);

        var model = new EditorViewModel(library, new(EditorIntent.New, null, "Contar por filial"), Output.PySpark)
        {
            Code = "vendas = spark.table(\"bronze.vendas\")\n\npor_filial = (\n    vendas\n    .groupBy(\"filial\")\n    .count()\n)",
        };
        var editor = new EditorWindow(model);
        Open(editor, 940, 680);
        Save(editor, output, $"20-editor-novo-{suffix}");

        var start = model.Code.IndexOf("bronze.vendas", StringComparison.Ordinal);
        model.SetSelection(start, "bronze.vendas".Length);
        model.ParametrizeCommand.Execute(null);
        Save(editor, output, $"21-editor-parametro-{suffix}");
        model.ConfirmParameter.Execute(null);
        model.ShowDetails = true;
        Save(editor, output, $"22-editor-detalhes-{suffix}");
        editor.ForceClose();

        using var hotkey = new GlobalHotkey();
        var preferences = new PreferencesWindow(new PreferencesViewModel(userData, folder, hotkey, library, () => { }));
        Open(preferences, 600, 760);
        Save(preferences, output, $"30-preferencias-{suffix}");
        preferences.Close();
    }

    private static (PaletteWindow Window, PaletteViewModel Model, UserData UserData, RecipeLibrary Library) Palette(Workspace workspace, double width, double height)
    {
        var folder = new DataFolder(workspace.Root);
        var userData = new UserData(folder);
        var library = new RecipeLibrary(folder);
        var model = new PaletteViewModel(library, userData, new NoClipboard());
        var window = new PaletteWindow(model);
        Open(window, width, height);
        return (window, model, userData, library);
    }

    private static void Fill(PaletteViewModel model, params (string Id, string Text)[] values)
    {
        foreach (var (id, text) in values)
        {
            model.Detail!.Fields.First(f => f.Id == id).Text = text;
        }
    }

    private static void Open(Window window, double width, double height)
    {
        window.Width = width;
        window.Height = height;
        window.ShowActivated = false;
        WindowPlacement.Cloak(new WindowInteropHelper(window).EnsureHandle(), true);
        window.Show();
    }

    private static void Save(Window window, string output, string name, double scale = 1)
    {
        // Em escala maior o aplicativo usa a formatação ideal, como em um monitor de alta densidade.
        TextOptions.SetTextFormattingMode(window, scale < 1.5 ? TextFormattingMode.Display : TextFormattingMode.Ideal);
        Settle(window);
        var root = (FrameworkElement)window.Content;
        var image = new RenderTargetBitmap((int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var context = background.RenderOpen())
        {
            context.DrawRectangle(window.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }

        image.Render(background);
        image.Render(root);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using var file = File.Create(Path.Combine(output, name + ".png"));
        encoder.Save(file);
        Console.WriteLine(name);
    }

    /// <summary>Espera layout, vínculos e tarefas agendadas terminarem.</summary>
    private static void Settle(Window window)
    {
        window.UpdateLayout();
        for (var i = 0; i < 3; i++)
        {
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        window.UpdateLayout();
    }

    private sealed class NoClipboard : IClipboard
    {
        public Task<bool> SetTextAsync(string text) => Task.FromResult(true);
    }
}
