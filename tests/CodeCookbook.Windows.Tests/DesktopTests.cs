using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows.Input;
using CodeCookbook.Testing;
using CodeCookbook.Windows.Controls;
using CodeCookbook.Windows.Desktop;

namespace CodeCookbook.Windows.Tests;

/// <summary>Atalho global, instância única, quebras de linha e colagem de listas.</summary>
public sealed class DesktopTests
{
    private const ModifierKeys Unusual = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift;

    [Theory]
    [InlineData("Ctrl+Alt+Space", "Ctrl + Alt + Espaço")]
    [InlineData("Ctrl+Shift+F11", "Ctrl + Shift + F11")]
    [InlineData("Alt+Shift+PageUp", "Alt + Shift + Page Up")]
    [InlineData("Alt+Shift+5", "Alt + Shift + 5")]
    [InlineData("F8", "F8")]
    public void Atalho_salvo_volta_igual_e_tem_rotulo_legivel(string id, string label)
    {
        var gesture = HotkeyGesture.Parse(id)!;
        Assert.Equal((id, label), (gesture.Id, gesture.Label));
        Assert.Equal(gesture, HotkeyGesture.Parse(gesture.Id));
        Assert.Null(gesture.Explain());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Meta+K")]
    [InlineData("Ctrl+LeftShift")]
    [InlineData("Ctrl+Nada")]
    [InlineData(null)]
    public void Atalho_ilegivel_nao_e_aceito(string? text) => Assert.Null(HotkeyGesture.Parse(text));

    [Theory]
    [InlineData("K", "ao menos Ctrl ou Alt")]
    [InlineData("Shift+K", "usado para digitar")]
    [InlineData("F12", "reservado pelo Windows")]
    [InlineData("Ctrl+Shift+F12", "reservado pelo Windows")]
    [InlineData("Win+5", "reservadas ao sistema")]
    [InlineData("Ctrl+Win+K", "reservadas ao sistema")]
    [InlineData("Ctrl+C", "já tem função")]
    public void Atalho_ruim_e_explicado(string id, string expected) =>
        Assert.Contains(expected, HotkeyGesture.Parse(id)!.Explain(), StringComparison.Ordinal);

    [Fact]
    public void Atalho_padrao_e_alternativas_podem_ser_registrados_e_nao_se_repetem()
    {
        HotkeyGesture[] offered = [HotkeyGesture.Default, .. HotkeyGesture.Alternatives];
        Assert.All(offered, gesture => Assert.Null(gesture.Explain()));
        Assert.Equal(offered.Length, offered.Distinct().Count());
    }

    [Fact]
    public void Conflito_mantem_o_atalho_anterior_e_a_troca_libera_o_antigo() => UiHost.Invoke(() =>
    {
        using var other = new GlobalHotkey();
        using var ours = new GlobalHotkey();
        var (first, taken, next) = (new HotkeyGesture(Unusual, Key.F9), new HotkeyGesture(Unusual, Key.F10), new HotkeyGesture(Unusual, Key.F11));
        Assert.Null(other.TryChange(taken));
        Assert.Null(ours.TryChange(first));

        Assert.Contains("já está em uso por outro programa", ours.TryChange(taken), StringComparison.Ordinal);
        Assert.Equal(first, ours.Current);
        Assert.False(ours.IsAvailable(taken));
        Assert.False(other.IsAvailable(first));

        Assert.Null(ours.TryChange(next));
        Assert.Equal(next, ours.Current);
        Assert.True(other.IsAvailable(first));
    });

    [Fact]
    public async Task Segunda_instancia_so_pede_para_abrir_a_primeira()
    {
        var name = $"CodeCookbook.teste.{Guid.NewGuid():N}";
        var opened = new SemaphoreSlim(0);
        using (var first = SingleInstance.Acquire(name))
        {
            Assert.True(first.IsFirst);
            using var second = SingleInstance.Acquire(name);
            Assert.False(second.IsFirst);
            Assert.False(second.RequestOpen(TimeSpan.FromMilliseconds(50)));

            first.Listen(() => opened.Release());
            Assert.True(await opened.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.True(second.RequestOpen(TimeSpan.FromSeconds(5)));
            Assert.True(await opened.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        }

        // O Windows só esquece o nome depois que a última espera termina, o que leva alguns milissegundos.
        // O aplicativo também insiste ao ser reaberto logo depois de sair.
        for (var attempt = 0; ; attempt++)
        {
            using var next = SingleInstance.Acquire(name);
            if (next.IsFirst)
            {
                break;
            }

            Assert.True(attempt < 40, "O nome da instância não foi liberado.");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Inicializacoes_simultaneas_deixam_so_uma_instancia()
    {
        var name = $"CodeCookbook.teste.{Guid.NewGuid():N}";
        using var ready = new ManualResetEventSlim();
        var starts = Enumerable.Range(0, 16).Select(_ => Task.Factory.StartNew(
            () =>
            {
                ready.Wait(TestContext.Current.CancellationToken);
                return SingleInstance.Acquire(name);
            },
            TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToList();
        ready.Set();
        var instances = await Task.WhenAll(starts);
        try
        {
            Assert.Single(instances, i => i.IsFirst);
        }
        finally
        {
            Array.ForEach(instances, i => i.Dispose());
        }
    }

    /// <summary>Um evento que esta conta só pode esperar equivale ao criado por quem abriu como administrador.</summary>
    [Fact]
    public void Instancia_aberta_como_administrador_e_percebida()
    {
        var name = $"CodeCookbook.teste.{Guid.NewGuid():N}";
        var security = new EventWaitHandleSecurity();
        security.AddAccessRule(new(WindowsIdentity.GetCurrent().User!, EventWaitHandleRights.Synchronize, AccessControlType.Allow));
        using var elevated = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, $@"Local\{name}.{Environment.UserName}.open", out _, security);
        Assert.Throws<UnauthorizedAccessException>(() => SingleInstance.Acquire(name));
    }

    [Theory]
    [InlineData("a\nb", "a\r\nb")]
    [InlineData("a\r\nb", "a\r\nb")]
    [InlineData("a\n\nb\n", "a\r\n\r\nb\r\n")]
    [InlineData("sem quebra", "sem quebra")]
    public void Copia_usa_quebras_de_linha_do_Windows(string text, string expected) =>
        Assert.Equal(expected, ClipboardWriter.ToWindowsLineBreaks(text));

    [Theory]
    [InlineData("loja_id\tpedido_id\r\n", "loja_id, pedido_id")]
    [InlineData("loja_id\r\npedido_id\r\n", "loja_id, pedido_id")]
    [InlineData("loja_id\n\npedido_id", "loja_id, , pedido_id")]
    [InlineData("loja_id\t\r\n", "loja_id, ")]
    public void Lista_colada_vira_virgulas_sem_esconder_separador_sobrando(string pasted, string expected) =>
        Assert.Equal(expected, Field.ListFromClipboard(pasted));
}
