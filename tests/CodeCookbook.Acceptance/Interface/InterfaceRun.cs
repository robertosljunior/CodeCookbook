using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

namespace CodeCookbook.Acceptance.Interface;

/// <summary>
/// Percorre o roteiro de aceitação no executável real, com atalho global, teclado, foco, bandeja, área de
/// transferência e arquivos. Os nomes de tabela e coluna são fictícios. Nenhum código copiado é executado.
/// </summary>
internal sealed partial class InterfaceRun : IDisposable
{
    private static readonly ushort[] DefaultHotkey = [Keyboard.Control, Keyboard.Alt, Keyboard.Space];
    private static readonly ushort[] OtherHotkey = [Keyboard.Control, Keyboard.Shift, Keyboard.F11];

    private readonly string evidence;
    private readonly ClipboardKeeper clipboard = new();
    private readonly AppUnderTest app;
    private readonly Notebook notebook = new();
    private readonly Keyboard keyboard;
    private readonly List<string> failures = [];
    private readonly List<double> openings = [];
    private readonly HashSet<string> typed = new(StringComparer.Ordinal);
    private ushort[] hotkey = DefaultHotkey;
    private Ui palette = null!;
    private int passed;
    private int skipped;
    private int photos;

    private InterfaceRun(string package, string evidence)
    {
        this.evidence = evidence;
        app = new AppUnderTest(package);
        keyboard = new Keyboard(() => [(uint)Environment.ProcessId, app.ProcessId]);
    }

    public static int Run(string package, string evidence)
    {
        if (!File.Exists(Path.Combine(package, "CodeCookbook.exe")))
        {
            Console.Error.WriteLine($"CodeCookbook.exe não está em {package}");
            return 2;
        }

        if (AppUnderTest.IsAnotherInstanceRunning())
        {
            Console.Error.WriteLine("Há um CodeCookbook aberto nesta sessão. Saia dele pela bandeja e execute de novo.");
            return 2;
        }

        Directory.CreateDirectory(evidence);
        WaitForIdle();
        var before = Win32.GetForegroundWindow();
        using var run = new InterfaceRun(package, evidence);
        try
        {
            return run.All();
        }
        finally
        {
            run.app.Dispose();
            Keyboard.BringToFront(before);
        }
    }

    public void Dispose()
    {
        notebook.Dispose();
        clipboard.Dispose();
    }

    /// <summary>Não disputa o teclado com quem está digitando. Espera uma pausa curta antes de começar.</summary>
    private static void WaitForIdle()
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(90))
        {
            var info = new Win32.LastInputInfo { Size = (uint)Marshal.SizeOf<Win32.LastInputInfo>() };
            if (!Win32.GetLastInputInfo(ref info) || unchecked((uint)Environment.TickCount - info.Time) > 4000)
            {
                return;
            }

            Thread.Sleep(250);
        }

        Console.WriteLine("Computador em uso. O teste começou mesmo assim e pode ser interrompido por outra janela.");
    }

    private int All()
    {
        var total = Stopwatch.StartNew();
        Step("Primeira abertura mostra a busca com o atalho", FirstRun);
        Step("A1 · Atalho, digitação imediata e A2 · cópia com um Enter", QuickCopy);
        Step("A1 · Segunda execução usa a mesma instância", SecondInstance);
        Step("A3 · Chave composta com troca de linguagem", CompositeKey);
        Step("Percurso 2 · Pergunta em português e colunas coladas do Excel", ExcelPaste);
        Step("A4 · Filtros por menu e equivalência inexistente", Filters);
        Step("A5 · MERGE bloqueado, revisado e copiado só a pedido", Merge);
        Step("A8 · Área de transferência ocupada", BusyClipboard);
        Step("Navegação só pelo teclado, com nome para leitor de tela", KeyboardPath);
        Step("Clicar fora oculta, mas preserva campos preenchidos", ClickOutside);
        Step("Percurso 3 · Criar, buscar, duplicar e parametrizar", PersonalRecipe);
        Step("Favorito, recentes e preferências", Preferences);
        Step("Monitor secundário e escala", SecondMonitor);
        Step("Tempo do atalho até a busca em foco", OpeningTimes);
        Step("Sem conexões de rede", NoNetwork);
        Step("Bandeja: itens do menu, Sair com rascunho, atalho e processo liberados", TrayMenu);
        Step("A6 · Nada do que foi digitado fica em disco", Privacy);
        Step("A7 · Pasta movida mantém atalho, receita e favorito", MovedFolder);
        Step("A8 · JSON ilegível não impede o uso nem é alterado", DamagedFiles);
        Step("Atalho em uso por outro programa", HotkeyConflict);
        Step("A10 · Atualização com a pasta data", Update);

        Console.WriteLine();
        Console.WriteLine($"{passed} aprovados, {failures.Count} com falha, {skipped} não executados, {total.Elapsed.TotalSeconds:F0} s");
        foreach (var failure in failures)
        {
            Console.WriteLine($"  {failure}");
        }

        return failures.Count == 0 ? 0 : 1;
    }

    // ---------------------------------------------------------------- roteiro

    private void FirstRun()
    {
        True(!Directory.Exists(app.DataPath), "o pacote não traz a pasta data");
        var watch = Stopwatch.StartNew();
        app.Start();
        palette = app.Window("Paleta", 20_000);
        palette.WaitFocus("Busca", 5000);
        Note($"do início do processo até a busca em foco: {watch.ElapsedMilliseconds} ms");
        True(palette.Shows("BoasVindas"), "a faixa de boas-vindas aparece");
        Equal(3, palette.Results.Count, "tarefas sugeridas");
        True(Directory.Exists(app.DataPath), "a pasta data foi criada ao lado do executável");
        Photo(palette, "primeira-abertura");
    }

    private void QuickCopy()
    {
        notebook.Use();
        Until.True(() => !palette.IsOnScreen, 1500, "a paleta se ocultar ao clicar fora");
        keyboard.Press(hotkey);

        // Ritmo de quem digita rápido: a primeira letra 90 ms depois do atalho e as outras a cada 45 ms.
        Thread.Sleep(90);
        Type("versao spark", pause: 45);
        Equal("", notebook.Text, "letras que foram parar no editor");
        Until.True(() => palette.Text("Busca") == "versao spark", 1000, "a busca receber todas as letras");
        Equal("spark.version", palette.Code("Previa"), "prévia");
        Equal("Célula PySpark (%%pyspark)", palette.Text("OndeColar"), "onde colar");
        Photo(palette, "versao-spark");

        keyboard.Press(Keyboard.Enter);
        Until.True(() => !palette.IsOnScreen, 1500, "a paleta se ocultar após a cópia");
        Until.True(() => notebook.IsForeground, 1500, "o foco voltar ao editor");
        var toast = app.Window("Confirmacao", 1500);
        Equal("Copiado · PySpark", toast.Text("ConfirmacaoTitulo"), "confirmação");
        Photo(toast, "confirmacao");
        Copied("spark.version");
        keyboard.Press(Keyboard.Control, (ushort)'V');
        Until.True(() => notebook.Text == "spark.version", 1000, "o editor receber o código colado");
        True(app.ProcessId != 0, "o aplicativo continua na bandeja");
    }

    private void SecondInstance()
    {
        notebook.Use();
        var second = app.Launch();
        True(second.WaitForExit(8000), "a segunda execução termina sozinha");
        Equal(0, second.ExitCode, "código de saída da segunda execução");
        Until.True(() => palette.IsOnScreen, 2000, "a paleta da primeira instância abrir");
        Equal(1, Process.GetProcessesByName("CodeCookbook").Count(p => p.SessionId == Process.GetCurrentProcess().SessionId), "processos abertos");
    }

    private void CompositeKey()
    {
        var expected = ReferenceOutputs();
        Open();
        Type("duplicdas");
        WaitText("TituloReceita", "Encontrar chaves duplicadas");
        keyboard.Press(Keyboard.Enter);
        palette.WaitFocus("Campo.tabela");
        Type("bronze.pedidos");
        keyboard.Press(Keyboard.Tab);
        palette.WaitFocus("Campo.chaves");
        Type("loja_id, pedido_id");
        foreach (var output in new[] { "pyspark", "spark-sql", "python-sql" })
        {
            WaitCode("Previa", expected[output], $"prévia em {output}");
            Equal("bronze.pedidos", palette.Text("Campo.tabela"), $"tabela em {output}");
            Equal("loja_id, pedido_id", palette.Text("Campo.chaves"), $"chaves em {output}");
            keyboard.Press(Keyboard.Control, Keyboard.Tab);
        }

        // A quarta aba existe sem filtro de destino e usa outra forma de citar nomes.
        WaitCode("Previa", expected["tsql"], "prévia em T-SQL");
        keyboard.Press(Keyboard.Control, Keyboard.Tab);
        WaitCode("Previa", expected["pyspark"], "volta ao PySpark");
        Photo(palette, "duplicadas");
        CopyWithKeyboard(expected["pyspark"]);
        keyboard.Press(Keyboard.Control, (ushort)'V');
        Until.True(() => Ui.Lines(notebook.Text) == expected["pyspark"], 1000, "o editor receber o código com a mesma indentação");
    }

    private void ExcelPaste()
    {
        Open();
        Type("quais pedidos aparecem duas vezes");
        WaitText("TituloReceita", "Encontrar chaves duplicadas");
        keyboard.Press(Keyboard.Tab);
        palette.WaitFocus("Campo.tabela");
        Type("bronze.pedidos");
        keyboard.Press(Keyboard.Enter);
        palette.WaitFocus("Campo.chaves");
        ClipboardKeeper.Put("loja_id\tpedido_id\r\n");
        keyboard.Press(Keyboard.Control, (ushort)'V');
        WaitCode("Previa", ReferenceOutputs()["pyspark"], "prévia com colunas coladas");
        keyboard.Press(Keyboard.Enter);
        palette.WaitFocus("AcaoPrincipal");
        keyboard.Press(Keyboard.Escape);
        palette.WaitFocus("Busca");
        Hide();
    }

    private void Filters()
    {
        Open();
        Type("parquet");
        ChooseInMenu("FiltroDestino", "Databricks");
        ChooseInMenu("FiltroLinguagem", "Scala");
        WaitText("TituloReceita", "Ler arquivos Parquet");
        True(palette.Results[0].StartsWith("Ler arquivos Parquet, Scala", StringComparison.Ordinal), "o primeiro resultado é a leitura em Scala");
        Photo(palette, "databricks-scala");
        palette.Press("LimparFiltros");
        Until.True(() => palette.Find("LimparFiltros") is null || !palette.Shows("LimparFiltros"), 1000, "os filtros saírem");
        Equal("parquet", palette.Text("Busca"), "consulta preservada");

        ChooseInMenu("FiltroDestino", "Endpoint SQL");
        Until.True(() => palette.Shows("SemResultadoTitulo"), 1500, "a explicação da lista vazia");
        True(!palette.Shows("Previa"), "nenhuma equivalência em T-SQL é mostrada");
        Photo(palette, "sem-equivalencia");
        palette.Press("Acao.Limpar filtros");
        WaitText("TituloReceita", "Ler arquivos Parquet");
        Equal("parquet", palette.Text("Busca"), "consulta preservada depois de limpar");
        Hide();
    }

    private void Merge()
    {
        Open();
        ClipboardKeeper.Put("conteúdo anterior do teste");
        Type("upsert");
        WaitText("TituloReceita", "Atualizar e inserir por chave no Delta");
        keyboard.Press(Keyboard.Enter);
        palette.WaitFocus("Campo.origem");
        Type("curado.pedidos");
        keyboard.Press(Keyboard.Tab);
        Type("curado.pedidos");
        keyboard.Press(Keyboard.Tab);
        Type("loja_id, pedido_id");
        keyboard.Press(Keyboard.Tab);
        Type("status, total");
        keyboard.Press(Keyboard.Control, Keyboard.Enter);
        Until.True(() => !palette.Shows("Revisao") && FieldProblems().Count > 0, 1500, "a mesma origem e destino serem recusados");
        Copied("conteúdo anterior do teste");
        Photo(palette, "merge-bloqueado");

        FocusField("Campo.origem");
        keyboard.Press(Keyboard.Control, (ushort)'A');
        Type("stg.pedidos");

        // Segurar as teclas abre a revisão, mas não pode atravessá-la.
        keyboard.Hold(12, Keyboard.Control, Keyboard.Enter);
        Until.True(() => palette.Shows("PreviaEscrita"), 2000, "a revisão abrir");
        Thread.Sleep(150);
        Copied("conteúdo anterior do teste");
        True(palette.IsOnScreen, "a paleta continua aberta na revisão");
        Photo(palette, "merge-revisao");

        var diagnostic = palette.Code("PreviaDiagnostico");
        True(!diagnostic.Contains("MERGE", StringComparison.OrdinalIgnoreCase), "o diagnóstico não escreve");
        palette.Press("CopiarDiagnostico");
        Until.True(() => palette.Text("Situacao").StartsWith("Diagnóstico copiado", StringComparison.Ordinal), 1500, "o aviso de diagnóstico copiado");
        Copied(diagnostic);

        var write = palette.Code("PreviaEscrita");
        True(write.Contains("MERGE INTO `curado`.`pedidos`", StringComparison.Ordinal), "a escrita usa o destino informado");
        CopyWithKeyboard(write);
    }

    private void BusyClipboard()
    {
        Open();
        Type("duplicadas");
        keyboard.Press(Keyboard.Enter);
        palette.WaitFocus("Campo.tabela");
        Type("bronze.pedidos");
        keyboard.Press(Keyboard.Tab);
        Type("loja_id, pedido_id");
        var code = palette.Code("Previa");
        using (ClipboardKeeper.Block())
        {
            keyboard.Press(Keyboard.Control, Keyboard.Enter);
            Until.True(() => palette.Shows("AcaoSituacao"), 3000, "a ação Tentar novamente");
        }

        Equal("bronze.pedidos", palette.Text("Campo.tabela"), "tabela preservada");
        Equal("loja_id, pedido_id", palette.Text("Campo.chaves"), "chaves preservadas");
        Photo(palette, "copia-ocupada");
        palette.Press("AcaoSituacao");
        Until.True(() => !palette.IsOnScreen, 2000, "a nova tentativa copiar e ocultar");
        Copied(code);
    }

    private void KeyboardPath()
    {
        Open();
        var visited = new List<string>();
        var unnamed = new List<string>();
        for (var i = 0; i < 40; i++)
        {
            keyboard.Press(Keyboard.Tab);
            Thread.Sleep(25);
            var (id, name) = Ui.Focused;
            if (visited.Count > 0 && id == visited[0])
            {
                break;
            }

            visited.Add(id);
            if (string.IsNullOrWhiteSpace(name))
            {
                unnamed.Add(id);
            }

            if (id == "AcaoPrincipal")
            {
                // O contorno de foco é conferido a olho nesta foto.
                Photo(palette, "foco-no-botao");
            }
        }

        Note($"ordem do Tab: {string.Join(" → ", visited.Select(v => v.Length == 0 ? "(sem nome)" : v))}");
        True(!visited.Contains(""), "todo controle alcançado pelo Tab tem identificação");
        Equal("", string.Join(", ", unnamed), "controles sem nome para o leitor de tela");
        foreach (var id in new[] { "Busca", "FiltroDestino", "AcaoPrincipal", "Preferencia", "NovaReceita" })
        {
            True(visited.Contains(id), $"{id} é alcançado pelo Tab");
        }

        keyboard.Press(Keyboard.Control, (ushort)'K');
        palette.WaitFocus("Busca");

        // A lista inicial depende do que já foi copiado, então a ordem esperada vem dela mesma.
        var first = palette.Text("TituloReceita");
        keyboard.Press(Keyboard.Down);
        Until.True(() => palette.Text("TituloReceita") != first, 1500, "a seta para baixo mudar a receita");
        palette.WaitFocus("Busca");
        keyboard.Press(Keyboard.Up);
        WaitText("TituloReceita", first);
        keyboard.Press(Keyboard.Escape);
        Until.True(() => !palette.IsOnScreen, 1500, "Esc ocultar a paleta");
    }

    private void ClickOutside()
    {
        Open();
        Type("duplicadas");
        keyboard.Press(Keyboard.Enter);
        palette.WaitFocus("Campo.tabela");
        Type("bronze.pedidos");
        notebook.Use();
        Thread.Sleep(300);
        True(palette.IsOnScreen, "a paleta com campos preenchidos continua visível");
        keyboard.Press(hotkey);
        Until.True(() => Win32.GetForegroundWindow() == palette.Handle, 1500, "o atalho voltar à paleta aberta");
        Equal("bronze.pedidos", palette.Text("Campo.tabela"), "campo preservado");
        keyboard.Press(Keyboard.Control, (ushort)'K');
        palette.WaitFocus("Busca");
        keyboard.Press(Keyboard.Escape);
        Until.True(() => !palette.IsOnScreen, 1500, "Esc ocultar");
        Open();
        Equal("", palette.Text("Busca"), "consulta vazia ao reabrir");
        Type("duplicadas");
        WaitText("TituloReceita", "Encontrar chaves duplicadas");
        Equal("", palette.Text("Campo.tabela"), "rascunho descartado ao reabrir");
        Hide();
    }

    private void Hide()
    {
        palette.Press("Ocultar");
        Until.True(() => !palette.IsOnScreen, 1500, "a paleta se ocultar");
    }

    // ---------------------------------------------------------------- apoio

    private void Step(string name, Action body)
    {
        if (app.HasCrashed)
        {
            failures.Add($"{name}: não executado, o aplicativo encerrou sozinho antes");
            return;
        }

        var watch = Stopwatch.StartNew();
        try
        {
            body();
            passed++;
            Console.WriteLine($"ok      {name} ({watch.ElapsedMilliseconds} ms)");
        }
        catch (SkippedException ex)
        {
            skipped++;
            Console.WriteLine($"pulado  {name}: {ex.Message}");
        }
        catch (Exception ex) when (ex is CheckFailedException or FocusLostException or ElementNotAvailableException
            or ElementNotEnabledException or InvalidOperationException or TimeoutException or COMException or IOException or Win32Exception)
        {
            failures.Add($"{name}: {ex.Message}");
            Console.WriteLine($"FALHA   {name} ({watch.ElapsedMilliseconds} ms)\n        {ex.Message}");
            PhotoOfFailure();
            Recover();
        }
    }

    private void Recover()
    {
        try
        {
            foreach (var id in new[] { "Editor", "JanelaPreferencias" })
            {
                if (app.FindWindow(id) is { } window)
                {
                    ((WindowPattern)AutomationElement.FromHandle(window.Handle).GetCurrentPattern(WindowPattern.Pattern)).Close();
                    Thread.Sleep(200);
                    if (window.Find("Editor.Pergunta.Alternativa") is { } discard)
                    {
                        Ui.Press(discard);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ElementNotAvailableException or COMException)
        {
            Console.WriteLine($"        recuperação: {ex.Message}");
        }
    }

    /// <summary>Começa do editor do teste com a paleta fechada e usa o atalho, como no uso diário.</summary>
    private void Open()
    {
        if (palette.IsOnScreen)
        {
            Hide();
        }

        notebook.Use();
        keyboard.Press(hotkey);
        Until.True(() => palette.IsOnScreen && Win32.GetForegroundWindow() == palette.Handle, 2500, "a paleta abrir pelo atalho");
        palette.WaitFocus("Busca");
    }

    private void Type(string text, int pause = 0)
    {
        typed.Add(text);
        keyboard.Type(text, pause);
    }

    private void CopyWithKeyboard(string expected)
    {
        keyboard.Press(Keyboard.Control, Keyboard.Enter);
        Until.True(() => !palette.IsOnScreen, 2000, "a paleta se ocultar após a cópia");
        Until.True(() => notebook.IsForeground, 1500, "o foco voltar ao editor");
        Copied(expected);
    }

    private void ChooseInMenu(string pill, string option)
    {
        palette.Press(pill);
        palette.Press($"Opcao.{option}");
        keyboard.Press(Keyboard.Escape);
        Until.True(() => palette.Focuses(pill), 1500, $"o foco voltar a {pill} (está em {Ui.FocusedId})");
    }

    private void FocusField(string id)
    {
        palette.Get(id).SetFocus();
        palette.WaitFocus(id);
    }

    private List<string> FieldProblems() =>
        [.. AutomationElement.FromHandle(palette.Handle)
            .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
            .Cast<AutomationElement>()
            .Select(e => e.Current.Name)
            .Where(n => n.Contains("precisam ser diferentes", StringComparison.Ordinal) || n.Contains("mesma tabela", StringComparison.OrdinalIgnoreCase))];

    private void WaitText(string id, string expected) =>
        Until.True(() => palette.Find(id) is { } element && Ui.TextOf(element) == expected, 2000, $"{id} mostrar “{expected}”");

    private void WaitCode(string id, string expected, string what)
    {
        try
        {
            Until.True(() => palette.Find(id) is not null && palette.Code(id) == expected, 2000, what);
        }
        catch (CheckFailedException)
        {
            Equal(expected, palette.Code(id), what);
        }
    }

    private static Dictionary<string, string> ReferenceOutputs()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Workspace.RepositoryRoot(), "docs", "exemplos", "duplicadas.json")));
        return document.RootElement.GetProperty("checks")[0].GetProperty("expect").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
    }

    /// <summary>
    /// Compara sem mostrar o conteúdo: se a pessoa copiou algo durante o teste, o texto dela não vai para o relatório.
    /// </summary>
    private static void Copied(string expected)
    {
        var text = ClipboardKeeper.Text;
        if (text != expected.Replace("\n", "\r\n", StringComparison.Ordinal))
        {
            throw new CheckFailedException($"o texto copiado difere do esperado ({text.Length} caracteres em vez de {expected.Length})");
        }
    }

    private static void True(bool condition, string what)
    {
        if (!condition)
        {
            throw new CheckFailedException($"não confirmado: {what}");
        }
    }

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new CheckFailedException($"{what}: esperado “{expected}”, obtido “{actual}”");
        }
    }

    private static void Note(string text) => Console.WriteLine($"        {text}");

    private void Photo(Ui window, string name) => window.Capture(Path.Combine(evidence, $"{++photos:00}-{name}.png"));

    private void PhotoOfFailure()
    {
        foreach (var id in new[] { "Paleta", "Editor", "JanelaPreferencias" })
        {
            if (app.FindWindow(id) is { } window)
            {
                Photo(window, $"falha-{id}");
            }
        }
    }

    private static bool Contains(byte[] content, string text) =>
        content.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0 || content.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text)) >= 0;
}
