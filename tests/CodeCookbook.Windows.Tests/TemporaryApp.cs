using System.IO;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Palette;
using CodeCookbook.Windows.Storage;

namespace CodeCookbook.Windows.Tests;

/// <summary>
/// Pasta com a mesma forma do aplicativo distribuído: o catálogo real e uma <c>data</c> própria. O caminho
/// tem espaço e acento de propósito. Nada aqui toca nos dados de quem roda os testes.
/// </summary>
internal sealed class TemporaryApp : IDisposable
{
    public TemporaryApp()
    {
        Root = Path.Combine(Path.GetTempPath(), "CodeCookbook testes ção", Guid.NewGuid().ToString("N"));
        CopyCatalog(Root);
    }

    public string Root { get; private set; }

    public string Data => Path.Combine(Root, "data");

    public string Recipes => Path.Combine(Data, "recipes");

    public static string RepositoryRoot { get; } = FindRoot();

    public Session Open() => new(new DataFolder(Root));

    /// <summary>Move a pasta inteira, como a pessoa faria no Explorador de Arquivos.</summary>
    public void Move()
    {
        var next = Path.Combine(Path.GetDirectoryName(Root)!, $"outra pasta {Guid.NewGuid():N}");
        Directory.Move(Root, next);
        Root = next;
    }

    public string WriteData(string name, string content)
    {
        var path = Path.Combine(Data, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public static Recipe Personal(string id, string title) => new()
    {
        Id = id,
        Title = title,
        Origin = RecipeOrigin.Personal,
        Variants = [new() { Output = Output.PySpark, Targets = [Target.Generic], Body = Template.Literal("x = 1") }],
    };

    public static void CopyCatalog(string root)
    {
        var target = Directory.CreateDirectory(Path.Combine(root, "catalog")).FullName;
        foreach (var file in Directory.GetFiles(Path.Combine(RepositoryRoot, "catalog"), "*.json"))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "CodeCookbook.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("Raiz do repositório não encontrada.");
    }
}

/// <summary>Uma execução do aplicativo sobre a pasta temporária, com área de transferência de mentira.</summary>
internal sealed class Session
{
    public Session(DataFolder folder)
    {
        Folder = folder;
        UserData = new UserData(folder);
        Library = new RecipeLibrary(folder);
        Palette = new PaletteViewModel(Library, UserData, Clipboard);
        Palette.Copied += (_, recipe) => Copied.Add(recipe);
        Palette.FieldFocusRequested += (_, field) => Focused.Add(field?.Id ?? "(ação principal)");
    }

    public DataFolder Folder { get; }

    public UserData UserData { get; }

    public RecipeLibrary Library { get; }

    public FakeClipboard Clipboard { get; } = new();

    public PaletteViewModel Palette { get; }

    public List<CopiedRecipe> Copied { get; } = [];

    public List<string> Focused { get; } = [];

    public void Search(string text) => Palette.Query = text;

    public void Fill(string id, string text) => Palette.Detail!.Fields.Single(f => f.Id == id).Text = text;

    public void Choose(Output output) => Palette.Detail!.Tabs.Single(t => t.Label == output.Info().Label).IsSelected = true;
}

internal sealed class FakeClipboard : IClipboard
{
    public List<string> Texts { get; } = [];

    /// <summary>Simula outro programa com a área de transferência aberta.</summary>
    public bool IsBusy { get; set; }

    public Task<bool> SetTextAsync(string text)
    {
        if (!IsBusy)
        {
            Texts.Add(text);
        }

        return Task.FromResult(!IsBusy);
    }
}
