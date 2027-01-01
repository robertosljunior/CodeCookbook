using System.IO;
using System.Text;
using CodeCookbook.Acceptance;
using CodeCookbook.Acceptance.Interface;

Console.OutputEncoding = Encoding.UTF8;
return args switch
{
    ["galeria", var output] => Gallery.Run(Path.GetFullPath(output), null),
    ["galeria", var output, "escuro" or "claro"] => Gallery.Run(Path.GetFullPath(output), args[2]),
    ["interface", var package, var evidence] => InterfaceRun.Run(Path.GetFullPath(package), Path.GetFullPath(evidence)),
    _ => Help(),
};

static int Help()
{
    Console.WriteLine("""
        Verificações que precisam do Windows real.

          galeria <pasta> [escuro|claro]   Renderiza os estados da interface em PNG, sem mostrar janelas.
          interface <pasta do aplicativo> <pasta de evidências>
                                           Abre uma cópia do aplicativo e percorre o roteiro de aceitação com
                                           teclado, foco, bandeja e área de transferência reais (cerca de 1 minuto).
        """);
    return 1;
}
