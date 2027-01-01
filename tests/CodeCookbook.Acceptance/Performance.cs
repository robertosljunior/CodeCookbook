using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Interop;
using System.Windows.Threading;
using CodeCookbook.Core.Search;
using CodeCookbook.Testing;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Palette;
using CodeCookbook.Windows.Storage;
using Microsoft.Win32;

namespace CodeCookbook.Acceptance;

/// <summary>
/// Mede a busca com o catálogo real mais receitas sintéticas, no motor e na janela de verdade. Os alvos vêm
/// de <c>docs/BUSCA.md</c> e pedem 5.000. Os números só valem em Release e com o computador livre.
/// </summary>
internal static class Performance
{
    public const int DefaultRecipes = 5000;
    private const int Warmups = 10;
    private const int Rounds = 10;
    private const int WindowRounds = 3;

    /// <summary>Com o computador ocupado, uma rodada pode levar minutos. Passado este tempo, não começa outra.</summary>
    private static readonly TimeSpan WindowLimit = TimeSpan.FromSeconds(40);
    private const double EngineTarget = 50;
    private const double WindowTarget = 100;

    /// <summary>Curtas, longas, com erro de digitação, com filtro no texto e sem resultado.</summary>
    private static readonly string[] Queries =
    [
        "m", "sql", "top", "nulos", "merge", "dedup",
        "ultimo por chave", "contar registros por dia", "ler tabela", "left_anti", "spark.table(", "\"row_number\"",
        "quais pedidos aparecem duas vezes por loja no mês passado sem contar os cancelados",
        "duplicdas", "histroico delta", "agrupr clientes", "particonar vendas",
        "databricks spark sql historico delta", "tsql contar nulos", "pysql duplicadas", "scala agrupar pedidos por mês",
        "tsql merge", "xyzabc", "qwertyuiop asdfgh",
    ];

    public static int Run(bool engine, bool window, int syntheticRecipes)
    {
#if DEBUG
        Console.WriteLine("Aviso: esta é uma compilação Debug. Use -c Release para números válidos.");
#endif
        Console.WriteLine($"{Processor()}, {Environment.ProcessorCount} threads, {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1 << 30)} GB");
        Console.WriteLine($"{RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}");

        using var workspace = new Workspace();
        Corpus.Write(Path.Combine(workspace.Root, "data", "recipes"), syntheticRecipes);

        var clock = Stopwatch.StartNew();
        var folder = new DataFolder(workspace.Root);
        var library = new RecipeLibrary(folder);
        Console.WriteLine($"Ler e indexar {library.Index.Count} receitas: {clock.ElapsedMilliseconds} ms");
        if (library.Index.Count < syntheticRecipes)
        {
            throw new InvalidOperationException(library.Issues[0].ToString());
        }

        clock.Restart();
        var index = SearchIndex.Build(library.Index.Recipes);
        Console.WriteLine($"Só indexar de novo, como ao salvar uma receita: {clock.ElapsedMilliseconds} ms");

        var passed = true;
        if (engine)
        {
            passed &= Report("Motor, por consulta", MeasureEngine(index), EngineTarget);
        }

        if (window)
        {
            var (list, detail) = UiHost.Invoke(() => MeasureWindow(library, folder));
            passed &= Report("Janela, da tecla à lista desenhada", list, WindowTarget);
            Report("Janela, da tecla ao formulário e à prévia desenhados", detail, target: null);
        }

        return passed ? 0 : 1;
    }

    private static List<(string Query, double Time)> MeasureEngine(SearchIndex index)
    {
        for (var i = 0; i < Warmups; i++)
        {
            index.Search(new SearchRequest { Text = Queries[i % Queries.Length] });
        }

        var samples = new List<(string, double)>();
        for (var round = 0; round < Rounds; round++)
        {
            foreach (var query in Queries)
            {
                var start = Stopwatch.GetTimestamp();
                index.Search(new SearchRequest { Text = query });
                samples.Add((query, Stopwatch.GetElapsedTime(start).TotalMilliseconds));
            }
        }

        return samples;
    }

    /// <summary>
    /// Digita na caixa de busca da janela real, letra por letra, e apaga no fim. A primeira medida termina
    /// quando a interface já calculou, posicionou e desenhou a lista. A segunda inclui o detalhe do resultado
    /// escolhido. Falta só o quadro seguinte do monitor.
    /// </summary>
    private static (List<(string Query, double Time)> List, List<(string Query, double Time)> Detail) MeasureWindow(RecipeLibrary library, DataFolder folder)
    {
        var list = new List<(string, double)>();
        var detail = new List<(string, double)>();
        var window = new PaletteWindow(new PaletteViewModel(library, new UserData(folder), new NoClipboard())) { ShowActivated = false };
        WindowPlacement.Cloak(new WindowInteropHelper(window).EnsureHandle(), true);
        window.Show();

        void Type(string text, string label)
        {
            var start = Stopwatch.GetTimestamp();
            window.SearchBox.SelectedText = text;
            window.SearchBox.CaretIndex = window.SearchBox.Text.Length;
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
            list.Add((label, Stopwatch.GetElapsedTime(start).TotalMilliseconds));
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            detail.Add((label, Stopwatch.GetElapsedTime(start).TotalMilliseconds));
        }

        void Erase()
        {
            window.SearchBox.SelectAll();
            Type("", "(apagar)");
        }

        for (var i = 0; i < Warmups; i++)
        {
            Type("a", "");
            Erase();
        }

        list.Clear();
        detail.Clear();
        var elapsed = Stopwatch.StartNew();
        for (var round = 0; round < WindowRounds && (round == 0 || elapsed.Elapsed < WindowLimit); round++)
        {
            foreach (var query in Queries)
            {
                for (var length = 1; length <= query.Length; length++)
                {
                    Type(query[(length - 1)..length], query[..length]);
                }

                Erase();
            }
        }

        window.Hide();
        return (list, detail);
    }

    private static bool Report(string title, List<(string Query, double Time)> samples, double? target)
    {
        var times = samples.Select(s => s.Time).Order().ToList();
        var passed = target is null || At(times, 0.95) <= target;
        var verdict = target is null ? "Sem alvo definido" : $"Alvo p95 {target} ms: {(passed ? "cumprido" : "NÃO cumprido")}";
        Console.WriteLine($"{title}: {times.Count} amostras, p50 {At(times, 0.5):0.0} ms, p95 {At(times, 0.95):0.0} ms, pior {times[^1]:0.0} ms. {verdict}");

        // Outro programa usando o processador atrasa algumas rodadas, quase nunca todas. Não entra no alvo.
        var best = samples.GroupBy(s => s.Query).Select(g => g.Min(s => s.Time)).Order().ToList();
        Console.WriteLine($"  Melhor rodada de cada consulta: p50 {At(best, 0.5):0.0} ms, p95 {At(best, 0.95):0.0} ms, pior {best[^1]:0.0} ms");
        var slowest = samples.GroupBy(s => s.Query).Select(g => (Query: g.Key, Time: g.Average(s => s.Time))).OrderByDescending(g => g.Time).Take(6);
        Console.WriteLine($"  Mais lentas, em média: {string.Join("; ", slowest.Select(s => $"“{s.Query}” {s.Time:0} ms"))}");
        return passed;

        static double At(List<double> times, double share) => times[Math.Min(times.Count - 1, (int)(times.Count * share))];
    }

    private static string Processor() =>
        Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null)?.ToString()?.Trim() ?? "Processador não identificado";

    /// <summary>Receitas inventadas, sempre as mesmas, com título, termos e código em proporção parecida com a do catálogo.</summary>
    private static class Corpus
    {
        private static readonly (string Title, string Alias, string Function)[] Actions =
        [
            ("Ler", "carregar", "read"), ("Contar", "quantidade de", "count"), ("Agrupar", "somar por grupo", "groupBy"), ("Filtrar", "selecionar linhas", "where"),
            ("Juntar", "cruzar", "join"), ("Comparar", "diferença entre", "exceptAll"), ("Converter", "mudar tipo", "cast"), ("Separar", "quebrar texto", "split"),
            ("Ordenar", "classificar", "orderBy"), ("Calcular", "percentual de", "percent_rank"), ("Renomear", "trocar nome", "withColumnRenamed"), ("Explodir", "abrir lista", "explode"),
            ("Normalizar", "limpar texto", "regexp_replace"), ("Mascarar", "anonimizar", "sha2"), ("Particionar", "dividir em partes", "repartition"), ("Acumular", "soma acumulada", "sum_over"),
            ("Preencher", "valor padrão", "coalesce"), ("Amostrar", "pegar amostra", "sample"), ("Validar", "conferir", "expr"), ("Arredondar", "casas decimais", "round"),
        ];

        private static readonly string[] Subjects =
        [
            "pedidos", "clientes", "vendas", "produtos", "estoques", "notas", "pagamentos", "devoluções", "entregas", "fornecedores", "lojas", "contratos", "sensores",
            "acessos", "campanhas", "carteiras", "cobranças", "rotas", "turmas", "matrículas", "exames", "leituras", "chamados", "visitas", "reservas",
        ];

        private static readonly string[] Conditions = ["por mês", "por loja", "por região", "sem nulos", "no último dia", "com janela móvel", "em lote", "por chave composta", "com desempate", "por semana"];

        public static void Write(string folder, int count)
        {
            Directory.CreateDirectory(folder);
            var combinations = Actions.Length * Subjects.Length * Conditions.Length;
            for (var i = 0; i < count; i++)
            {
                // O passo 7 não divide o total, então as combinações não se repetem e saem misturadas.
                var n = i * 7 % combinations;
                var action = Actions[n % Actions.Length];
                var subject = Subjects[n / Actions.Length % Subjects.Length];
                var condition = Conditions[n / (Actions.Length * Subjects.Length)];
                var python = $$$"""
                    from pyspark.sql import functions as F

                    resultado_{{{i}}} = (
                        spark.table({{tabela|sparkTablePy}})
                        .{{{action.Function}}}({{colunas|pyColumns}})
                        .withColumn("indice_{{{i % 90}}}", F.lit({{{i}}}))
                        .where(F.col("situacao_{{{i % 40}}}").isNotNull())
                    )
                    """;
                var sql = $$$"""
                    SELECT {{colunas|sparkColumns}}, {{{action.Function}}}(valor_{{{i % 60}}}) AS resultado_{{{i}}}
                    FROM {{tabela|sparkTable}}
                    WHERE situacao_{{{i % 40}}} IS NOT NULL
                    """;
                var recipe = new
                {
                    schemaVersion = 1,
                    id = $"pessoal.sintetica{i:0000}",
                    revision = 1,
                    title = $"{action.Title} {subject} {condition}",
                    summary = $"{action.Title} os dados de {subject} {condition} e devolver uma linha por resultado.",
                    category = "sintética",
                    aliases = new[] { $"{action.Alias} {subject}", $"{action.Function} {subject}", $"{subject} {condition}" },
                    tags = new[] { subject, action.Function },
                    effect = "read",
                    parameters = new object[]
                    {
                        new { id = "tabela", label = "Tabela", type = "table", required = true, example = "bronze.pedidos" },
                        new { id = "colunas", label = "Colunas", type = "columns", required = true, example = "loja_id, pedido_id" },
                    },
                    variants = new object[]
                    {
                        new { output = "pyspark", targets = new[] { "fabric.notebook", "databricks.notebook" }, template = python },
                        new { output = "spark-sql", targets = new[] { "fabric.notebook", "databricks.notebook" }, template = sql },
                    },
                };
                File.WriteAllText(Path.Combine(folder, $"{recipe.id}.json"), JsonSerializer.Serialize(recipe));
            }
        }
    }
}
