using System.IO;
using System.Text;
using CodeCookbook.Acceptance;

Console.OutputEncoding = Encoding.UTF8;
return args switch
{
    ["galeria", var output] => Gallery.Run(Path.GetFullPath(output)),
    _ => Help(),
};

static int Help()
{
    Console.WriteLine("""
        Verificações que precisam do Windows real.

          galeria <pasta>   Renderiza os estados da interface em PNG, sem mostrar janelas.
        """);
    return 1;
}
