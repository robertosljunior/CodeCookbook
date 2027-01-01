using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Tests;

/// <summary>Leitura tipada dos campos: o que é aceito, o que é recusado e a correção sugerida.</summary>
public sealed class ParameterReaderTests
{
    [Theory]
    [InlineData("bronze.pedidos", Target.FabricNotebook, "bronze.pedidos")]
    [InlineData("  vendas . lake . dbo . pedidos ", Target.FabricNotebook, "vendas.lake.dbo.pedidos")]
    [InlineData("principal.vendas.pedidos", Target.DatabricksNotebook, "principal.vendas.pedidos")]
    [InlineData("dbo.pedidos", Target.FabricWarehouse, "dbo.pedidos")]
    [InlineData("pedidos", Target.FabricEndpoint, "pedidos")]
    [InlineData("região.situação", Target.FabricNotebook, "região.situação")]
    public void Nome_de_tabela_valido_e_aceito_como_foi_digitado(string typed, Target target, string expected)
    {
        var reading = Read(ParameterType.Table, typed, target);
        Assert.Null(reading.Issue);
        Assert.Equal(expected, reading.Value!.Text);
    }

    [Theory]
    [InlineData("a.b.c.d.e", Target.FabricNotebook, "até 4 partes")]
    [InlineData("ws.lake.dbo.pedidos", Target.DatabricksNotebook, "até 3 partes")]
    [InlineData("lake.dbo.pedidos", Target.FabricWarehouse, "schema.tabela")]
    [InlineData("lake.dbo.pedidos", Target.FabricEndpoint, "schema.tabela")]
    [InlineData("bronze..pedidos", Target.FabricNotebook, "ponto sobrando")]
    [InlineData(".pedidos", Target.FabricNotebook, "ponto sobrando")]
    [InlineData("`bronze`.`pedidos`", Target.FabricNotebook, "sem crases")]
    [InlineData("[dbo].[pedidos]", Target.FabricWarehouse, "sem crases")]
    [InlineData("bronze.pedidos-2024", Target.FabricNotebook, "“-”")]
    [InlineData("bronze.meus pedidos", Target.FabricNotebook, "tem espaço")]
    [InlineData("bronze.2024", Target.FabricNotebook, "começa com número")]
    [InlineData("bronze.pedidos; DROP TABLE x", Target.FabricNotebook, "nomes usam letras")]
    [InlineData("bronze.pedidos\nbronze.itens", Target.FabricNotebook, "nomes usam letras")]
    public void Nome_de_tabela_recusado_explica_o_motivo(string typed, Target target, string expected)
    {
        var issue = Read(ParameterType.Table, typed, target).Issue;
        Assert.Equal(IssueKind.Invalid, issue!.Kind);
        Assert.Contains(expected, issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Limite_de_partes_da_receita_vale_mesmo_quando_o_destino_aceita_mais()
    {
        var parameter = Parameter(ParameterType.Table) with { MaxParts = 3 };
        Assert.Null(ParameterReader.Read(parameter, "lake.dbo.pedidos", Target.FabricNotebook).Issue);
        Assert.Contains("até 3 partes", ParameterReader.Read(parameter, "ws.lake.dbo.pedidos", Target.FabricNotebook).Issue!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("loja_id, pedido_id")]
    [InlineData("loja_id,pedido_id")]
    [InlineData("loja_id\tpedido_id")]
    [InlineData("loja_id\tpedido_id\r\n")]
    [InlineData("loja_id\r\npedido_id\r\n")]
    [InlineData("loja_id\rpedido_id")]
    [InlineData("  loja_id ,  pedido_id  ")]
    [InlineData("\uFEFFloja_id, pedido_id")]
    public void Lista_colada_de_varias_origens_vira_as_mesmas_colunas(string typed)
    {
        var reading = Read(ParameterType.Columns, typed);
        Assert.Null(reading.Issue);
        Assert.Equal(["loja_id", "pedido_id"], reading.Value!.Parts);
    }

    [Theory]
    [InlineData("loja_id,", "depois do último separador")]
    [InlineData("loja_id,,pedido_id", "coluna vazia")]
    [InlineData(",loja_id", "coluna vazia")]
    [InlineData("loja_id\n\npedido_id", "coluna vazia")]
    [InlineData("loja_id, loja_id", "está repetida")]
    [InlineData("loja_id, LOJA_ID", "repete “loja_id”")]
    [InlineData("loja_id pedido_id", "Separe as colunas com vírgula: loja_id, pedido_id.")]
    [InlineData("p.loja_id", "sem prefixo de tabela")]
    [InlineData("*", "asterisco")]
    [InlineData("\"loja_id\"", "sem crases")]
    [InlineData("loja id", "Separe as colunas com vírgula")]
    [InlineData("preço$", "“$”")]
    public void Lista_com_problema_sugere_a_correcao(string typed, string expected) =>
        Assert.Contains(expected, Read(ParameterType.Columns, typed).Issue!.Message, StringComparison.Ordinal);

    [Fact]
    public void Acentos_em_forma_decomposta_viram_a_forma_comum()
    {
        var reading = Read(ParameterType.Columns, "situac\u0327a\u0303o, regia\u0303o");
        Assert.Equal(["situação", "região"], reading.Value!.Parts);
    }

    [Fact]
    public void Nome_criado_pela_receita_nao_pode_ser_usado_como_coluna()
    {
        var parameter = Parameter(ParameterType.Columns) with { Reserved = ["qtd_linhas"] };
        Assert.Contains("já é o nome de uma coluna criada", ParameterReader.Read(parameter, "id, QTD_LINHAS", Target.FabricNotebook).Issue!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Limite_de_tamanho_do_nome_depende_do_destino()
    {
        var name = new string('a', 200);
        Assert.Null(Read(ParameterType.Column, name).Issue);
        Assert.Contains("até 128", Read(ParameterType.Column, name, Target.FabricWarehouse).Issue!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("10", 10)]
    [InlineData(" 1000 ", 1000)]
    public void Inteiro_valido(string typed, int expected) =>
        Assert.Equal(expected, ParameterReader.Read(Parameter(ParameterType.Integer) with { Max = 1000 }, typed, Target.FabricNotebook).Value!.Number);

    [Theory]
    [InlineData("0", "de 1 a 1.000")]
    [InlineData("1001", "de 1 a 1.000")]
    [InlineData("99999999999999", "de 1 a 1.000")]
    [InlineData("-5", "número inteiro")]
    [InlineData("1.000", "número inteiro")]
    [InlineData("10 linhas", "número inteiro")]
    [InlineData("007", "zero à esquerda")]
    [InlineData("١٠", "número inteiro")]
    public void Inteiro_invalido(string typed, string expected) =>
        Assert.Contains(expected, ParameterReader.Read(Parameter(ParameterType.Integer) with { Max = 1000 }, typed, Target.FabricNotebook).Issue!.Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("-7", -7, null)]
    [InlineData("0", 0, null)]
    [InlineData("-366", null, "de -365 a 0")]
    [InlineData("1", null, "de -365 a 0")]
    [InlineData("-", null, "sinal de menos")]
    [InlineData("-07", null, "zero à esquerda")]
    public void Inteiro_negativo_vale_quando_a_receita_permite(string typed, int? expected, string? problem)
    {
        var reading = ParameterReader.Read(Parameter(ParameterType.Integer) with { Min = -365, Max = 0 }, typed, Target.FabricNotebook);
        Assert.Equal(expected, reading.Value?.Number);
        Assert.Equal(problem is null, reading.Issue is null);
        Assert.Contains(problem ?? "", reading.Issue?.Message ?? "", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("3000000000", "de 1 a 2.147.483.647")]
    [InlineData("0", "a partir de 1")]
    public void Inteiro_sem_maximo_explica_o_limite_certo(string typed, string expected) =>
        Assert.Contains(expected, Read(ParameterType.Integer, typed).Issue!.Message, StringComparison.Ordinal);

    [Theory]
    [InlineData(" - ", " - ", true)]
    [InlineData(" ", " ", true)]
    [InlineData("Natal\r\n", "Natal", false)]
    [InlineData("\uFEFFNatal", "Natal", false)]
    [InlineData("São\u00A0Paulo", "São\u00A0Paulo", true)]
    [InlineData("São Paulo", "São Paulo", false)]
    public void Texto_guarda_os_espacos_e_avisa(string typed, string expected, bool warns)
    {
        var reading = Read(ParameterType.Text, typed);
        Assert.Equal(expected, reading.Value!.Text);
        Assert.Equal(warns, reading.Advice is not null);

        // O valor que a própria receita usa de exemplo não precisa de aviso.
        Assert.Null(ParameterReader.Read(Parameter(ParameterType.Text) with { Example = expected }, typed, Target.FabricNotebook).Advice);
    }

    [Fact]
    public void Espaco_especial_no_caminho_gera_aviso() =>
        Assert.Contains("espaço especial", Read(ParameterType.Path, "Files/vendas\u00A02024").Advice!.Message, StringComparison.Ordinal);

    /// <summary>Na ponta de um nome colado essas marcas não significam nada, e o resultado é o que a pessoa vê.</summary>
    [Theory]
    [InlineData(ParameterType.Path)]
    [InlineData(ParameterType.Table)]
    [InlineData(ParameterType.Columns)]
    [InlineData(ParameterType.Text)]
    public void Marca_invisivel_nas_pontas_e_descartada_e_no_meio_e_recusada(ParameterType type)
    {
        foreach (var mark in new[] { '\u200E', '\u200F', '\u061C', '\u00AD', '\u202A', '\u200B' })
        {
            Assert.Equal("vendas", Read(type, $"{mark}vendas{mark}").Value?.Text);
            Assert.Contains("caractere invisível", Read(type, $"ven{mark}das").Issue!.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Emoji_composto_e_aceito_e_a_mesma_juncao_em_uma_palavra_nao()
    {
        Assert.Equal("👩\u200D💻 e ❤\uFE0F\u200D🔥", Read(ParameterType.Text, "👩\u200D💻 e ❤\uFE0F\u200D🔥").Value!.Text);
        Assert.Contains("depois de “ven”", Read(ParameterType.Text, "ven\u200Ddas").Issue!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Files/vendas/2024", Target.FabricNotebook, null)]
    [InlineData("/Volumes/principal/vendas/arquivos/2024", Target.DatabricksNotebook, null)]
    [InlineData("abfss://dados@conta.dfs.core.windows.net/vendas", Target.FabricNotebook, null)]
    [InlineData("Files/vendas/2024", Target.DatabricksNotebook, "é do Fabric")]
    [InlineData("/Volumes/a/b/c", Target.FabricNotebook, "é do Databricks")]
    [InlineData("/lakehouse/default/Files/vendas", Target.FabricNotebook, "para pandas")]
    [InlineData("Tables/vendas", Target.FabricNotebook, "tabelas Delta")]
    [InlineData(@"C:\dados\vendas", Target.FabricNotebook, "do Windows")]
    [InlineData(@"\\servidor\dados", Target.DatabricksNotebook, "do Windows")]
    [InlineData("Files/vendas/*.parquet", Target.FabricNotebook, "curingas")]
    public void Caminho_e_aceito_e_o_aviso_nao_impede_a_copia(string typed, Target target, string? expectedAdvice)
    {
        var reading = Read(ParameterType.Path, typed, target);
        Assert.Null(reading.Issue);
        Assert.Equal(typed, reading.Value!.Text);
        if (expectedAdvice is null)
        {
            Assert.Null(reading.Advice);
        }
        else
        {
            Assert.Contains(expectedAdvice, reading.Advice!.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("\"Files/vendas\"", "sem as aspas")]
    [InlineData("Files/vendas\nFiles/itens", "uma única linha")]
    [InlineData("Files/ven\u200Bdas", "invisível")]
    [InlineData("Files/ven\u202Edas", "invisível")]
    [InlineData("Files/ven\u2028das", "invisível")]
    public void Caminho_recusado(string typed, string expected) =>
        Assert.Contains(expected, Read(ParameterType.Path, typed).Issue!.Message, StringComparison.Ordinal);

    [Fact]
    public void So_par_UTF_16_completo_e_aceito_no_caminho()
    {
        // Montado na execução porque um atributo de teste não guarda metade de um par.
        const string Chart = "📊";
        Assert.Null(Read(ParameterType.Path, $"Files/relatório {Chart}/2024").Issue);
        Assert.Equal(IssueKind.Invalid, Read(ParameterType.Path, $"Files/{Chart[0]}/2024").Issue?.Kind);
        Assert.Equal(IssueKind.Invalid, Read(ParameterType.Path, $"Files/{Chart[1]}").Issue?.Kind);
        Assert.All(Enum.GetValues<ParameterType>(), type => Assert.Contains("danificado", Read(type, $"a{Chart[0]}").Issue!.Message, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Target.FabricNotebook, null, "Aceita até workspace.lakehouse.schema.tabela. Respeite as maiúsculas do nome.")]
    [InlineData(Target.FabricNotebook, 3, "Aceita até lakehouse.schema.tabela. Respeite as maiúsculas do nome.")]
    [InlineData(Target.DatabricksNotebook, null, "Aceita até catálogo.schema.tabela.")]
    [InlineData(Target.DatabricksNotebook, 3, "Aceita até catálogo.schema.tabela.")]
    [InlineData(Target.FabricWarehouse, null, "Use schema.tabela. O schema padrão é dbo. Respeite as maiúsculas do nome.")]
    [InlineData(Target.FabricEndpoint, null, "Use schema.tabela. O schema padrão é dbo. Respeite as maiúsculas do nome.")]
    [InlineData(Target.Generic, null, "")]
    public void Ajuda_da_tabela_segue_a_convencao_do_destino(Target target, int? maxParts, string expected)
    {
        var parameter = Parameter(ParameterType.Table) with { MaxParts = maxParts };
        Assert.Equal(expected, parameter.HelpFor(target));
        Assert.Equal("Própria.", (parameter with { Help = "Própria." }).HelpFor(target));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n")]
    [InlineData(null)]
    public void Vazio_e_pendencia_no_obrigatorio_e_ausencia_no_opcional(string? typed)
    {
        // Em um texto livre, só espaços já é um valor, como o separador de concat_ws.
        foreach (var type in Enum.GetValues<ParameterType>().Where(t => t != ParameterType.Text || typed != "   "))
        {
            Assert.Equal(IssueKind.Missing, Read(type, typed).Issue!.Kind);
            var optional = ParameterReader.Read(Parameter(type) with { Required = false }, typed, Target.FabricNotebook);
            Assert.Null(optional.Issue);
            Assert.Null(optional.Value);
        }
    }

    [Fact]
    public void Origem_e_destino_iguais_sao_recusados_sem_diferenciar_maiusculas()
    {
        var (source, target) = (Parameter(ParameterType.Table) with { Id = "origem", Label = "Origem" }, Parameter(ParameterType.Table) with { Id = "destino", Label = "Destino" });
        var (a, b) = (Read(ParameterType.Table, "bronze.pedidos").Value!, Read(ParameterType.Table, "Bronze.PEDIDOS").Value!);
        Assert.Equal("Destino e origem são a mesma tabela. Informe tabelas diferentes.", ParameterReader.CheckDistinct(target, b, source, a)!.Message);
    }

    [Theory]
    [InlineData("pedidos", "bronze.pedidos", true)]
    [InlineData("bronze.pedidos", "lake.bronze.pedidos", true)]
    [InlineData("itens", "bronze.pedidos", false)]
    [InlineData("prata.pedidos", "bronze.pedidos", false)]
    public void Nome_curto_que_pode_ser_a_mesma_tabela_gera_aviso(string left, string right, bool warns)
    {
        var parameter = Parameter(ParameterType.Table);
        var advice = ParameterReader.AdviseSameTable(parameter, Read(ParameterType.Table, left).Value!, parameter, Read(ParameterType.Table, right).Value!);
        Assert.Equal(warns, advice is not null);
    }

    private static ParameterReading Read(ParameterType type, string? text, Target target = Target.FabricNotebook) =>
        ParameterReader.Read(Parameter(type), text, target);

    private static RecipeParameter Parameter(ParameterType type) => new() { Id = "campo", Label = "Campo", Type = type };
}
