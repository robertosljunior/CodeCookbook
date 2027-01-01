using System.Globalization;
using System.IO;
using System.Text;
using CodeCookbook.Acceptance;
using CodeCookbook.Acceptance.Interface;

Console.OutputEncoding = Encoding.UTF8;
return args switch
{
    ["galeria", var output] => Gallery.Run(Path.GetFullPath(output), null),
    ["galeria", var output, "escuro" or "claro"] => Gallery.Run(Path.GetFullPath(output), args[2]),
    ["desempenho"] => Performance.Run(engine: true, window: true, Performance.DefaultRecipes),
    ["desempenho", ("motor" or "janela") and var part, .. var rest] =>
        Performance.Run(part == "motor", part == "janela", rest is [var count] ? int.Parse(count, CultureInfo.InvariantCulture) : Performance.DefaultRecipes),
    ["saidas", var output] => Outputs.Run(Path.GetFullPath(output)),
    ["interface", var package, var evidence] => InterfaceRun.Run(Path.GetFullPath(package), Path.GetFullPath(evidence)),
    _ => Help(),
};

static int Help()
{
    Console.WriteLine("""
        Verificações que precisam do Windows real.

          galeria <pasta> [escuro|claro]   Renderiza os estados da interface em PNG, sem mostrar janelas.
          desempenho                       Mede a busca no motor e na janela com 5.000 receitas sintéticas.
                                           Use em Release, com o computador livre.
          desempenho <motor|janela> [n]    Mede só uma das partes, com n receitas sintéticas.
          saidas <pasta>                   Grava o código de todas as receitas, com entradas fictícias.
          interface <pasta do aplicativo> <pasta de evidências>
                                           Abre uma cópia do aplicativo e percorre o roteiro de aceitação com
                                           teclado, foco, bandeja e área de transferência reais (cerca de 1 minuto).
        """);
    return 1;
}
