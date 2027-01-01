using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Automation;

namespace CodeCookbook.Acceptance.Interface;

/// <summary>Receitas pessoais, preferências, arquivos e ciclo de vida.</summary>
internal sealed partial class InterfaceRun
{
    private const string PersonalTitle = "Contar por filial";
    private const string PersonalCode = "filiais = {{\"norte\": 1}}\nvendas = spark.table(\"bronze.vendas\")\npor_filial = vendas.groupBy(\"filial\").count()";

    private void PersonalRecipe()
    {
        Open();
        keyboard.Press(Keyboard.Control, (ushort)'N');
        var editor = app.Window("Editor");
        editor.WaitFocus("Editor.Titulo");
        True(!palette.IsOnScreen, "a paleta sai de cena enquanto o editor está aberto");
        keyboard.Type(PersonalTitle);
        keyboard.Press(Keyboard.Tab);
        keyboard.Press(Keyboard.Tab);
        editor.WaitFocus("Editor.Codigo");
        ClipboardKeeper.Put(PersonalCode.Replace("\n", "\r\n", StringComparison.Ordinal));
        keyboard.Press(Keyboard.Control, (ushort)'V');
        Until.True(() => editor.Code("Editor.Codigo") == PersonalCode, 1000, "o código colado aparecer");
        Photo(editor, "editor");
        keyboard.Press(Keyboard.Control, (ushort)'S');
        Until.True(() => palette.IsOnScreen, 3000, "a paleta voltar depois de salvar");
        WaitText("TituloReceita", PersonalTitle);
        var original = Directory.GetFiles(app.RecipesPath, "*.json").Single();
        var fingerprint = Hash(original);

        // Buscar pelo título imediatamente e copiar o código literal, com as chaves duplas intactas.
        Open();
        keyboard.Type("filial");
        WaitText("TituloReceita", PersonalTitle);
        keyboard.Press(Keyboard.Enter);
        Until.True(() => !palette.IsOnScreen, 2000, "a receita pessoal ser copiada");
        Copied(PersonalCode);

        Open();
        keyboard.Type("filial");
        WaitText("TituloReceita", PersonalTitle);
        palette.Press("DuplicarReceita");
        editor = app.Window("Editor");
        editor.SelectText("Editor.Codigo", "bronze.vendas");
        keyboard.Press(Keyboard.Control, (ushort)'P');
        editor.WaitFocus("Editor.NomeCampo");
        keyboard.Press(Keyboard.Control, (ushort)'A');
        keyboard.Type("Tabela");
        Photo(editor, "parametrizar");
        keyboard.Press(Keyboard.Enter);
        Until.True(() => editor.Code("Editor.Codigo").Contains("{{tabela|", StringComparison.Ordinal), 1500, "o campo entrar no código");
        Until.True(() => editor.Code("Editor.Resultado") == PersonalCode, 1500, "o resultado com o exemplo ser igual ao original");
        keyboard.Press(Keyboard.Control, (ushort)'S');
        Until.True(() => palette.IsOnScreen, 3000, "a paleta voltar depois de salvar a cópia");
        WaitText("TituloReceita", PersonalTitle + " (cópia)");
        Equal(2, Directory.GetFiles(app.RecipesPath, "*.json").Length, "arquivos de receitas pessoais");
        Equal(fingerprint, Hash(original), "arquivo da receita original");

        FocusField("Campo.tabela");
        Type("prata.vendas");
        WaitCode("Previa", PersonalCode.Replace("bronze.vendas", "prata.vendas", StringComparison.Ordinal), "prévia da cópia parametrizada");
        Photo(palette, "receita-pessoal");
        CopyWithKeyboard(PersonalCode.Replace("bronze.vendas", "prata.vendas", StringComparison.Ordinal));

        // Fechar com mudanças pergunta antes. Voltar mantém o texto e Descartar não grava.
        Open();
        keyboard.Press(Keyboard.Control, (ushort)'N');
        editor = app.Window("Editor");
        editor.WaitFocus("Editor.Titulo");
        keyboard.Type("Rascunho");
        keyboard.Press(Keyboard.Escape);
        editor.Get("Editor.Pergunta.Voltar");
        Photo(editor, "salvar-antes-de-fechar");
        keyboard.Press(Keyboard.Escape);
        Until.True(() => editor.Find("Editor.Pergunta.Voltar") is null || !editor.Shows("Editor.Pergunta.Voltar"), 1000, "a pergunta sair");
        Equal("Rascunho", editor.Text("Editor.Titulo"), "título preservado");
        keyboard.Press(Keyboard.Escape);
        editor.Press("Editor.Pergunta.Alternativa");
        Until.True(() => app.FindWindow("Editor") is null, 1500, "o editor fechar ao descartar");
        Equal(2, Directory.GetFiles(app.RecipesPath, "*.json").Length, "nenhum rascunho gravado");
    }

    private void Preferences()
    {
        Open();
        keyboard.Type("filial");
        WaitText("TituloReceita", PersonalTitle);
        keyboard.Press(Keyboard.Control, (ushort)'D');
        WaitText("Situacao", "Adicionada aos favoritos.");
        Open();
        True(palette.Results[0].StartsWith(PersonalTitle, StringComparison.Ordinal), "o favorito aparece primeiro em repouso");
        Equal(palette.Results.Count, palette.Results.Distinct().Count(), "itens sem repetição entre favoritos e recentes");
        Photo(palette, "favoritos-e-recentes");

        palette.Press("Preferencias");
        var window = app.Window("JanelaPreferencias");
        window.WaitFocus("Atalho");
        keyboard.Press(Keyboard.Enter);
        Thread.Sleep(80);
        keyboard.Press(OtherHotkey);
        Until.True(() => window.Get("Atalho").Current.Name.Contains("Ctrl + Shift + F12", StringComparison.Ordinal), 1500, "o novo atalho valer");
        window.Press("Opcao.Claro");
        Thread.Sleep(150);
        Photo(window, "preferencias-claro");
        window.Press("Opcao.Igual ao Windows");
        keyboard.Press(Keyboard.Escape);
        Until.True(() => app.FindWindow("JanelaPreferencias") is null, 1500, "Esc fechar as preferências");

        hotkey = OtherHotkey;
        Open();
        Hide();
        True(TryRegister(Keyboard.Control, Keyboard.Alt, Keyboard.Space), "o atalho anterior foi liberado");
    }

    private void SecondMonitor()
    {
        var screens = Monitors.All();
        if (screens.Count < 2)
        {
            Note("só há um monitor; cenário não executado");
            return;
        }

        foreach (var screen in screens)
        {
            notebook.MoveTo(screen);
            Open();
            True(Win32.GetWindowRect(palette.Handle, out var bounds), "posição da paleta");
            var (x, y) = ((bounds.Left + bounds.Right) / 2, (bounds.Top + bounds.Bottom) / 2);
            Note($"monitor {screen.Scale:P0}: paleta em {bounds.Left},{bounds.Top} com {bounds.Right - bounds.Left}×{bounds.Bottom - bounds.Top}");
            True(x > screen.Work.Left && x < screen.Work.Right && y > screen.Work.Top && y < screen.Work.Bottom, "a paleta abre no monitor da janela em uso");
            True(bounds.Left >= screen.Work.Left && bounds.Right <= screen.Work.Right && bounds.Top >= screen.Work.Top && bounds.Bottom <= screen.Work.Bottom, "a paleta cabe na área útil");
            keyboard.Type("duplicadas");
            WaitText("TituloReceita", "Encontrar chaves duplicadas");
            Photo(palette, $"monitor-{screen.Scale * 100:F0}");
            Hide();
        }

        notebook.MoveTo(screens[0]);
    }

    private void OpeningTimes()
    {
        for (var i = 0; i < 24; i++)
        {
            notebook.Use();
            var watch = Stopwatch.StartNew();
            keyboard.Press(hotkey);
            while (!(Win32.GetForegroundWindow() == palette.Handle && palette.IsOnScreen))
            {
                if (watch.ElapsedMilliseconds > 3000)
                {
                    throw new CheckFailedException("a paleta não abriu pelo atalho");
                }

                Thread.SpinWait(200);
            }

            var visible = watch.Elapsed.TotalMilliseconds;
            palette.WaitFocus("Busca");
            openings.Add(visible);
            keyboard.Press(Keyboard.Escape);
            Until.True(() => !palette.IsOnScreen, 1500, "Esc ocultar");
        }

        openings.Sort();
        Note($"{openings.Count} aberturas: mediana {At(0.5):F0} ms, p95 {At(0.95):F0} ms, pior {openings[^1]:F0} ms");

        double At(double quantile) => openings[(int)Math.Ceiling(quantile * openings.Count) - 1];
    }

    private void NoNetwork()
    {
        app.Process.Refresh();
        var modules = app.Process.Modules.Cast<ProcessModule>().Select(m => m.ModuleName).ToList();

        // O WPF carrega System.Net.Requests e WebClient para abrir recursos internos (pack://). Essas
        // bibliotecas não abrem conexões. Para isso seriam necessárias as desta lista.
        string[] transport =
        [
            "System.Net.Sockets.dll", "System.Net.Http.dll", "System.Net.NameResolution.dll", "System.Net.Security.dll",
            "System.Net.Quic.dll", "System.Net.WebSockets.dll", "winhttp.dll", "wininet.dll",
        ];
        var loaded = modules.Where(m => transport.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList();
        Equal("", string.Join(", ", loaded), "bibliotecas que abrem conexões");
        Equal(0, Connections.CountOf(app.ProcessId), "conexões TCP ou UDP do processo");
        Note($"memória privada em repouso: {app.Process.PrivateMemorySize64 / 1048576.0:F0} MB; conjunto de trabalho: {app.Process.WorkingSet64 / 1048576.0:F0} MB");
    }

    private void ExitFromTray()
    {
        notebook.Use();
        app.Exit();
        Equal(0, app.Process.ExitCode, "código de saída");
        True(TryRegister([.. hotkey]), "o atalho foi liberado");
        True(!AppUnderTest.IsAnotherInstanceRunning(), "a instância única foi liberada");
    }

    private void Privacy()
    {
        var files = Directory.GetFiles(app.DataPath, "*", SearchOption.AllDirectories);
        Note($"arquivos em data: {string.Join(", ", files.Select(f => Path.GetRelativePath(app.DataPath, f)).Order())}");
        foreach (var file in files)
        {
            var content = File.ReadAllBytes(file);
            foreach (var text in typed.Append("prata.vendas").Append("spark.sql(").Append("groupBy(\"loja_id\""))
            {
                True(!Contains(content, text), $"{Path.GetFileName(file)} não guarda o que foi digitado ({text})");
            }
        }
    }

    private void MovedFolder()
    {
        app.MoveTo("Pasta nova ção");
        var started = Stopwatch.StartNew();
        app.Start();
        app.Window("Confirmacao", 15_000);
        Note($"reabertura até o aviso da bandeja: {started.ElapsedMilliseconds} ms");
        True(app.FindWindow("Paleta") is null, "a reabertura entra direto na bandeja");
        notebook.Use();
        keyboard.Press(hotkey);
        palette = app.Window("Paleta", 3000);
        palette.WaitFocus("Busca");
        True(palette.Results[0].StartsWith(PersonalTitle, StringComparison.Ordinal), "o favorito continua em primeiro");
        keyboard.Type("filial");
        WaitText("TituloReceita", PersonalTitle);
        Hide();
        app.Exit();
    }

    private void DamagedFiles()
    {
        var damaged = Path.Combine(app.RecipesPath, "anotacao.json");
        File.WriteAllText(damaged, "{ \"title\": \"quebrada\", ");
        var recent = Path.Combine(app.DataPath, "recent.json");
        File.WriteAllText(recent, "não é json");
        var (damagedHash, recentHash) = (Hash(damaged), Hash(recent));
        app.Start("--abrir");
        palette = app.Window("Paleta", 15_000);
        True(palette.Text("Aviso").Contains("2 arquivos", StringComparison.Ordinal), "o aviso informa dois arquivos");
        Photo(palette, "arquivos-ilegiveis");
        palette.WaitFocus("Busca");
        keyboard.Type("filial");
        WaitText("TituloReceita", PersonalTitle);
        Equal(damagedHash, Hash(damaged), "receita ilegível intacta");
        Equal(recentHash, Hash(recent), "recent.json intacto antes de uma nova cópia");

        // Uma nova cópia precisa gravar recentes. O arquivo ilegível é guardado antes de ser substituído.
        keyboard.Press(Keyboard.Enter);
        Until.True(() => !palette.IsOnScreen, 2000, "a cópia funcionar");
        Equal(recentHash, Hash(recent + ".ilegivel-1"), "cópia preservada do recent.json ilegível");
        True(File.ReadAllText(recent).Contains("\"ids\"", StringComparison.Ordinal), "recent.json novo");
        app.Exit();
        File.Delete(damaged);
    }

    private void HotkeyConflict()
    {
        using var other = new HotkeyOwner([.. hotkey]);
        app.Start();
        var toast = app.Window("Confirmacao", 15_000);
        True(toast.Text("ConfirmacaoTitulo").Contains("sem atalho", StringComparison.Ordinal), "o aviso informa que não há atalho");
        app.ClickTray(right: false);
        palette = app.Window("Paleta", 3000);
        True(palette.Text("Aviso").Contains("já está em uso", StringComparison.Ordinal), "o motivo aparece na paleta");
        Photo(palette, "atalho-em-uso");
        palette.Press("AcaoAviso");
        var window = app.Window("JanelaPreferencias");
        Photo(window, "escolher-atalho");
        Ui.Press(window.WaitName("Ctrl + Alt + Espaço"));
        Until.True(() => window.Get("Atalho").Current.Name.Contains("Ctrl + Alt + Espaço", StringComparison.Ordinal), 1500, "a alternativa valer");
        Keyboard.BringToFront(window.Handle);
        keyboard.Press(Keyboard.Escape);
        Until.True(() => app.FindWindow("JanelaPreferencias") is null, 1500, "as preferências fecharem");
        hotkey = DefaultHotkey;
        Open();
        True(!palette.Shows("Aviso"), "o aviso some depois da troca");
        Hide();
        app.Exit();
    }

    private void Update()
    {
        var old = app.Folder;
        var next = app.FolderNamed("CodeCookbook novo");
        app.CopyPackage(next);
        foreach (var file in Directory.GetFiles(Path.Combine(old, "data"), "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(next, Path.GetRelativePath(old, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        app.Use(next);
        app.Start("--abrir");
        palette = app.Window("Paleta", 15_000);
        palette.WaitFocus("Busca");
        True(palette.Results[0].StartsWith(PersonalTitle, StringComparison.Ordinal), "favorito migrado");
        keyboard.Type("filial");
        WaitText("TituloReceita", PersonalTitle);
        Hide();
        Open();
        Hide();
        True(Directory.Exists(Path.Combine(old, "data")), "a pasta antiga continua disponível");
        app.Exit();
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static bool TryRegister(params ushort[] keys)
    {
        using var owner = new HotkeyOwner(keys);
        return owner.IsRegistered;
    }
}
