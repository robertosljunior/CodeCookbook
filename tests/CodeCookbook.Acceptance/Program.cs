using System.IO;
using System.Text;
using CodeCookbook.Acceptance;

Console.OutputEncoding = Encoding.UTF8;
return args switch
{
    ["galeria", var output] => Gallery.Run(Path.GetFullPath(output), null),
    ["galeria", var output, "escuro" or "claro"] => Gallery.Run(Path.GetFullPath(output), args[2]),
    _ => Help(),
};

static int Help()
{
    Console.WriteLine("""
        Verificações que precisam do Windows real.

          galeria <pasta> [escuro|claro]   Renderiza os estados da interface em PNG, sem mostrar janelas.
        """);
    return 1;
}
