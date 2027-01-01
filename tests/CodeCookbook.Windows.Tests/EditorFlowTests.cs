using System.IO;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;
using CodeCookbook.Windows.Editor;
using CodeCookbook.Windows.Palette;

namespace CodeCookbook.Windows.Tests;

/// <summary>Criar, editar, duplicar, parametrizar e excluir receitas pessoais.</summary>
public sealed class EditorFlowTests : IDisposable
{
    private readonly TemporaryApp app = new();
    private readonly Session session;

    public EditorFlowTests() => session = app.Open();

    public void Dispose() => app.Dispose();

    [Fact]
    public async Task Receita_minima_pede_so_titulo_linguagem_e_codigo()
    {
        var editor = Open(new(EditorIntent.New, null, "resumo de vendas"));
        Assert.Equal("resumo de vendas", editor.Title);
        Assert.False(editor.HasChanges);
        Assert.False(editor.Save());
        Assert.Equal("Cole ou digite o código.", editor.CodeProblem);

        editor.Code = "df = {{\"a\": 1}}\r\nprint(f\"{df}\")";
        Assert.True(editor.HasChanges);
        Assert.True(editor.Save());

        session.Search("resumo vendas");
        var recipe = session.Palette.Selected!.Recipe;
        Assert.Equal((RecipeOrigin.Personal, Effect.Unknown), (recipe.Origin, recipe.Effect));
        Assert.Equal([Target.Generic], recipe.Variants[0].Targets);
        await session.Palette.UseSelectionAsync();
        Assert.Equal("df = {{\"a\": 1}}\nprint(f\"{df}\")", Assert.Single(session.Clipboard.Texts));
    }

    [Fact]
    public void Falta_de_titulo_leva_o_foco_ao_titulo()
    {
        var editor = Open(new(EditorIntent.New, null));
        var focused = new List<string>();
        editor.FocusRequested += (_, name) => focused.Add(name);
        editor.Code = "x = 1";
        Assert.False(editor.Save());
        Assert.NotNull(editor.TitleProblem);
        Assert.Equal([nameof(EditorViewModel.Title)], focused);
        Assert.False(Directory.Exists(app.Recipes) && Directory.EnumerateFiles(app.Recipes).Any());
    }

    [Fact]
    public async Task Trecho_vira_campo_e_o_codigo_com_o_valor_original_nao_muda()
    {
        const string Code = "df = spark.table(\"bronze.vendas\")\nprint(\"bronze.vendas\", {{\"a\"}})";
        var editor = Open(new(EditorIntent.New, null));
        ApplyEdits(editor);
        editor.Title = "Vendas";
        editor.Code = Code;
        editor.SetSelection(Code.IndexOf("bronze", StringComparison.Ordinal), "bronze.vendas".Length);
        editor.ParametrizeCommand.Execute(null);
        Assert.Equal((ParameterType.Table, 2, true), (editor.NewParameter!.Type, editor.NewParameter.Occurrences, editor.NewParameter.Everywhere));
        Assert.Equal(Code, editor.Code);
        Assert.Equal(Code, editor.Preview!.Result.Code);

        editor.ConfirmParameter.Execute(null);
        Assert.Equal("df = spark.table(\"{{tabela|sparkName}}\")\nprint(\"{{tabela|plain}}\", {{\"a\"}})", editor.Code);
        Assert.Equal(Code, editor.Preview!.Result.Code);
        Assert.True(editor.Save());

        session.Search("vendas");
        session.Fill("tabela", "prata.itens");
        await session.Palette.RunPrimaryAsync();
        Assert.Equal(Code.Replace("bronze.vendas", "prata.itens", StringComparison.Ordinal), session.Clipboard.Texts[^1]);
    }

    [Fact]
    public void Cancelar_a_parametrizacao_ou_remover_o_campo_devolve_o_codigo_original()
    {
        const string Code = "x = \"{{campo|plain}}\"\ny = spark.read.parquet(\"Files/vendas\")";
        var editor = Open(new(EditorIntent.New, null));
        ApplyEdits(editor);
        editor.Title = "T";
        editor.Code = Code;
        editor.SetSelection(Code.IndexOf("Files", StringComparison.Ordinal), "Files/vendas".Length);
        editor.ParametrizeCommand.Execute(null);
        editor.CancelParameter.Execute(null);
        Assert.Equal(Code, editor.Code);

        editor.ParametrizeCommand.Execute(null);
        editor.NewParameter!.Label = "Pasta";
        editor.ConfirmParameter.Execute(null);

        // O trecho que já parecia um marcador é protegido e continua igual no resultado.
        Assert.Equal("x = \"{{!campo|plain}}\"\ny = spark.read.parquet({{pasta|pyString}})", editor.Code);
        Assert.Equal(Code, editor.Preview!.Result.Code);

        editor.Parameters[0].Remove.Execute(null);
        Assert.Equal(Code, editor.Code);
        Assert.False(editor.HasParameters);
    }

    /// <summary>Aceitar duas vezes o nome sugerido não pode juntar duas tabelas em um campo só.</summary>
    [Fact]
    public void Cada_valor_ganha_o_seu_campo_e_o_mesmo_valor_volta_ao_que_ja_existe()
    {
        const string Code = "a = spark.table(\"bronze.pedidos\").join(spark.table(\"prata.clientes\"), \"id\")\nb = spark.table(\"bronze.pedidos\")";
        var editor = Open(new(EditorIntent.New, null));
        ApplyEdits(editor);
        editor.Code = Code;

        Begin("bronze.pedidos");
        editor.NewParameter!.Everywhere = false;
        editor.ConfirmParameter.Execute(null);

        Begin("prata.clientes");
        Assert.Equal("Tabela 2", editor.NewParameter!.Label);
        editor.ConfirmParameter.Execute(null);

        Begin("bronze.pedidos");
        Assert.Equal("Tabela", editor.NewParameter!.Label);
        Assert.DoesNotContain("já existe", editor.NewParameterNote, StringComparison.Ordinal);
        editor.ConfirmParameter.Execute(null);

        Assert.Equal(["Tabela", "Tabela 2"], editor.Parameters.Select(p => p.Label));
        Assert.Equal(
            "a = spark.table(\"{{tabela|sparkName}}\").join(spark.table(\"{{tabela_2|sparkName}}\"), \"id\")\nb = spark.table(\"{{tabela|sparkName}}\")",
            editor.Code);
        Assert.Equal(Code, editor.Preview!.Result.Code);

        // Quem escreve o nome de um campo que já existe quer ligar os dois, e o editor diz o que isso causa.
        Begin("id");
        editor.NewParameter!.Type = ParameterType.Table;
        Assert.Equal("Tabela 3", editor.NewParameter.Label);
        editor.NewParameter.Label = "tabela";
        Assert.Contains("O campo Tabela já existe com o exemplo bronze.pedidos.", editor.NewParameterNote, StringComparison.Ordinal);

        void Begin(string text)
        {
            editor.SetSelection(editor.Code.LastIndexOf(text, StringComparison.Ordinal), text.Length);
            editor.ParametrizeCommand.Execute(null);
        }
    }

    [Fact]
    public void Tipo_que_nao_aceita_o_trecho_explica_e_nao_cria_o_campo()
    {
        const string Code = "WHERE status = 'em aberto'";
        var editor = Open(new(EditorIntent.New, null));
        editor.Languages.Single(l => l.Label == "Spark SQL").IsSelected = true;
        editor.Code = Code;
        editor.SetSelection(Code.IndexOf("em aberto", StringComparison.Ordinal), 9);
        editor.ParametrizeCommand.Execute(null);
        Assert.Equal(ParameterType.Text, editor.NewParameter!.Type);
        editor.NewParameter.Type = ParameterType.Column;
        Assert.NotNull(editor.NewParameterProblem);
        editor.ConfirmParameter.Execute(null);
        Assert.NotNull(editor.NewParameter);
        Assert.Equal(Code, editor.Code);
    }

    [Theory]
    [InlineData("quality.duplicates")]
    [InlineData("delta.merge")]
    [InlineData("file.parquet")]
    public void Copia_de_receita_do_catalogo_preserva_tudo_e_nao_muda_a_original(string id)
    {
        var original = session.Library.Find(id)!;
        var before = RecipeWriter.Write(original);
        var editor = Open(new(EditorIntent.Duplicate, original));
        Assert.False(editor.HasChanges);
        Assert.EndsWith("(cópia)", editor.Title, StringComparison.Ordinal);
        Assert.True(editor.Save());

        var copy = Assert.Single(app.Open().Library.Index.Recipes, r => r.IsPersonal);
        Assert.NotEqual(id, copy.Id);
        Assert.Equal(before, RecipeWriter.Write(copy with { Id = id, Title = original.Title, Revision = original.Revision }));
        Assert.Equal(before, RecipeWriter.Write(session.Library.Find(id)!));
        foreach (var variant in original.Variants)
        {
            var values = original.Parameters.ToDictionary(p => p.Id, p => p.ExampleFor(variant.Targets[0]));
            var twin = copy.Variants.Single(v => v.Output == variant.Output && v.Targets.SequenceEqual(variant.Targets));
            Assert.Equal(
                RecipeRenderer.Render(original, variant, variant.Targets[0], values).Code,
                RecipeRenderer.Render(copy, twin, variant.Targets[0], values).Code);
        }
    }

    [Theory]
    [InlineData("Listar arquivos no Databricks")]
    [InlineData("Consulta SQL de vendas")]
    [InlineData("Notebook Databricks")]
    public void Receita_recem_salva_aparece_mesmo_com_nome_de_filtro_no_titulo(string title)
    {
        var recipe = Save(title, "x = 1");
        session.Palette.Reveal(new(recipe, ""));
        Assert.Equal(recipe.Id, session.Palette.Selected?.Recipe.Id);
    }

    [Fact]
    public void Editar_mantem_identificador_favorito_e_aumenta_a_revisao()
    {
        var recipe = Save("Antiga", "x = 1");
        session.UserData.SetFavorite(recipe.Id, true);
        var editor = Open(new(EditorIntent.Edit, recipe));
        editor.Title = "Nova";
        editor.Aliases = "apelido um; apelido dois, apelido um";
        Assert.True(editor.Save());

        session.Search("apelido dois");
        var edited = session.Palette.Selected!;
        Assert.Equal((recipe.Id, "Nova", 2), (edited.Recipe.Id, edited.Recipe.Title, edited.Recipe.Revision));
        Assert.Equal(["apelido um", "apelido dois"], edited.Recipe.Aliases);
        Assert.True(edited.IsFavorite);
        Assert.Single(Directory.GetFiles(app.Recipes));
    }

    [Fact]
    public void Fechar_com_mudancas_pergunta_e_descartar_nao_grava()
    {
        var recipe = Save("Original", "x = 1");
        var editor = Open(new(EditorIntent.Edit, recipe));
        var closed = false;
        Assert.True(editor.ConfirmClose(() => closed = true));

        editor.Code = "x = 2";
        Assert.False(editor.ConfirmClose(() => closed = true));
        Assert.False(closed);
        Assert.Equal(("Salvar", "Descartar"), (editor.Question!.ConfirmLabel, editor.Question.AlternativeLabel));
        editor.Question.Dismiss.Execute(null);
        Assert.Null(editor.Question);
        Assert.Equal("x = 2", editor.Code);

        editor.ConfirmClose(() => closed = true);
        editor.Question!.Alternative!.Execute(null);
        Assert.True(closed);
        Assert.Equal("x = 1", app.Open().Library.Find(recipe.Id)!.Variants[0].Body.Source);
    }

    [Fact]
    public void Excluir_pede_confirmacao_e_remove_o_arquivo()
    {
        var recipe = Save("Descartável", "x = 1");
        var editor = Open(new(EditorIntent.Edit, recipe));
        Recipe? deleted = null;
        editor.Deleted += (_, r) => deleted = r;
        editor.DeleteCommand.Execute(null);
        Assert.NotNull(session.Library.Find(recipe.Id));
        editor.Question!.Confirm.Execute(null);
        Assert.Equal(recipe.Id, deleted!.Id);
        Assert.Null(session.Library.Find(recipe.Id));
        Assert.Empty(Directory.GetFiles(app.Recipes));
    }

    [Fact]
    public void Trocar_a_linguagem_so_mantem_destinos_que_a_executam()
    {
        var editor = Open(new(EditorIntent.New, null));
        editor.Title = "Consulta";
        editor.Code = "SELECT 1";
        editor.Targets.Single(t => t.Label == "Notebook Fabric").IsSelected = true;
        editor.Languages.Single(l => l.Label == "T-SQL").IsSelected = true;
        Assert.DoesNotContain(editor.Targets, t => t.IsSelected);
        editor.Targets.Single(t => t.Label == "Warehouse").IsSelected = true;
        Assert.True(editor.Save());
        var recipe = Assert.Single(session.Library.Index.Recipes, r => r.IsPersonal);
        Assert.Equal((Output.TSql, Target.FabricWarehouse), (recipe.Variants[0].Output, Assert.Single(recipe.Variants[0].Targets)));
    }

    [Fact]
    public void Mais_de_uma_versao_compartilha_os_campos()
    {
        var editor = Open(new(EditorIntent.New, null));
        ApplyEdits(editor);
        editor.Title = "Duas versões";
        editor.Code = "spark.table(\"a.b\")";
        editor.SetSelection(13, 3);
        editor.ParametrizeCommand.Execute(null);
        editor.ConfirmParameter.Execute(null);
        editor.MissingLanguages()[0].Options.Single(o => o.Label == "Spark SQL").IsSelected = true;
        Assert.True(editor.HasSeveralVariants);
        Assert.False(editor.Save());
        Assert.Contains("Spark SQL", editor.CodeProblem, StringComparison.Ordinal);

        editor.Code = "SELECT * FROM {{tabela|sparkTable}}";
        Assert.True(editor.Save());
        session.Search("duas versoes");
        session.Fill("tabela", "x.y");
        session.Choose(Output.SparkSql);
        Assert.Equal("SELECT * FROM `x`.`y`", session.Palette.Detail!.Result.Code);
        session.Choose(Output.PySpark);
        Assert.Equal("spark.table(\"x.y\")", session.Palette.Detail.Result.Code);
    }

    /// <summary>A versão gerada segue a origem, então os destinos das duas nunca se separam.</summary>
    [Fact]
    public void Destinos_da_versao_gerada_acompanham_a_origem()
    {
        var recipe = session.Library.Index.Recipes.First(r =>
            r.Variants.Any(v => v.DeriveFrom == Output.SparkSql) && r.Variants.First(v => v.Output == Output.SparkSql).Targets.Count > 1);
        var editor = Open(new(EditorIntent.Duplicate, recipe));
        editor.Languages.Single(l => l.Label == Output.PythonSql.Info().Label).IsSelected = true;
        Assert.False(editor.IsEditable);
        Assert.Empty(editor.Targets);

        editor.Languages.Single(l => l.Label == Output.SparkSql.Info().Label).IsSelected = true;
        foreach (var target in editor.Targets.Where(t => t.IsSelected).ToList())
        {
            target.IsSelected = false;
            Assert.True(editor.HasChanges);
        }

        Assert.True(editor.Save());
        var copy = session.Library.Index.Recipes.Single(r => r.IsPersonal);
        Assert.Equal(
            copy.Variants.Single(v => v.Output == Output.SparkSql).Targets,
            copy.Variants.Single(v => v.Output == Output.PythonSql).Targets);
    }

    [Fact]
    public void Marcador_digitado_errado_e_avisado_antes_de_salvar()
    {
        var editor = Open(new(EditorIntent.New, null, "Vendas"));
        ApplyEdits(editor);
        editor.Code = "spark.table(\"a.b\")";
        editor.SetSelection(13, 3);
        editor.ParametrizeCommand.Execute(null);
        editor.ConfirmParameter.Execute(null);
        editor.Code = "spark.table(\"{{ tabela }}\")";
        Assert.False(editor.Save());
        Assert.Contains("{{ tabela }}", editor.CodeProblem, StringComparison.Ordinal);
    }

    /// <summary>Quem esqueceu de escolher a linguagem antes de criar os campos não precisa refazê-los.</summary>
    [Fact]
    public void Trocar_a_linguagem_leva_os_campos_para_os_formatos_dela()
    {
        var editor = Open(new(EditorIntent.New, null, "Vendas"));
        ApplyEdits(editor);
        editor.Code = "WHERE status = \"Em aberto\"";
        editor.SetSelection(16, 9);
        editor.ParametrizeCommand.Execute(null);
        editor.ConfirmParameter.Execute(null);
        Assert.Equal("WHERE status = {{valor|pyString}}", editor.Code);

        Choose(Output.TSql);
        Assert.Equal("WHERE status = {{valor|tsqlString}}", editor.Code);
        Assert.Equal("WHERE status = 'Em aberto'", editor.Preview!.Result.Code);

        // Sem formato equivalente, a mensagem diz o que fazer.
        Choose(Output.Text);
        Assert.False(editor.Save());
        Assert.Contains("O campo Valor foi criado para outra linguagem", editor.CodeProblem, StringComparison.Ordinal);

        Choose(Output.Scala);
        Assert.Equal("WHERE status = {{valor|scalaString}}", editor.Code);
        Assert.True(editor.Save());

        void Choose(Output output) => editor.Languages.Single(l => l.Label == output.Info().Label).IsSelected = true;
    }

    [Fact]
    public void Apagar_o_ultimo_campo_a_mao_devolve_as_chaves_do_codigo()
    {
        var editor = Open(new(EditorIntent.New, null, "Modelo"));
        ApplyEdits(editor);
        editor.Code = "texto = \"{{campo|valor}}\"\nuf = \"SP\"";
        editor.SetSelection(editor.Code.IndexOf("SP", StringComparison.Ordinal), 2);
        editor.ParametrizeCommand.Execute(null);
        editor.ConfirmParameter.Execute(null);
        Assert.Contains("{{!campo|valor}}", editor.Code, StringComparison.Ordinal);

        editor.Code = "texto = \"{{!campo|valor}}\"";
        Assert.True(editor.Save());
        session.Search("modelo");
        Assert.Equal("texto = \"{{campo|valor}}\"", session.Palette.Detail!.Result.Code);
    }

    [Fact]
    public void Campo_novo_nao_toma_um_nome_que_o_codigo_ja_usa_entre_chaves()
    {
        var editor = Open(new(EditorIntent.New, null, "Modelo"));
        ApplyEdits(editor);
        editor.Code = "{{ tabela }} = spark.table(\"a.b\")";
        editor.SetSelection(editor.Code.IndexOf("a.b", StringComparison.Ordinal), 3);
        editor.ParametrizeCommand.Execute(null);
        editor.ConfirmParameter.Execute(null);
        Assert.Equal("{{ tabela }} = spark.table(\"{{tabela_2|sparkName}}\")", editor.Code);
        Assert.True(editor.Save());
    }

    [Fact]
    public void Tipo_que_mudaria_o_codigo_e_recusado_no_formulario()
    {
        var editor = Open(new(EditorIntent.New, null, "Filtro"));
        ApplyEdits(editor);
        editor.Code = "df.select(\"uf\", total)";
        editor.SetSelection(10, 11);
        editor.ParametrizeCommand.Execute(null);
        Assert.Equal(ParameterType.Text, editor.NewParameter!.Type);
        editor.NewParameter.Type = ParameterType.Columns;
        Assert.Contains("mistura", editor.NewParameterProblem, StringComparison.Ordinal);
        editor.ConfirmParameter.Execute(null);
        Assert.Equal("df.select(\"uf\", total)", editor.Code);
    }

    [Fact]
    public void Falha_ao_gravar_mantem_o_editor_aberto_com_tudo_preenchido()
    {
        var recipe = Save("Travada", "x = 1");
        var editor = Open(new(EditorIntent.Edit, recipe));
        var saved = false;
        editor.Saved += (_, _) => saved = true;
        editor.Code = "x = 2";
        using (new FileStream(Path.Combine(app.Recipes, recipe.Id + ".json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(editor.Save());
        }

        Assert.False(saved);
        Assert.NotNull(editor.Status);
        Assert.Equal("x = 2", editor.Code);
        Assert.True(editor.HasChanges);
        Assert.True(editor.Save());
    }

    private EditorViewModel Open(EditorRequest request) => new(session.Library, request, Output.PySpark);

    private Recipe Save(string title, string code)
    {
        var editor = Open(new(EditorIntent.New, null, title));
        editor.Code = code;
        Assert.True(editor.Save());
        return session.Library.Index.Recipes.Single(r => r.Title == title);
    }

    /// <summary>Faz o papel da caixa de texto, que aplica as trocas para manter o Ctrl + Z.</summary>
    private static void ApplyEdits(EditorViewModel editor) =>
        editor.CodeEditsRequested += (_, edits) => editor.Code = Parametrizer.Apply(editor.Code, edits);
}
