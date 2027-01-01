using System.IO;
using System.Text;

namespace CodeCookbook.Windows.Storage;

/// <summary>
/// Resultado de uma gravação. O aplicativo nunca finge que salvou. Uma gravação bem-sucedida só traz
/// mensagem quando há algo que a pessoa precisa saber.
/// </summary>
public readonly record struct SaveResult(bool Saved, string Message)
{
    public static SaveResult Ok { get; } = new(true, "");

    public static SaveResult OkWith(string message) => new(true, message);

    public static SaveResult Failed(string message) => new(false, message);
}

/// <summary>
/// Pasta <c>data</c> ao lado do executável. Nada é gravado no Registro nem em AppData.
/// </summary>
public sealed class DataFolder
{
    private const string TemporaryMark = ".gravando-";
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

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
    /// Lê mesmo que outro programa esteja com o arquivo aberto. Um arquivo fora de UTF-8 lança
    /// <see cref="DecoderFallbackException"/>, em vez de chegar com as letras trocadas.
    /// </summary>
    public static string ReadText(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, StrictUtf8);
        return reader.ReadToEnd();
    }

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
    /// Guarda uma cópia do arquivo antes que um novo ocupe o nome dele. Devolve o nome da cópia, que termina
    /// com o motivo.
    /// </summary>
    public static string? SetAside(string path, string reason = "ilegivel")
    {
        try
        {
            for (var n = 1; n < 1000; n++)
            {
                var copy = $"{path}.{reason}-{n}";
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
            try
            {
                Array.ForEach(Directory.GetFiles(folder, $"*{TemporaryMark}*"), TryDelete);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Uma pasta que não pode ser listada é avisada por quem lê as receitas.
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
