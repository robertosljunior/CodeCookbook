using System.IO;
using System.Text.Json;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Search;
using CodeCookbook.Windows.Palette;
using CodeCookbook.Windows.Storage;

namespace CodeCookbook.Windows.Tests;

/// <summary>Percursos da paleta sem janela: o que Enter, Ctrl + Enter, Esc, filtros e abas fazem.</summary>
public sealed class PaletteFlowTests : IDisposable
{
    private readonly TemporaryApp app = new();
    private readonly Session session;

    public PaletteFlowTests() => session = app.Open();

    private PaletteViewModel Palette => session.Palette;

    public void Dispose() => app.Dispose();

    [Fact]
    public async Task Receita_pronta_e_copiada_com_um_Enter()
    {
        session.Search("versao do spark");
        Assert.Equal(("Copiar", "Enter"), (Palette.PrimaryLabel, Palette.PrimaryKeys));
        await Palette.UseSelectionAsync();
        Assert.Equal("spark.version", Assert.Single(session.Clipboard.Texts));
        Assert.Equal(("Ver a versão do Spark", "PySpark"), (session.Copied[0].Title, session.Copied[0].OutputLabel));
        Assert.Equal(["spark.version"], session.UserData.Recent);
    }

    [Fact]
    public async Task Chave_composta_e_copiada_igual_nas_quatro_linguagens_sem_redigitar()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(TemporaryApp.RepositoryRoot, "docs", "exemplos", "duplicadas.json")));
        var expected = json.RootElement.GetProperty("checks")[0].GetProperty("expect");

        session.Search("duplicdas");
        Assert.Equal(("Ajustar", "Enter"), (Palette.PrimaryLabel, Palette.PrimaryKeys));
        await Palette.UseSelectionAsync();
        Assert.Empty(session.Clipboard.Texts);
        Assert.Equal(["tabela"], session.Focused);
        Assert.True(Palette.IsAdjusting);

        session.Fill("tabela", "bronze.pedidos");
        session.Fill("chaves", "loja_id, pedido_id");
        Assert.Equal(("Copiar", "Ctrl + Enter"), (Palette.PrimaryLabel, Palette.PrimaryKeys));
        foreach (var output in new[] { Output.PySpark, Output.SparkSql, Output.PythonSql, Output.TSql })
        {
            session.Choose(output);
            Assert.Equal(output.Info().Label, Palette.Selected!.OutputLabel);
            Assert.Equal("bronze.pedidos", Palette.Detail!.Fields.First().Text);
            await Palette.RunPrimaryAsync();
            Assert.Equal(expected.GetProperty(output.Info().Id).GetString(), session.Clipboard.Texts[^1]);
            Assert.Equal(Palette.Detail.Result.PreviewText, session.Clipboard.Texts[^1]);
        }
    }

    [Fact]
    public async Task Valor_que_nao_serve_para_o_destino_impede_a_copia_e_volta_a_servir_no_anterior()
    {
        session.Search("duplicadas");
        session.Fill("tabela", "lake.bronze.pedidos");
        session.Fill("chaves", "id");
        session.Choose(Output.TSql);
        Assert.Equal("Ajustar", Palette.PrimaryLabel);
        var table = Palette.Detail!.Fields.First();
        Assert.Contains("schema.tabela", table.VisibleProblem, StringComparison.Ordinal);
        await Palette.RunPrimaryAsync();
        Assert.Empty(session.Clipboard.Texts);
        Assert.Equal("tabela", session.Focused[^1]);

        session.Choose(Output.PySpark);
        Assert.Null(table.VisibleProblem);
        Assert.Equal("lake.bronze.pedidos", table.Text);
        await Palette.RunPrimaryAsync();
        Assert.Contains("`lake`.`bronze`.`pedidos`", Assert.Single(session.Clipboard.Texts), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Escrita_so_e_copiada_na_segunda_acao_depois_da_revisao()
    {
        session.Search("upsert");
        await Palette.RunPrimaryAsync();
        Assert.False(Palette.IsReviewing);

        session.Fill("origem", "stg.pedidos");
        session.Fill("destino", "STG.Pedidos");
        session.Fill("chaves", "loja_id, pedido_id");
        session.Fill("atualizar", "status, total");
        await Palette.RunPrimaryAsync();
        Assert.False(Palette.IsReviewing);
        Assert.Contains("mesma tabela", Palette.Detail!.Fields.Single(f => f.Id == "destino").VisibleProblem, StringComparison.Ordinal);

        session.Fill("destino", "curado.pedidos");
        Assert.Equal("Revisar", Palette.PrimaryLabel);
        await Palette.UseSelectionAsync();
        Assert.True(Palette.IsReviewing);
        Assert.Empty(session.Clipboard.Texts);
        Assert.Equal("Copiar código de escrita", Palette.PrimaryLabel);
        Assert.Equal(4, Palette.Detail.Review!.Rows.Count);
        Assert.Equal(5, Palette.Detail.Review.Preconditions.Count);

        Palette.CopyDiagnostic.Execute(null);
        Assert.DoesNotContain("MERGE", Assert.Single(session.Clipboard.Texts), StringComparison.Ordinal);
        Assert.True(Palette.IsReviewing);
        Assert.Empty(session.Copied);

        await Palette.RunPrimaryAsync();
        Assert.Contains("MERGE INTO `curado`.`pedidos`", session.Clipboard.Texts[^1], StringComparison.Ordinal);
        Assert.Single(session.Copied);
    }

    [Fact]
    public async Task Trocar_valor_ou_linguagem_durante_a_revisao_nunca_deixa_codigo_antigo()
    {
        session.Search("upsert");
        session.Fill("origem", "stg.pedidos");
        session.Fill("destino", "curado.pedidos");
        session.Fill("chaves", "id");
        session.Fill("atualizar", "status");
        await Palette.RunPrimaryAsync();
        session.Choose(Output.SparkSql);
        Assert.True(Palette.IsReviewing);
        Assert.StartsWith("SELECT 'origem'", Palette.Detail!.Review!.Diagnostic!.Result.Code, StringComparison.Ordinal);
        await Palette.RunPrimaryAsync();
        Assert.StartsWith("MERGE INTO", session.Clipboard.Texts[^1], StringComparison.Ordinal);

        session.Fill("atualizar", "");
        Assert.False(Palette.IsReviewing);
        await Palette.RunPrimaryAsync();
        Assert.Single(session.Clipboard.Texts);
    }

    [Fact]
    public async Task Area_de_transferencia_ocupada_mantem_tudo_e_oferece_nova_tentativa()
    {
        session.Search("duplicadas");
        session.Fill("tabela", "bronze.pedidos");
        session.Fill("chaves", "id");
        session.Clipboard.IsBusy = true;
        await Palette.RunPrimaryAsync();
        Assert.Equal((StatusKind.Problem, "Tentar novamente"), (Palette.Status!.Kind, Palette.Status.ActionLabel));
        Assert.Empty(session.Copied);
        Assert.Empty(session.UserData.Recent);
        Assert.Equal("bronze.pedidos", Palette.Detail!.Fields.First().Text);

        session.Clipboard.IsBusy = false;
        Palette.Status.Action!.Execute(null);
        Assert.Single(session.Clipboard.Texts);
        Assert.Single(session.Copied);
        Assert.Null(Palette.Status);
    }

    /// <summary>Enter na busca e dois cliques na lista passam por aqui.</summary>
    [Fact]
    public async Task Com_a_revisao_aberta_a_lista_nunca_copia_a_escrita()
    {
        OpenReview();
        session.Focused.Clear();
        await Palette.UseSelectionAsync();
        Assert.Empty(session.Clipboard.Texts);
        Assert.True(Palette.IsReviewing);
        Assert.Equal(["(ação principal)"], session.Focused);

        // Voltar para a busca encerra a revisão. O próximo Enter abre outra.
        Palette.LeaveDetail();
        Assert.Equal((false, false), (Palette.IsReviewing, Palette.IsAdjusting));
        await Palette.UseSelectionAsync();
        Assert.True(Palette.IsReviewing);
        Assert.Empty(session.Clipboard.Texts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sair_da_revisao_leva_junto_a_nova_tentativa_de_copiar(bool usesEscape)
    {
        OpenReview();
        session.Clipboard.IsBusy = true;
        await Palette.RunPrimaryAsync();
        Assert.Equal("Tentar novamente", Palette.Status!.ActionLabel);
        if (usesEscape)
        {
            Palette.Back();
        }
        else
        {
            Palette.FocusSearch();
        }

        Assert.Null(Palette.Status);
    }

    [Fact]
    public void Rodape_mostra_como_sair_antes_das_conveniencias()
    {
        session.Search("duplicadas");
        Assert.Equal(["↑ ↓", "Esc", "Ctrl + Tab"], Keys());
        Palette.IsCodeCut = true;
        Assert.Equal(["↑ ↓", "Esc", "Ctrl + Tab", "Ctrl + Page Down"], Keys());
        Palette.IsAdjusting = true;
        Assert.Equal(["Tab", "Esc", "Ctrl + Tab", "Page Down"], Keys());
        session.Search("xyzabc");
        Assert.Equal(["Ctrl + N", "Esc"], Keys());

        List<string> Keys() => [.. Palette.Hints.Select(h => h.Keys)];
    }

    [Fact]
    public void Receita_nova_aproveita_a_busca_so_quando_ela_nao_achou_nada()
    {
        var requests = new List<EditorRequest>();
        Palette.EditorRequested += (_, request) => requests.Add(request);
        session.Search("duplicadas");
        Palette.NewRecipe.Execute(null);
        session.Search("xyzabc databricks");
        Palette.NewRecipe.Execute(null);
        Assert.Equal([null, "xyzabc"], requests.Select(r => r.SuggestedTitle));
    }

    [Fact]
    public void Ver_todas_e_dispensar_o_aviso_devolvem_o_teclado_a_busca()
    {
        var focused = 0;
        Palette.SearchFocusRequested += (_, _) => focused++;
        Palette.BrowseCatalog.Execute(null);
        Assert.Equal((1, session.Library.FactoryCount), (focused, Palette.Results.Count));
        Assert.Equal("Todas as receitas", Palette.Results[0].Section);

        Palette.Notice = new("Aviso", "Detalhe");
        Palette.DismissNotice.Execute(null);
        Assert.Equal((2, null), (focused, Palette.Notice));
    }

    [Fact]
    public async Task Dispensar_o_aviso_nao_tira_a_pessoa_do_campo_nem_da_revisao()
    {
        session.Search("merge");
        await Palette.UseSelectionAsync();
        Assert.True(Palette.IsAdjusting);
        Palette.ActiveField = Palette.Detail!.Fields.ElementAt(1);

        var requested = new List<FieldViewModel?>();
        Palette.FieldFocusRequested += (_, field) => requested.Add(field);
        Palette.SearchFocusRequested += (_, _) => Assert.Fail("O teclado não pode ir para a busca.");
        Dismiss();
        Assert.Same(Palette.Detail.Fields.ElementAt(1), Assert.Single(requested));

        foreach (var (id, value) in new[] { ("origem", "stg.pedidos"), ("destino", "curado.pedidos"), ("chaves", "loja_id"), ("atualizar", "status") })
        {
            Palette.Detail.Fields.Single(f => f.Id == id).Text = value;
        }

        await Palette.RunPrimaryAsync();
        Assert.True(Palette.IsReviewing);
        requested.Clear();
        Dismiss();
        Assert.Null(Assert.Single(requested));
        Assert.True(Palette.IsReviewing);

        void Dismiss()
        {
            Palette.Notice = new("Aviso", "Detalhe");
            Palette.DismissNotice.Execute(null);
            Assert.Null(Palette.Notice);
        }
    }

    [Theory]
    [InlineData("databricks tsql duplicadas", "Remover Databricks")]
    [InlineData("warehouse pyspark duplicadas", "Remover PySpark")]
    public void Filtros_em_conflito_sao_explicados_e_podem_ser_removidos(string query, string action)
    {
        session.Search(query);
        Assert.Equal("Esses filtros não combinam", Palette.Empty!.Title);
        Palette.Empty.Actions.Single(a => a.Label == action).Command.Execute(null);
        Assert.Equal("quality.duplicates", Palette.Selected!.Recipe.Id);
    }

    [Fact]
    public void Termo_de_outra_linguagem_abre_a_previa_que_o_contem()
    {
        session.Search("COUNT_BIG");
        Assert.Equal("T-SQL", Palette.Selected!.OutputLabel);
        Assert.Contains("COUNT_BIG", Palette.Detail!.Preview!.Result.PreviewText, StringComparison.Ordinal);
    }

    [Fact]
    public void Esc_volta_um_passo_por_vez()
    {
        session.Search("upsert");
        foreach (var (id, text) in new[] { ("origem", "a.b"), ("destino", "c.d"), ("chaves", "id"), ("atualizar", "x") })
        {
            session.Fill(id, text);
        }

        Palette.Primary.Execute(null);
        Assert.True(Palette.IsReviewing);
        Assert.True(Palette.Back());
        Assert.False(Palette.IsReviewing);
        Assert.True(Palette.IsAdjusting);
        Assert.True(Palette.Back());
        Assert.False(Palette.IsAdjusting);
        Assert.False(Palette.Back());
        Assert.Equal("a.b", Palette.Detail!.Fields.First().Text);
    }

    [Fact]
    public void Valores_nao_passam_de_uma_receita_para_outra_e_somem_ao_ocultar()
    {
        session.Search("duplicadas");
        session.Fill("tabela", "bronze.pedidos");
        session.Search("nulos");
        Assert.Equal("quality.nulls", Palette.Selected!.Recipe.Id);
        Assert.All(Palette.Detail!.Fields, f => Assert.Equal("", f.Text));

        session.Search("duplicadas");
        Assert.Equal("bronze.pedidos", Palette.Detail.Fields.First().Text);
        Assert.True(Palette.HasWorkInProgress);

        Palette.Reset();
        Assert.False(Palette.HasWorkInProgress);
        Assert.Equal("", Palette.Query);
        session.Search("duplicadas");
        Assert.All(Palette.Detail!.Fields, f => Assert.Equal("", f.Text));
    }

    [Fact]
    public async Task Nada_do_que_foi_digitado_chega_ao_disco()
    {
        session.Search("duplicadas segredo_da_busca");
        session.Search("duplicadas");
        session.Fill("tabela", "tabela_confidencial.pedidos");
        session.Fill("chaves", "coluna_confidencial");
        await Palette.RunPrimaryAsync();
        Palette.ToggleFavorite();
        Palette.Reset();

        var files = Directory.GetFiles(app.Data, "*", SearchOption.AllDirectories);
        Assert.Equal(["favorites.json", "recent.json"], files.Select(Path.GetFileName).Order());
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("confidencial", text, StringComparison.Ordinal);
            Assert.DoesNotContain("segredo", text, StringComparison.Ordinal);
            Assert.DoesNotContain("groupBy", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Filtro_estrito_sem_equivalencia_explica_e_preserva_a_busca()
    {
        session.Search("duplicadas");
        Palette.OpenTargetMenu();
        Select(Palette.TargetGroups, "Notebook Databricks");
        Palette.OpenOutputMenu();
        Select(Palette.OutputGroups, "Scala");
        Assert.Empty(Palette.Results);
        Assert.Null(Palette.Detail);
        Assert.Contains("duplicadas", Palette.Empty!.Title, StringComparison.Ordinal);
        Assert.Equal("Limpar filtros", Palette.Empty.Actions[^1].Label);
        Assert.Equal("duplicadas", Palette.Query);
        Assert.Equal(["Notebook Databricks", "Scala"], Palette.Chips.Select(c => c.Label));

        Palette.Chips[1].Remove.Execute(null);
        Assert.Equal("quality.duplicates", Palette.Selected!.Recipe.Id);
        Assert.Equal(Target.DatabricksNotebook, Palette.Selected.Choice.Target);
        Palette.ClearFilters.Execute(null);
        Assert.Empty(Palette.Chips);
        Assert.Equal("duplicadas", Palette.Query);
    }

    [Fact]
    public void Merge_no_Warehouse_nao_afirma_que_a_plataforma_nao_suporta()
    {
        session.Search("merge warehouse");
        Assert.Empty(Palette.Results);
        var text = $"{Palette.Empty!.Title} {Palette.Empty.Message}";
        Assert.DoesNotContain("suporta", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("não existe", text, StringComparison.OrdinalIgnoreCase);

        Palette.Empty.Actions.First(a => a.Label.StartsWith("Mudar destino", StringComparison.Ordinal)).Command.Execute(null);
        Assert.Equal("delta.merge", Palette.Selected!.Recipe.Id);
    }

    [Fact]
    public void Backspace_remove_primeiro_o_filtro_digitado_e_depois_o_clicado()
    {
        session.Search("ler databricks scala");
        Assert.Equal(["Databricks", "Scala"], Palette.Chips.Select(c => c.Label));
        Assert.NotNull(Palette.RemoveFilterBefore(Palette.Query.Length));
        Assert.Equal(["Databricks"], Palette.Chips.Select(c => c.Label));
        Assert.Null(Palette.RemoveFilterBefore(2));

        session.Search("");
        Palette.OpenMoreMenu();
        Select(Palette.MoreGroups, "Favoritos");
        Assert.Single(Palette.Chips);
        Assert.Equal(0, Palette.RemoveFilterBefore(0));
        Assert.Empty(Palette.Chips);
    }

    [Fact]
    public async Task Repouso_mostra_favoritos_recentes_e_sugestoes_sem_repetir()
    {
        session.Search("duplicadas");
        Palette.ToggleFavorite();
        session.Search("versao spark");
        await Palette.UseSelectionAsync();
        Palette.Reset();
        Assert.Equal(["Favoritos", "Recentes", "Para começar"], Palette.Results.Select(r => r.Section).OfType<string>());
        Assert.Equal(["quality.duplicates", "spark.version"], Palette.Results.Take(2).Select(r => r.Recipe.Id));
        Assert.Equal(Palette.Results.Count, Palette.Results.Select(r => r.Recipe.Id).Distinct().Count());
        Assert.InRange(Palette.Results.Count, 3, 7);

        Palette.BrowseCatalog.Execute(null);
        Assert.Equal(session.Library.FactoryCount, Palette.Results.Count);
    }

    [Fact]
    public void Palavra_desconhecida_e_informada_e_a_lista_vazia_leva_ao_catalogo()
    {
        session.Search("fornecedores duplicados");
        Assert.Equal(("Encontrar chaves duplicadas", "Parecidas"), (Palette.Selected!.Title, Palette.Results[0].Section));
        Assert.Equal("Nenhuma receita menciona “fornecedores”. Estas combinam com o resto da busca.", Palette.ListNote);

        session.Search("pivotar json duplicados");
        Assert.StartsWith("Nenhuma receita menciona “pivotar” nem “json”.", Palette.ListNote, StringComparison.Ordinal);

        session.Search("xyzabc");
        Palette.Empty!.Actions[0].Command.Execute(null);
        Assert.Equal(("", session.Library.FactoryCount), (Palette.Query, Palette.Results.Count));
    }

    [Fact]
    public void Preferencia_troca_a_linguagem_sugerida_e_e_lembrada()
    {
        session.Search("ler tabela");
        Assert.Equal("PySpark", Palette.Selected!.OutputLabel);
        Palette.OpenPreferenceMenu();
        Select(Palette.PreferenceGroups, "Databricks");
        Palette.OpenPreferenceMenu();
        Select(Palette.PreferenceGroups, "Scala");
        Assert.Equal(("Databricks · Scala", "Scala"), (Palette.PreferenceLabel, Palette.Selected!.OutputLabel));
        Assert.Equal(Target.DatabricksNotebook, Palette.Selected.Choice.Target);
        Assert.Equal("Databricks · Scala", app.Open().Palette.PreferenceLabel);
    }

    /// <summary>O que aparece na prévia é o que vai para a área de transferência, em todas as variantes.</summary>
    [Fact]
    public async Task Todas_as_variantes_do_catalogo_sao_copiadas_pela_paleta_com_o_texto_esperado()
    {
        var copies = 0;
        foreach (var file in Directory.GetFiles(Path.Combine(TemporaryApp.RepositoryRoot, "catalog"), "*.json"))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            var recipe = session.Library.Find(json.RootElement.GetProperty("id").GetString()!)!;
            foreach (var check in json.RootElement.GetProperty("checks").EnumerateArray())
            {
                foreach (var expected in check.GetProperty("expect").EnumerateObject())
                {
                    Palette.Reset();
                    session.Search(recipe.Title);
                    Assert.Equal(recipe.Id, Palette.Selected!.Recipe.Id);
                    Assert.True(Vocabulary.TryParseOutput(expected.Name, out var output));
                    session.Choose(output);
                    foreach (var input in check.GetProperty("input").EnumerateObject())
                    {
                        session.Fill(input.Name, input.Value.GetString()!);
                    }

                    await Palette.RunPrimaryAsync();
                    if (recipe.Effect == Effect.Write)
                    {
                        await Palette.RunPrimaryAsync();
                    }

                    Assert.Equal(++copies, session.Clipboard.Texts.Count);
                    Assert.Equal(expected.Value.GetString(), session.Clipboard.Texts[^1]);
                }
            }
        }

        Assert.True(copies >= session.Library.Index.Recipes.Sum(r => r.Variants.Count), $"Só {copies} cópias.");
    }

    private void OpenReview()
    {
        session.Search("upsert");
        foreach (var (id, text) in new[] { ("origem", "stg.pedidos"), ("destino", "curado.pedidos"), ("chaves", "id"), ("atualizar", "status") })
        {
            session.Fill(id, text);
        }

        Palette.Primary.Execute(null);
        Assert.True(Palette.IsReviewing);
    }

    private static void Select(IReadOnlyList<Controls.MenuGroup> groups, string label) =>
        groups.SelectMany(g => g.Options).Single(o => o.Label == label).IsSelected = true;
}
