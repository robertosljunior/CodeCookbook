using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Search;
using CodeCookbook.Windows.Storage;

namespace CodeCookbook.Windows.Tests;

/// <summary>Gravação segura, arquivos danificados, conflito de identificadores, mudança de pasta e atualização.</summary>
public sealed class StorageTests : IDisposable
{
    private readonly TemporaryApp app = new();
    private static int FactoryFiles => Directory.GetFiles(Path.Combine(TemporaryApp.RepositoryRoot, "catalog"), "*.json").Length;

    public void Dispose() => app.Dispose();

    [Fact]
    public void Primeira_abertura_cria_so_a_pasta_data_vazia()
    {
        var session = app.Open();
        Assert.False(session.Folder.ExistedAtStartup);
        Assert.True(session.Folder.IsWritable);
        Assert.Equal(FactoryFiles, session.Library.FactoryCount);
        Assert.Empty(session.Library.Issues);
        Assert.Empty(Directory.GetFiles(app.Data, "*", SearchOption.AllDirectories));
        Assert.True(app.Open().Folder.ExistedAtStartup);
    }

    [Fact]
    public void Receita_salva_aparece_na_busca_na_hora_e_depois_de_reabrir()
    {
        var session = app.Open();
        var recipe = TemporaryApp.Personal(session.Library.NewId(), "Listar partições esquecidas");
        Assert.True(session.Library.Save(recipe).Saved);
        session.Search("particoes esquecidas");
        Assert.Equal(recipe.Id, session.Palette.Selected!.Recipe.Id);

        Assert.Equal([$"{recipe.Id}.json"], Directory.GetFiles(app.Recipes).Select(Path.GetFileName));
        var again = app.Open();
        Assert.Equal("Listar partições esquecidas", again.Library.Find(recipe.Id)!.Title);
        Assert.Equal(1, again.Library.PersonalCount);
    }

    [Fact]
    public void Arquivo_em_uso_mantem_o_conteudo_antigo_e_avisa()
    {
        var session = app.Open();
        var recipe = TemporaryApp.Personal(session.Library.NewId(), "Antes");
        session.Library.Save(recipe);
        var path = Path.Combine(app.Recipes, recipe.Id + ".json");
        var before = File.ReadAllText(path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var result = session.Library.Save(recipe with { Title = "Depois" });
            Assert.False(result.Saved);
            Assert.Contains("aberto em outro programa", result.Message, StringComparison.Ordinal);
        }

        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal("Antes", session.Library.Find(recipe.Id)!.Title);
        Assert.Single(Directory.GetFiles(app.Recipes));
    }

    [Fact]
    public void Gravacao_interrompida_deixa_o_original_e_o_temporario_e_limpo_na_abertura()
    {
        var session = app.Open();
        session.UserData.SetFavorite("table.read", true);
        var partial = app.WriteData("favorites.json.gravando-0123", "{ \"schemaVersion\": 1, \"ids\": [");
        var unrelated = app.WriteData("anotacoes.txt", "não é deste aplicativo");

        var again = app.Open();
        again.Folder.CleanInterruptedWrites();
        Assert.Equal(["table.read"], again.UserData.Favorites);
        Assert.False(File.Exists(partial));
        Assert.True(File.Exists(unrelated));
    }

    [Theory]
    [InlineData("settings.json")]
    [InlineData("favorites.json")]
    [InlineData("recent.json")]
    public void Json_ilegivel_nao_impede_a_abertura_e_ganha_copia_antes_de_ser_substituido(string name)
    {
        const string Broken = "{ \"schemaVersion\": 1, \"ids\": [\"table.read\"";
        var path = app.WriteData(name, Broken);

        var session = app.Open();
        var issue = Assert.Single(session.UserData.Issues);
        Assert.Equal(name, issue.FileName);
        Assert.Equal(Broken, File.ReadAllText(path));
        Assert.Equal(FactoryFiles, session.Library.Index.Count);

        session.UserData.Save(session.UserData.Settings with { Theme = ThemeChoice.Light });
        session.UserData.SetFavorite("agg.top", true);
        session.UserData.RecordCopy("agg.top");
        Assert.Equal(Broken, File.ReadAllText(path + ".ilegivel-1"));
        Assert.Empty(app.Open().UserData.Issues);
    }

    [Theory]
    [InlineData("settings.json", """{ "schemaVersion": "1", "theme": "claro", "hotkey": "\ud800" }""")]
    [InlineData("favorites.json", """{ "schemaVersion": null, "ids": ["\ud800"] }""")]
    [InlineData("recent.json", """{ "schemaVersion": true, "ids": [1, null, "\ud800"] }""")]
    [InlineData("favorites.json", "[]")]
    public void Conteudo_de_tipo_errado_nao_impede_a_abertura(string name, string content)
    {
        var path = app.WriteData(name, content);
        var session = app.Open();
        Assert.Equal(name, Assert.Single(session.UserData.Issues).FileName);
        Assert.Equal(FactoryFiles, session.Library.Index.Count);
        Assert.Equal(content, File.ReadAllText(path));
    }

    /// <summary>Antivírus, cópia de segurança ou sincronização podem segurar o arquivo bem na hora da abertura.</summary>
    [Fact]
    public void Arquivo_bloqueado_so_na_abertura_nao_perde_o_que_guardava()
    {
        var before = app.Open().UserData;
        before.SetFavorite("table.read", true);
        before.SetFavorite("agg.top", true);
        before.RecordCopy("agg.daily");
        before.Save(before.Settings with { Theme = ThemeChoice.Light, Hotkey = "Ctrl+Shift+F11" });

        UserData blocked;
        using (Lock("favorites.json"))
        using (Lock("recent.json"))
        using (Lock("settings.json"))
        {
            blocked = app.Open().UserData;
            Assert.Equal(["settings.json", "favorites.json", "recent.json"], blocked.Issues.Select(i => i.FileName));
            Assert.Empty(blocked.Favorites);

            var refused = blocked.SetFavorite("window.latest", true);
            Assert.False(refused.Saved);
            Assert.Contains("continua bloqueado", refused.Message, StringComparison.Ordinal);
            Assert.False(blocked.Save(blocked.Settings with { Theme = ThemeChoice.Dark }).Saved);
        }

        Assert.True(blocked.SetFavorite("join.missing", true).Saved);
        Assert.True(blocked.RecordCopy("spark.version").Saved);
        Assert.True(blocked.Save(blocked.Settings with { HideWhenInactive = false }).Saved);

        var after = app.Open().UserData;
        Assert.Empty(after.Issues);
        Assert.Equal(["join.missing", "window.latest", "agg.top", "table.read"], after.Favorites);
        Assert.Equal(["spark.version", "agg.daily"], after.Recent);
        Assert.Equal((ThemeChoice.Dark, "Ctrl+Shift+F11", false), (after.Settings.Theme, after.Settings.Hotkey, after.Settings.HideWhenInactive));

        FileStream Lock(string name) => new(Path.Combine(app.Data, name), FileMode.Open, FileAccess.Read, FileShare.None);
    }

    [Fact]
    public void Receita_mudada_por_fora_ganha_copia_antes_de_ser_substituida()
    {
        var session = app.Open();
        var recipe = TemporaryApp.Personal(session.Library.NewId(), "No aplicativo");
        session.Library.Save(recipe);
        var path = Path.Combine(app.Recipes, recipe.Id + ".json");
        var outside = RecipeWriter.Write(recipe with { Title = "Corrigida em outro editor" });
        File.WriteAllText(path, outside);

        var result = session.Library.Save(recipe with { Title = "De novo no aplicativo" });
        Assert.True(result.Saved);
        Assert.Contains("mudado fora do aplicativo", result.Message, StringComparison.Ordinal);
        Assert.Equal(outside, File.ReadAllText(path + ".anterior-1"));

        // A versão recém-gravada passa a ser a conhecida, então salvar de novo não cria outra cópia.
        Assert.Equal("", session.Library.Save(recipe with { Title = "Mais uma vez" }).Message);
        Assert.Equal(2, Directory.GetFiles(app.Recipes).Length);
        Assert.Equal("Mais uma vez", app.Open().Library.Find(recipe.Id)!.Title);
    }

    [Fact]
    public void Receita_grande_demais_para_reabrir_e_recusada_na_hora_de_salvar()
    {
        var session = app.Open();
        var recipe = TemporaryApp.Personal(session.Library.NewId(), "Enorme");
        var huge = recipe with { Variants = [recipe.Variants[0] with { Body = Template.Literal(new string('á', 1_100_000)) }] };
        var result = session.Library.Save(huge);
        Assert.False(result.Saved);
        Assert.Contains("2 MB", result.Message, StringComparison.Ordinal);
        Assert.Null(session.Library.Find(recipe.Id));
        Assert.Equal(0, app.Open().Library.PersonalCount);
    }

    [Fact]
    public void Receita_em_outra_codificacao_e_avisada_em_vez_de_perder_os_acentos()
    {
        var path = app.WriteData(Path.Combine("recipes", "antiga.json"), "");
        var content = System.Text.Encoding.Latin1.GetBytes(RecipeWriter.Write(TemporaryApp.Personal("pessoal.antiga", "Situação")));
        File.WriteAllBytes(path, content);
        var session = app.Open();
        Assert.Contains("UTF-8", Assert.Single(session.Library.Issues).Message, StringComparison.Ordinal);
        Assert.Equal(0, session.Library.PersonalCount);
        Assert.Equal(content, File.ReadAllBytes(path));
    }

    [Fact]
    public void Arquivo_de_versao_mais_nova_e_lido_mas_nao_alterado()
    {
        const string Newer = "{ \"schemaVersion\": 9, \"ids\": [\"table.read\"], \"novidade\": true }";
        var path = app.WriteData("favorites.json", Newer);
        var session = app.Open();
        Assert.True(session.UserData.IsFavorite("table.read"));
        Assert.False(session.UserData.SetFavorite("agg.top", true).Saved);
        Assert.Equal(Newer, File.ReadAllText(path));
    }

    [Fact]
    public void Receita_ilegivel_e_ignorada_sem_afetar_as_outras_e_sem_ser_alterada()
    {
        var good = app.Open();
        var recipe = TemporaryApp.Personal(good.Library.NewId(), "Boa");
        good.Library.Save(recipe);
        var broken = app.WriteData(Path.Combine("recipes", "pessoal.quebrada.json"), "{ quebrado");
        var newer = app.WriteData(Path.Combine("recipes", "pessoal.futura.json"), "{ \"schemaVersion\": 7 }");
        app.WriteData(Path.Combine("recipes", "pessoal.emoji.json"), "{ \"schemaVersion\": 1, \"id\": \"pessoal.emoji\", \"title\": \"Vendas \\ud83d\", \"variants\": [] }");

        var session = app.Open();
        Assert.Equal(1, session.Library.PersonalCount);
        Assert.Equal(["pessoal.emoji.json", "pessoal.futura.json", "pessoal.quebrada.json"], session.Library.Issues.Select(i => i.FileName));
        Assert.Equal("{ quebrado", File.ReadAllText(broken));
        Assert.Equal("{ \"schemaVersion\": 7 }", File.ReadAllText(newer));

        // Um identificador cujo arquivo não pôde ser lido nunca é reaproveitado.
        Assert.False(session.Library.Save(TemporaryApp.Personal("pessoal.quebrada", "Outra")).Saved);
        Assert.Equal("{ quebrado", File.ReadAllText(broken));
    }

    [Fact]
    public void Identificador_repetido_ou_do_catalogo_nao_substitui_nada()
    {
        var copy = File.ReadAllText(Path.Combine(app.Root, "catalog", "table.read.json"));
        app.WriteData(Path.Combine("recipes", "a.json"), RecipeWriter.Write(TemporaryApp.Personal("pessoal.igual", "Primeira")));
        app.WriteData(Path.Combine("recipes", "b.json"), RecipeWriter.Write(TemporaryApp.Personal("pessoal.igual", "Segunda")));
        app.WriteData(Path.Combine("recipes", "c.json"), copy);

        var session = app.Open();
        Assert.Equal("Primeira", session.Library.Find("pessoal.igual")!.Title);
        Assert.Equal(RecipeOrigin.Factory, session.Library.Find("table.read")!.Origin);
        Assert.Equal(["b.json", "c.json"], session.Library.Issues.Select(i => i.FileName));
        Assert.Equal(FactoryFiles + 1, session.Library.Index.Count);
        Assert.False(session.Library.Save(TemporaryApp.Personal("table.read", "Invasora")).Saved);
        Assert.False(session.Library.Delete("table.read").Saved);
        Assert.Equal(copy, File.ReadAllText(Path.Combine(app.Recipes, "c.json")));
    }

    [Fact]
    public void Editar_mantem_o_arquivo_de_origem_mesmo_com_outro_nome()
    {
        var path = app.WriteData(Path.Combine("recipes", "meu nome.json"), RecipeWriter.Write(TemporaryApp.Personal("pessoal.x", "Antes")));
        var session = app.Open();
        Assert.True(session.Library.Save(TemporaryApp.Personal("pessoal.x", "Depois")).Saved);
        Assert.Contains("Depois", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Single(Directory.GetFiles(app.Recipes));
        Assert.True(session.Library.Delete("pessoal.x").Saved);
        Assert.Empty(Directory.GetFiles(app.Recipes));
        Assert.Null(session.Library.Find("pessoal.x"));
    }

    [Fact]
    public void Favoritos_e_recentes_guardam_so_identificadores_na_ordem_de_uso()
    {
        var session = app.Open();
        session.UserData.SetFavorite("table.read", true);
        session.UserData.SetFavorite("agg.top", true);
        session.UserData.SetFavorite("table.read", true);
        for (var i = 0; i < 30; i++)
        {
            session.UserData.RecordCopy($"receita.r{i}");
        }

        session.UserData.RecordCopy("receita.r15");
        var again = app.Open().UserData;
        Assert.Equal(["table.read", "agg.top"], again.Favorites);
        Assert.Equal(UserData.RecentLimit, again.Recent.Count);
        Assert.Equal(["receita.r15", "receita.r29"], again.Recent.Take(2));

        // Uma receita só ausente continua marcada, porque o arquivo pode voltar. Uma excluída sai das listas.
        again.Forget("receita.r15");
        Assert.DoesNotContain("receita.r15", app.Open().UserData.Recent);
        Assert.True(again.ClearRecent().Saved);
        Assert.Empty(app.Open().UserData.Recent);
    }

    [Fact]
    public void Preferencias_voltam_iguais_e_valores_estranhos_caem_no_padrao()
    {
        var session = app.Open();
        var chosen = new Settings
        {
            Hotkey = "Ctrl+Shift+F11",
            Preference = new SearchPreference(Platform.Databricks, Output.Scala),
            Theme = ThemeChoice.Light,
            HideWhenInactive = false,
            Width = 1100,
            Height = 700,
        };
        session.UserData.Save(chosen);
        Assert.Equal(chosen, app.Open().UserData.Settings);
        Assert.Contains("\"Ctrl+Shift+F11\"", File.ReadAllText(Path.Combine(app.Data, "settings.json")), StringComparison.Ordinal);

        app.WriteData("settings.json", """{ "schemaVersion": 1, "hotkey": 5, "platform": "aws", "output": "hive", "theme": "roxo", "hideWhenInactive": "sim", "width": 999999, "height": -3 }""");
        Assert.Equal(new Settings { Width = 4000, Height = 320 }, app.Open().UserData.Settings);
    }

    [Fact]
    public void Pasta_movida_leva_tudo_junto()
    {
        var session = app.Open();
        var recipe = TemporaryApp.Personal(session.Library.NewId(), "Vai junto");
        session.Library.Save(recipe);
        session.UserData.SetFavorite(recipe.Id, true);
        session.UserData.Save(session.UserData.Settings with { Theme = ThemeChoice.Light });

        app.Move();
        var moved = app.Open();
        Assert.Equal("Vai junto", moved.Library.Find(recipe.Id)!.Title);
        Assert.True(moved.UserData.IsFavorite(recipe.Id));
        Assert.Equal(ThemeChoice.Light, moved.UserData.Settings.Theme);
        foreach (var file in Directory.GetFiles(moved.Folder.Path, "*", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain(Path.GetTempPath().TrimEnd('\\').Replace("\\", "\\\\", StringComparison.Ordinal), File.ReadAllText(file), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Atualizar_o_catalogo_preserva_a_pasta_data()
    {
        var session = app.Open();
        var recipe = TemporaryApp.Personal(session.Library.NewId(), "Minha");
        session.Library.Save(recipe);
        session.UserData.SetFavorite("quality.duplicates", true);
        session.UserData.Save(session.UserData.Settings with { Theme = ThemeChoice.Dark, Hotkey = "Ctrl+Shift+F11" });
        var before = Snapshot();

        // A versão nova troca o catálogo inteiro, com outro título para a mesma receita.
        var file = Path.Combine(app.Root, "catalog", "quality.duplicates.json");
        File.WriteAllText(file, File.ReadAllText(file)
            .Replace("Encontrar chaves duplicadas", "Localizar chaves repetidas", StringComparison.Ordinal)
            .Replace("\"revision\": 1", "\"revision\": 2", StringComparison.Ordinal));

        var updated = app.Open();
        Assert.Equal(before, Snapshot());
        Assert.Equal("Localizar chaves repetidas", updated.Library.Find("quality.duplicates")!.Title);
        Assert.True(updated.UserData.IsFavorite("quality.duplicates"));
        Assert.Equal("Minha", updated.Library.Find(recipe.Id)!.Title);
        Assert.Equal((ThemeChoice.Dark, "Ctrl+Shift+F11"), (updated.UserData.Settings.Theme, updated.UserData.Settings.Hotkey));
    }

    [Fact]
    public async Task Pasta_sem_permissao_de_escrita_ainda_busca_e_copia()
    {
        using (Deny(app.Data, FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories))
        {
            var session = app.Open();
            Assert.False(session.Folder.IsWritable);
            Assert.Equal(FactoryFiles, session.Library.Index.Count);

            var saved = session.Library.Save(TemporaryApp.Personal("pessoal.y", "Não cabe"));
            Assert.Equal((false, DataFolder.ReadOnlyMessage), (saved.Saved, saved.Message));
            Assert.Null(session.Library.Find("pessoal.y"));

            session.Search("versao do spark");
            await session.Palette.UseSelectionAsync();
            Assert.Equal("spark.version", Assert.Single(session.Clipboard.Texts));
        }

        Assert.True(app.Open().Folder.IsWritable);
    }

    [Fact]
    public void Pasta_de_receitas_que_nao_pode_ser_listada_nao_impede_a_abertura()
    {
        using (Deny(app.Recipes, FileSystemRights.ListDirectory))
        {
            var session = app.Open();
            session.Folder.CleanInterruptedWrites();
            Assert.Contains("não pôde ser lida", Assert.Single(session.Library.Issues).Message, StringComparison.Ordinal);
            Assert.Equal(FactoryFiles, session.Library.Index.Count);
        }
    }

    [Fact]
    public void Sem_a_pasta_catalog_o_aplicativo_explica_o_que_fazer()
    {
        Directory.Delete(Path.Combine(app.Root, "catalog"), recursive: true);
        var session = app.Open();
        Assert.Contains("Extraia o ZIP inteiro", Assert.Single(session.Library.Issues).Message, StringComparison.Ordinal);
        Assert.Empty(session.Palette.Results);
        Assert.NotNull(session.Palette.Empty);
    }

    /// <summary>Retira uma permissão da pasta temporária até o fim do teste.</summary>
    private static RestoreAccess Deny(string path, FileSystemRights rights)
    {
        var folder = Directory.CreateDirectory(path);
        var rule = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!, rights, InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Deny);
        var security = folder.GetAccessControl();
        security.AddAccessRule(rule);
        folder.SetAccessControl(security);
        return new(folder, rule);
    }

    private sealed class RestoreAccess(DirectoryInfo folder, FileSystemAccessRule rule) : IDisposable
    {
        public void Dispose()
        {
            var security = folder.GetAccessControl();
            security.RemoveAccessRule(rule);
            folder.SetAccessControl(security);
        }
    }

    private string Snapshot() => string.Join("\n", Directory.GetFiles(app.Data, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(f => $"{Path.GetRelativePath(app.Data, f)}:{File.ReadAllText(f)}"));
}
