using System.Windows.Input;
using CodeCookbook.Testing;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Preferences;

namespace CodeCookbook.Windows.Tests;

/// <summary>O que a janela de preferências informa e grava.</summary>
public sealed class PreferencesTests : IDisposable
{
    private readonly TemporaryApp app = new();

    public void Dispose() => app.Dispose();

    [Fact]
    public void Limpar_recentes_esvazia_a_lista_e_desativa_o_botao() => Run((session, _, model) =>
    {
        session.UserData.RecordCopy("table.read");
        Assert.True(model.ClearRecent.CanExecute(null));
        model.ClearRecent.Execute(null);
        Assert.Equal("Recentes limpos.", model.Status);
        Assert.False(model.ClearRecent.CanExecute(null));
        Assert.Empty(app.Open().UserData.Recent);
    });

    [Fact]
    public void Atalho_que_falhou_na_abertura_e_explicado_e_trocado_na_hora()
    {
        Run((_, hotkey, model) =>
        {
            Assert.Equal("Ctrl + Alt + Espaço não pôde ser ativado quando o CodeCookbook abriu. Escolha uma combinação.", model.HotkeyProblem);
            Assert.True(model.TryChange(new(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.F8)));
            Assert.Null(model.HotkeyProblem);
            Assert.NotNull(hotkey.Current);
        });
        Assert.Equal("Ctrl+Alt+Shift+F8", app.Open().UserData.Settings.Hotkey);
    }

    [Fact]
    public void Atalho_invalido_no_arquivo_diz_o_motivo()
    {
        app.WriteData("settings.json", """{ "schemaVersion": 1, "hotkey": "Ctrl+C" }""");
        Run((_, _, model) => Assert.Contains("já tem função", model.HotkeyProblem, StringComparison.Ordinal));
    }

    private void Run(Action<Session, GlobalHotkey, PreferencesViewModel> test) => UiHost.Invoke(() =>
    {
        var session = app.Open();
        using var hotkey = new GlobalHotkey();
        test(session, hotkey, new(session.UserData, session.Folder, hotkey, session.Library, () => { }));
    });
}
