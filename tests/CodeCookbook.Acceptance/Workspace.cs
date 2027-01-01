using System.IO;
using CodeCookbook.Windows.Desktop;

namespace CodeCookbook.Acceptance;

/// <summary>Pasta temporária com a mesma forma do aplicativo distribuído. Nunca usa os dados de quem testa.</summary>
internal sealed class Workspace : IDisposable
{
    public Workspace()
    {
        Root = Path.Combine(Path.GetTempPath(), $"CodeCookbook-aceitacao-{Guid.NewGuid():N}");
        var catalog = Directory.CreateDirectory(Path.Combine(Root, "catalog"));
        foreach (var file in Directory.GetFiles(Path.Combine(RepositoryRoot(), "catalog"), "*.json"))
        {
            File.Copy(file, Path.Combine(catalog.FullName, Path.GetFileName(file)));
        }
    }

    public string Root { get; }

    public static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "CodeCookbook.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("Execute a partir de uma cópia do repositório.");
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}

/// <summary>Finge copiar. Medir ou desenhar não pode tocar na área de transferência de quem testa.</summary>
internal sealed class NoClipboard : IClipboard
{
    public Task<bool> SetTextAsync(string text) => Task.FromResult(true);
}
