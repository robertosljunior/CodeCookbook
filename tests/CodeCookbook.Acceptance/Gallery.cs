using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Testing;
using CodeCookbook.Windows;
using CodeCookbook.Windows.Controls;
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
    public static int Run(string output, string? only)
    {
        Directory.CreateDirectory(output);
        UiHost.Invoke(() => Draw(output, only));
        return 0;
    }

    private static void Draw(string output, string? only)
    {
        foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
        {
            var suffix = theme == ThemeChoice.Dark ? "escuro" : "claro";
            if (only is not null && only != suffix)
            {
                continue;
            }

            ThemeManager.Apply(theme);
            DrawPalette(output, suffix);
            DrawOtherWindows(output, suffix);
        }
    }

    private static void DrawPalette(string output, string suffix)
    {
        using var workspace = new Workspace();
        var (window, model, userData, _) = Palette(workspace, 980, 620);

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

        model.Query = "upsert";
        Save(window, output, $"10-escrita-{suffix}");
        Fill(model, ("origem", "stg.pedidos"), ("destino", "curado.pedidos"), ("chaves", "loja_id, pedido_id"), ("atualizar", "status, total"));
        model.RunPrimaryAsync().Wait();
        Save(window, output, $"11-revisao-{suffix}");
        model.Reset();

        model.Query = "carregar tabela";
        model.Detail!.ShowOptional = true;
        Fill(model, ("tabela", "bronze.pedidos"), ("limite", "100"));
        Save(window, output, $"12-mais-opcoes-{suffix}");
        model.Reset();

        model.Query = "databricks parquet";
        Fill(model, ("caminho", "Files/vendas/2024"));
        Save(window, output, $"13-aviso-de-caminho-{suffix}");
        model.Reset();

        // A nota mais longa do catálogo.
        model.Query = "endpoint ler tabela";
        Save(window, output, $"14-tsql-{suffix}");
        model.Reset();

        model.BrowseCatalog.Execute(null);
        Save(window, output, $"15-todas-{suffix}");
        window.MorePill.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Save(window, output, $"16-menu-{suffix}");
        window.Menu.Close(restoreFocus: false);
        model.Reset();

        userData.SetFavorite("delta.merge", true);
        userData.RecordCopy("spark.version");
        userData.RecordCopy("agg.top");
        model.Notice = new("recent.json está ilegível e foi ignorado. O arquivo original continua na pasta data.");
        model.Refresh(keepSelection: false);
        Save(window, output, $"17-favoritos-e-recentes-{suffix}");
        window.Close();

        var toast = new Toast();
        toast.Warm();
        WindowPlacement.Cloak(new WindowInteropHelper(toast).Handle, true);
        toast.Show("Copiado · PySpark", "Cole com Ctrl + V. Célula PySpark (%%pyspark).", nint.Zero, TimeSpan.FromMinutes(1));
        toast.BeginAnimation(UIElement.OpacityProperty, null);
        Save(toast, output, $"18-confirmacao-{suffix}");
        toast.Close();

        var (small, smallModel, _, _) = Palette(workspace, 520, 480);
        smallModel.Query = "duplicadas";
        Save(small, output, $"08-estreita-lista-{suffix}");
        smallModel.IsAdjusting = true;
        Save(small, output, $"09-estreita-campos-{suffix}");
        small.Close();

        DrawSmallScreen(workspace, output, suffix, "40-tela-pequena-125", 980, 550, 1.25);
        DrawSmallScreen(workspace, output, suffix, "41-tela-pequena-150", 894, 456, 1.5);
        DrawSmallScreen(workspace, output, suffix, "42-tela-pequena-200", 667, 338, 2);
    }

    /// <summary>O espaço que sobra em uma tela de 1366 × 768 com escala de 125%, 150% e 200%.</summary>
    private static void DrawSmallScreen(Workspace workspace, string output, string suffix, string name, double width, double height, double scale)
    {
        var (window, model, _, _) = Palette(workspace, width, height);
        model.Notice = null;
        model.Query = "duplicadas";
        Save(window, output, $"{name}-busca-{suffix}", scale);
        Fill(model, ("tabela", "bronze.pedidos"), ("chaves", "loja_id, pedido_id"));
        model.IsAdjusting = true;
        Save(window, output, $"{name}-campos-{suffix}", scale);
        model.Reset();

        model.Query = "upsert";
        Fill(model, ("origem", "stg.pedidos"), ("destino", "curado.pedidos"), ("chaves", "loja_id, pedido_id"), ("atualizar", "status, total"));
        model.IsAdjusting = true;
        Save(window, output, $"{name}-escrita-{suffix}", scale);
        model.RunPrimaryAsync().Wait();
        Save(window, output, $"{name}-revisao-{suffix}", scale);
        model.Reset();

        window.MorePill.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Save(window, output, $"{name}-menu-{suffix}", scale);
        window.Close();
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
        (editor.Width, editor.Height) = (894, 456);
        Save(editor, output, $"23-editor-tela-pequena-150-{suffix}", scale: 1.5);
        editor.ForceClose();

        using var hotkey = new GlobalHotkey();
        var preferences = new PreferencesWindow(new PreferencesViewModel(userData, folder, hotkey, library, () => { }));
        Open(preferences, 600, 760);
        Save(preferences, output, $"30-preferencias-{suffix}");
        preferences.Height = 338;
        Save(preferences, output, $"31-preferencias-tela-pequena-200-{suffix}", scale: 2);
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
        var size = new Size(root.ActualWidth + root.Margin.Left + root.Margin.Right, root.ActualHeight + root.Margin.Top + root.Margin.Bottom);
        var image = new RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var context = background.RenderOpen())
        {
            context.DrawRectangle(window.Background, null, new Rect(size));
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
}
