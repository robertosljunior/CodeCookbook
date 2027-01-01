using System.IO;
using System.Text;

namespace CodeCookbook.Windows.Storage;

/// <summary>Resultado de uma gravação. O aplicativo nunca finge que salvou.</summary>
public readonly record struct SaveResult(bool Saved, string Message)
{
    public static SaveResult Ok { get; } = new(true, "");

    public static SaveResult Failed(string message) => new(false, message);
}

/// <summary>
/// Pasta <c>data</c> ao lado do executável. Nada é gravado no Registro nem em AppData.
/// </summary>
public sealed class DataFolder
{
    private const string TemporaryMark = ".gravando-";

    public DataFolder(string root)
    {
        Root = root;
        Path = System.IO.Path.Combine(root, "data");
        RecipesPath = System.IO.Path.Combine(Path, "recipes");
        ExistedAtStartup = Directory.Exists(Path);
        IsWritable = ProbeWrite();
    }

    /// <summary>Pasta do aplicativo, resolvida pelo executável e não pelo diretório atual.</summary>
    public string Root { get; }

    public string Path { get; }

    public string RecipesPath { get; }

    /// <summary>Falso na primeira execução, quando a paleta é mostrada com o atalho em destaque.</summary>
    public bool ExistedAtStartup { get; }

    public bool IsWritable { get; private set; }

    public const string ReadOnlyMessage =
        "Esta pasta não permite gravação. Mova a pasta do CodeCookbook para um local seu, como Documentos, e abra de novo.";

    /// <summary>
    /// Grava em um arquivo temporário da mesma pasta e só então substitui o original. Uma queda no meio
    /// deixa o arquivo anterior intacto.
    /// </summary>
    public SaveResult Write(string path, string content)
    {
        var temporary = $"{path}{TemporaryMark}{Guid.NewGuid():N}";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.UTF8.GetBytes(content));
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
            IsWritable = true;
            return SaveResult.Ok;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(temporary);
            IsWritable = ProbeWrite();
            return SaveResult.Failed(IsWritable
                ? $"Não foi possível gravar {System.IO.Path.GetFileName(path)}. O arquivo pode estar aberto em outro programa."
                : ReadOnlyMessage);
        }
    }

    public static SaveResult Delete(string path)
    {
        try
        {
            File.Delete(path);
            return SaveResult.Ok;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SaveResult.Failed($"Não foi possível excluir {System.IO.Path.GetFileName(path)}.");
        }
    }

    /// <summary>
    /// Guarda uma cópia de um arquivo ilegível antes que um novo ocupe o nome dele. Devolve o nome da cópia.
    /// </summary>
    public static string? SetAside(string path)
    {
        try
        {
            for (var n = 1; n < 1000; n++)
            {
                var copy = $"{path}.ilegivel-{n}";
                if (!File.Exists(copy))
                {
                    File.Copy(path, copy);
                    return System.IO.Path.GetFileName(copy);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sem cópia não há substituição: quem chama deixa o original como está.
        }

        return null;
    }

    /// <summary>Remove somente temporários deixados por uma gravação interrompida deste aplicativo.</summary>
    public void CleanInterruptedWrites()
    {
        foreach (var folder in new[] { Path, RecipesPath }.Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(folder, $"*{TemporaryMark}*"))
            {
                TryDelete(file);
            }
        }
    }

    private bool ProbeWrite()
    {
        var probe = System.IO.Path.Combine(Path, $"teste{TemporaryMark}{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path);
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Um temporário a mais não prejudica a leitura. A próxima abertura tenta de novo.
        }
    }
}
