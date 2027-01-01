using System.Text.RegularExpressions;
using CodeCookbook.Core.Highlighting;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;

namespace CodeCookbook.Core.Tests;

/// <summary>
/// "Transformar em parâmetro" não pode mudar o código de quem colou: com o valor original no campo, o
/// resultado precisa ser o mesmo texto.
/// </summary>
public sealed class ParametrizerTests
{
    [Fact]
    public void Host_do_OneLake_selecionado_dentro_da_uri_e_texto()
    {
        const string host = "onelake.dfs.fabric.microsoft.com";
        const string code = "pasta = \"abfss://Exemplo@" + host + "/Demo.Lakehouse/Files/\"";
        var start = code.IndexOf(host, StringComparison.Ordinal);
        Assert.Equal(ParameterType.Text, Parametrizer.Suggest(code, start, host.Length, Output.PySpark)!.Type);
    }

    [Fact]
    public void Colchetes_de_indice_em_Python_fazem_parte_do_trecho()
    {
        const string code = "dados[chave]";
        var suggestion = Parametrizer.Suggest(code, 5, 7, Output.PySpark);
        Assert.NotNull(suggestion);
        Assert.Equal(ParameterType.Text, suggestion.Type);
        Assert.Equal("[chave]", suggestion.Value);
        Assert.Equal("chave", Parametrizer.ValueOf("[chave]", 0, 7, ParameterType.Column, Output.TSql));
    }

    /// <summary>O trecho entre « e » é a seleção.</summary>
    public static TheoryData<string, Output, ParameterType, string, string> Cases => new()
    {
        { "df = spark.table(\"«bronze.vendas»\")", Output.PySpark, ParameterType.Table, "bronze.vendas", "df = spark.table(\"{{x|sparkName}}\")" },
        { "df = spark.table(«\"bronze.vendas\"»)", Output.PySpark, ParameterType.Table, "bronze.vendas", "df = spark.table(\"{{x|sparkName}}\")" },
        { "SELECT * FROM «bronze.vendas» WHERE a = 1", Output.SparkSql, ParameterType.Table, "bronze.vendas", "SELECT * FROM {{x|sparkName}} WHERE a = 1" },
        { "SELECT * FROM «`bronze`.`vendas`»", Output.SparkSql, ParameterType.Table, "bronze.vendas", "SELECT * FROM {{x|sparkTable}}" },
        { "SELECT * FROM «[dbo].[vendas]»", Output.TSql, ParameterType.Table, "dbo.vendas", "SELECT * FROM {{x|tsqlTable}}" },
        { "SELECT * FROM «vendas»", Output.SparkSql, ParameterType.Table, "vendas", "SELECT * FROM {{x|sparkName}}" },
        { "df.groupBy(\"«filial»\")", Output.PySpark, ParameterType.Column, "filial", "df.groupBy(\"{{x|plain}}\")" },
        { "df.groupBy(«\"loja_id\", \"pedido_id\"»)", Output.PySpark, ParameterType.Columns, "loja_id, pedido_id", "df.groupBy({{x|pyColumns}})" },
        { "df.groupBy(«\"loja_id\", \"pedido_id\"»)", Output.Scala, ParameterType.Columns, "loja_id, pedido_id", "df.groupBy({{x|scalaColumns}})" },
        { "GROUP BY «loja_id, pedido_id»", Output.SparkSql, ParameterType.Columns, "loja_id, pedido_id", "GROUP BY {{x|sparkName}}" },
        { "GROUP BY «`loja_id`, `pedido_id`»", Output.SparkSql, ParameterType.Columns, "loja_id, pedido_id", "GROUP BY {{x|sparkColumns}}" },
        { "df.limit(«100»)", Output.PySpark, ParameterType.Integer, "100", "df.limit({{x|integer}})" },
        { "spark.read.parquet(\"«Files/vendas/2024»\")", Output.PySpark, ParameterType.Path, "Files/vendas/2024", "spark.read.parquet({{x|pyString}})" },
        { "spark.read.parquet('«Files/vendas/2024»')", Output.PySpark, ParameterType.Path, "Files/vendas/2024", "spark.read.parquet({{x|pyString}})" },
        { "WHERE status = '«Em aberto!»'", Output.TSql, ParameterType.Text, "Em aberto!", "WHERE status = {{x|tsqlString}}" },
        { "WHERE nome = '«d''água, fria»'", Output.TSql, ParameterType.Text, "d'água, fria", "WHERE nome = {{x|tsqlString}}" },
        { "WHERE nome = '«d''água, fria»'", Output.SparkSql, ParameterType.Text, "d''água, fria", "WHERE nome = '{{x|plain}}'" },
        { "WHERE status = '«aberto»'", Output.SparkSql, ParameterType.Text, "aberto", "WHERE status = {{x|sparkString}}" },
        { "WHERE cidade = '«Natal, Recife»'", Output.TSql, ParameterType.Text, "Natal, Recife", "WHERE cidade = {{x|tsqlString}}" },
        { "SELECT \"«filial»\" FROM x", Output.TSql, ParameterType.Column, "filial", "SELECT \"{{x|plain}}\" FROM x" },
        { "df.where(F.col(\"status\") == \"«aberto»\")", Output.PySpark, ParameterType.Text, "aberto", "df.where(F.col(\"status\") == {{x|pyString}})" },
        { "df.withColumn(\"uf\", F.lit(\"«SP»\"))", Output.PySpark, ParameterType.Text, "SP", "df.withColumn(\"uf\", F.lit({{x|pyString}}))" },
        { "df.join(b, on=\"«loja_id»\")", Output.PySpark, ParameterType.Column, "loja_id", "df.join(b, on=\"{{x|plain}}\")" },
        { "spark.sql(\"SELECT 1 FROM t WHERE uf = '«SP»'\")", Output.PySpark, ParameterType.Text, "SP", "spark.sql(\"SELECT 1 FROM t WHERE uf = '{{x|plain}}'\")" },
        { "spark.sql(\"SELECT 1 FROM «bronze.t»\")", Output.PySpark, ParameterType.Table, "bronze.t", "spark.sql(\"SELECT 1 FROM {{x|sparkName}}\")" },
        { "df = spark.table(\"«`bronze`.`vendas`»\")", Output.PySpark, ParameterType.Table, "bronze.vendas", "df = spark.table(\"{{x|sparkTable}}\")" },
        { "spark.sql(\"SELECT «`a`, `b`» FROM t\")", Output.Scala, ParameterType.Columns, "a, b", "spark.sql(\"SELECT {{x|sparkColumns}} FROM t\")" },
        { "SELECT 1 FROM «`loja`.`vendas`»", Output.Text, ParameterType.Table, "loja.vendas", "SELECT 1 FROM {{x|sparkTable}}" },
        { "WHERE codigo = '«007»'", Output.SparkSql, ParameterType.Text, "007", "WHERE codigo = {{x|sparkString}}" },
        { "WHERE ativo = «0»", Output.SparkSql, ParameterType.Text, "0", "WHERE ativo = {{x|plain}}" },
        { "x = \"«C:\\\\dados\\nfim»\"", Output.PySpark, ParameterType.Path, "C:\\\\dados\\nfim", "x = \"{{x|plain}}\"" },
        { "x = r\"«a''b!»\"", Output.PySpark, ParameterType.Text, "a''b!", "x = {{x|pyString}}" },
        { "x = f\"{a} «Em aberto!»\"", Output.PySpark, ParameterType.Text, "Em aberto!", "x = f\"{a} {{x|plain}}\"" },

        // Textos em SQL são valores. Virar uma lista de colunas tiraria as aspas deles.
        { "WHERE uf IN («'SP', 'RJ'»)", Output.SparkSql, ParameterType.Text, "'SP', 'RJ'", "WHERE uf IN ({{x|plain}})" },
        { "WHERE uf IN ('«SP', 'RJ»')", Output.TSql, ParameterType.Text, "'SP', 'RJ'", "WHERE uf IN ({{x|plain}})" },
        { "spark.sql(\"SELECT 1 FROM t WHERE uf IN («'SP', 'RJ'»)\")", Output.PySpark, ParameterType.Text, "'SP', 'RJ'", "spark.sql(\"SELECT 1 FROM t WHERE uf IN ({{x|plain}})\")" },
        { "df.filter(\"uf IN («'SP', 'RJ'»)\")", Output.PySpark, ParameterType.Text, "'SP', 'RJ'", "df.filter(\"uf IN ({{x|plain}})\")" },
        { "df.where(F.col(\"uf\").isin(«\"SP\", \"RJ\"»))", Output.PySpark, ParameterType.Text, "\"SP\", \"RJ\"", "df.where(F.col(\"uf\").isin({{x|plain}}))" },

        // A vírgula das pontas fica no código.
        { "df.groupBy(\n    «\"loja_id\",\n    \"pedido_id\",»\n)", Output.PySpark, ParameterType.Columns, "loja_id, pedido_id", "df.groupBy(\n    {{x|pyColumns}},\n)" },
        { "SELECT «a, b,» c FROM t", Output.SparkSql, ParameterType.Columns, "a, b", "SELECT {{x|sparkName}}, c FROM t" },
        { "SELECT a«, b, c» FROM t", Output.TSql, ParameterType.Columns, "b, c", "SELECT a, {{x|tsqlName}} FROM t" },

        // Uma lista que mistura variável e texto não é uma lista de colunas.
        { "df.select(«\"loja_id\", total, \"pedido_id\"»)", Output.PySpark, ParameterType.Text, "\"loja_id\", total, \"pedido_id\"", "df.select({{x|plain}})" },
        { "df.select(«loja, pedido»)", Output.PySpark, ParameterType.Columns, "loja, pedido", "df.select({{x|plain}})" },
        { "x = \"«a, b»\"", Output.PySpark, ParameterType.Columns, "a, b", "x = \"{{x|plain}}\"" },

        // Entre aspas um número pode ser um código com zeros à esquerda.
        { "df.where(F.col(\"cep\") == \"«59000»\")", Output.PySpark, ParameterType.Text, "59000", "df.where(F.col(\"cep\") == {{x|pyString}})" },
        { "spark.read.parquet(\"Files/vendas/2024/«11»\")", Output.PySpark, ParameterType.Text, "11", "spark.read.parquet(\"Files/vendas/2024/{{x|plain}}\")" },
        { "spark.sql(\"SELECT 1 FROM t LIMIT «100»\")", Output.Scala, ParameterType.Integer, "100", "spark.sql(\"SELECT 1 FROM t LIMIT {{x|integer}}\")" },

        // Separadores guardam os espaços e a vírgula.
        { "F.concat_ws(«\" - \"», \"a\", \"b\")", Output.PySpark, ParameterType.Text, " - ", "F.concat_ws({{x|pyString}}, \"a\", \"b\")" },
        { "F.split(\"nome\", \"«,»\")", Output.PySpark, ParameterType.Text, ",", "F.split(\"nome\", {{x|pyString}})" },
        { "F.to_date(\"data\", \"«dd/MM/yyyy»\")", Output.PySpark, ParameterType.Text, "dd/MM/yyyy", "F.to_date(\"data\", {{x|pyString}})" },

        // Prefixos e aspas do Scala que o campo não sabe escrever de novo ficam como estão.
        { "val m = s\"«Total em aberto»\"", Output.Scala, ParameterType.Text, "Total em aberto", "val m = s\"{{x|plain}}\"" },
        { "val m = «raw\"C:/dados\"»", Output.Scala, ParameterType.Path, "C:/dados", "val m = raw\"{{x|plain}}\"" },
        { "linha.split(«'|'»)", Output.Scala, ParameterType.Text, "|", "linha.split('{{x|plain}}')" },
        { "val re = \"\"\"«\\\\d-x»\"\"\"", Output.Scala, ParameterType.Text, "\\\\d-x", "val re = \"\"\"{{x|plain}}\"\"\"" },

        // Palavra da linguagem não é nome, e nome fora das aspas em Python é variável.
        { "ORDER BY total «DESC»", Output.TSql, ParameterType.Text, "DESC", "ORDER BY total {{x|plain}}" },
        { "SELECT «SUM»(total) FROM t", Output.SparkSql, ParameterType.Text, "SUM", "SELECT {{x|plain}}(total) FROM t" },
        { "SELECT `«região»` FROM t", Output.SparkSql, ParameterType.Column, "região", "SELECT `{{x|plain}}` FROM t" },
        { "SELECT [«user»] FROM t", Output.TSql, ParameterType.Text, "user", "SELECT [{{x|plain}}] FROM t" },
        { "WHERE cidade = «N'São Paulo'»", Output.TSql, ParameterType.Text, "São Paulo", "WHERE cidade = N{{x|tsqlString}}" },
        { "df.groupBy(\"«user»\")", Output.PySpark, ParameterType.Column, "user", "df.groupBy(\"{{x|plain}}\")" },
        { "SELECT 1 FROM `«vendas»`", Output.SparkSql, ParameterType.Table, "vendas", "SELECT 1 FROM {{x|sparkTable}}" },
        { "SELECT 1 FROM [«vendas»] AS v", Output.TSql, ParameterType.Table, "vendas", "SELECT 1 FROM {{x|tsqlTable}} AS v" },
        { "spark.sql(\"SELECT 1 FROM `«vendas»`\")", Output.Scala, ParameterType.Table, "vendas", "spark.sql(\"SELECT 1 FROM {{x|sparkTable}}\")" },
        { "SELECT 1 FROM `«bronze»`.`vendas`", Output.SparkSql, ParameterType.Column, "bronze", "SELECT 1 FROM `{{x|plain}}`.`vendas`" },
        { "SELECT 1 FROM [dbo].[«vendas»]", Output.TSql, ParameterType.Column, "vendas", "SELECT 1 FROM [dbo].[{{x|plain}}]" },
        { "SELECT x FROM #«temp»", Output.TSql, ParameterType.Column, "temp", "SELECT x FROM #{{x|plain}}" },
        { "SELECT x FROM bronze.«vendas»_2024", Output.SparkSql, ParameterType.Column, "vendas", "SELECT x FROM bronze.{{x|plain}}_2024" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Trecho_vira_campo_do_tipo_certo(string marked, Output output, ParameterType type, string value, string expected)
    {
        var (code, start, length) = Selection(marked);
        var suggestion = Parametrizer.Suggest(code, start, length, output);
        Assert.Equal((type, value), (suggestion!.Type, suggestion.Value));
        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, output, "x", type, everywhere: false));
        Assert.Equal(expected, template);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Com_o_valor_original_o_codigo_continua_equivalente(string marked, Output output, ParameterType type, string value, string expected)
    {
        var (code, start, length) = Selection(marked);
        var parameter = new RecipeParameter { Id = "x", Label = "X", Type = type, Example = value };
        var edits = Parametrizer.Extract(code, start, length, output, "x", type, everywhere: false);
        var result = Render(Parametrizer.Apply(code, edits), output, parameter, value);

        // Aspas simples em Python viram duplas, o prefixo r sai e uma lista volta em uma linha. O sentido é o mesmo.
        Assert.Equal(Regex.Replace(Regex.Replace(code, @"\br""", "\""), ",\\s+", ", ").Replace('\'', '"'), Regex.Replace(result, ",\\s+", ", ").Replace('\'', '"'));
        Assert.NotEqual("", expected);

        // Remover o campo devolve o mesmo código.
        var template = Parametrizer.Apply(code, edits);
        Assert.Equal(result, Parametrizer.Apply(template, Parametrizer.Inline(template, parameter)));
    }

    /// <summary>Sem os colchetes, [user] viraria a função USER e [order] quebraria a consulta.</summary>
    [Theory]
    [InlineData("SELECT «`uf`, cidade» FROM t", Output.SparkSql, ParameterType.Columns, "uf, cidade", "SELECT `uf`, `cidade` FROM t")]
    [InlineData("SELECT «[user], total» FROM t", Output.TSql, ParameterType.Columns, "user, total", "SELECT [user], [total] FROM t")]
    [InlineData("SELECT 1 FROM «dbo.[order]»", Output.TSql, ParameterType.Table, "dbo.order", "SELECT 1 FROM [dbo].[order]")]
    [InlineData("SELECT «\"user\", \"total\"» FROM t", Output.TSql, ParameterType.Columns, "user, total", "SELECT [user], [total] FROM t")]
    public void Um_nome_delimitado_faz_todos_sairem_delimitados(string marked, Output output, ParameterType type, string value, string expected)
    {
        var (code, start, length) = Selection(marked);
        Assert.Equal((type, value), (Parametrizer.Suggest(code, start, length, output)!.Type, Parametrizer.ValueOf(code, start, length, type, output)));
        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, output, "x", type, everywhere: false));
        Assert.Equal(expected, Render(template, output, new() { Id = "x", Label = "X", Type = type, Example = value }, value));
    }

    [Theory]
    [InlineData("SELECT * FROM «bronze.vendas»", Output.SparkSql, "bronze.situação", "SELECT * FROM bronze.`situação`")]
    [InlineData("SELECT * FROM «bronze.vendas»", Output.SparkSql, "prata.itens", "SELECT * FROM prata.itens")]
    [InlineData("SELECT * FROM «dbo.vendas»", Output.TSql, "dbo.order", "SELECT * FROM dbo.[order]")]
    [InlineData("SELECT «a, b» FROM t", Output.TSql, "user, total", "SELECT [user], total FROM t")]
    [InlineData("df = spark.table(\"«bronze.vendas»\")", Output.PySpark, "bronze.situação", "df = spark.table(\"bronze.`situação`\")")]
    [InlineData("df.write.saveAsTable(\"«vendas»\")", Output.Scala, "região", "df.write.saveAsTable(\"`região`\")")]
    [InlineData("df = carregar(\"«bronze.vendas»\")", Output.PySpark, "bronze.situação", "df = carregar(\"bronze.situação\")")]
    [InlineData("SELECT * FROM `«vendas»`", Output.SparkSql, "prata.itens", "SELECT * FROM `prata`.`itens`")]
    [InlineData("SELECT * FROM [«vendas»]", Output.TSql, "dbo.itens", "SELECT * FROM [dbo].[itens]")]
    [InlineData("SELECT * FROM \"«vendas»\"", Output.TSql, "dbo.itens", "SELECT * FROM [dbo].[itens]")]
    public void Nome_novo_so_ganha_delimitador_quando_precisa(string marked, Output output, string typed, string expected)
    {
        var (code, start, length) = Selection(marked);
        var suggestion = Parametrizer.Suggest(code, start, length, output)!;
        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, output, "x", suggestion.Type, everywhere: false));
        Assert.Equal(expected, Render(template, output, new() { Id = "x", Label = "X", Type = suggestion.Type, Example = suggestion.Value }, typed));
    }

    [Theory]
    [InlineData("WHERE uf IN («'SP', 'RJ'»)", Output.SparkSql, "é um valor")]
    [InlineData("df.select(«\"loja_id\", total»)", Output.PySpark, "mistura nomes e textos")]
    [InlineData("x = Seq(«'a', 'b'»)", Output.Scala, "é um valor")]
    [InlineData("colunas: «\"a\", \"b\"»", Output.Text, "é um valor")]
    public void Lista_de_colunas_escolhida_a_mao_onde_nao_cabe_e_explicada(string marked, Output output, string expected)
    {
        var (code, start, length) = Selection(marked);
        Assert.NotEqual(ParameterType.Columns, Parametrizer.Suggest(code, start, length, output)!.Type);
        Assert.Contains(expected, Parametrizer.ExplainMismatch(code, start, length, ParameterType.Columns, output), StringComparison.Ordinal);
        Assert.Null(Parametrizer.ExplainMismatch(code, start, length, ParameterType.Text, output));
    }

    [Fact]
    public void Parte_de_um_nome_delimitado_nao_vira_tabela()
    {
        var (code, start, length) = Selection("SELECT 1 FROM `bronze`.`«vendas»`");
        Assert.Contains("só uma parte", Parametrizer.ExplainMismatch(code, start, length, ParameterType.Table, Output.SparkSql), StringComparison.Ordinal);
        Assert.Null(Parametrizer.ExplainMismatch(code, start, length, ParameterType.Column, Output.SparkSql));
    }

    /// <summary>O editor mostra esta frase antes de trocar o trecho.</summary>
    [Theory]
    [InlineData("WHERE uf = '«SP»'", Output.SparkSql, ParameterType.Text, "As aspas ao redor entram na troca e passam a ser geradas pelo campo.")]
    [InlineData("df.groupBy(«\"a\", \"b\"»)", Output.PySpark, ParameterType.Columns, "As aspas ao redor entram na troca e passam a ser geradas pelo campo.")]
    [InlineData("df.groupBy(\"«uf»\")", Output.PySpark, ParameterType.Column, "As aspas ao redor continuam no código.")]
    [InlineData("SELECT 1 FROM «`bronze`.`vendas`»", Output.SparkSql, ParameterType.Table, "O campo coloca as crases de novo.")]
    [InlineData("SELECT 1 FROM [«vendas»]", Output.TSql, ParameterType.Table, "O campo coloca os colchetes de novo.")]
    [InlineData("SELECT 1 FROM «bronze.vendas»", Output.SparkSql, ParameterType.Table, "Um nome com acento ou reservado sai com crases.")]
    [InlineData("SELECT 1 FROM «dbo.vendas»", Output.TSql, ParameterType.Table, "Um nome com acento ou reservado sai com colchetes.")]
    [InlineData("df.limit(«100»)", Output.PySpark, ParameterType.Integer, "")]
    [InlineData("SELECT vendas.total FROM «bronze.vendas»", Output.SparkSql, ParameterType.Table,
        "Um nome com acento ou reservado sai com crases. O prefixo vendas. continua igual nas colunas. Escreva AS vendas depois da tabela para ele valer com qualquer nome.")]
    [InlineData("SELECT vendas.total FROM «bronze.vendas» AS vendas", Output.SparkSql, ParameterType.Table, "Um nome com acento ou reservado sai com crases.")]
    [InlineData("SELECT bronze.vendas.total FROM «bronze.vendas»", Output.SparkSql, ParameterType.Table, "Um nome com acento ou reservado sai com crases.")]
    public void O_que_acontece_em_volta_do_trecho_e_explicado(string marked, Output output, ParameterType type, string expected)
    {
        var (code, start, length) = Selection(marked);
        Assert.Equal(expected, Parametrizer.ExplainSurroundings(code, start, length, type, output));
    }

    [Fact]
    public void Funcao_e_tipo_com_o_nome_da_coluna_nao_mudam_junto()
    {
        Assert.Equal("df.groupBy(\"uf\").count().orderBy(\"{{x|plain}}\")", ExtractAll("df.groupBy(\"uf\").count().orderBy(\"«count»\")", Output.PySpark));
        Assert.Equal("F.col(\"{{x|plain}}\").cast(\"date\")", ExtractAll("F.col(\"«date»\").cast(\"date\")", Output.PySpark));
        Assert.Equal("SELECT CAST({{x|sparkName}} AS date), max({{x|sparkName}}) FROM t", ExtractAll("SELECT CAST(«date» AS date), max(date) FROM t", Output.SparkSql));
    }

    [Theory]
    [InlineData(
        "from pyspark.sql.functions import year\ndf.withColumn(\"year\", year(\"data\")).groupBy(\"«year»\")", Output.PySpark,
        "from pyspark.sql.functions import year\ndf.withColumn(\"{{x|plain}}\", year(\"data\")).groupBy(\"{{x|plain}}\")")]
    [InlineData("SELECT DATEPART(month, d) AS «month» FROM t GROUP BY DATEPART(month, d)", Output.TSql, "SELECT DATEPART(month, d) AS {{x|tsqlName}} FROM t GROUP BY DATEPART(month, d)")]
    [InlineData("SELECT date_trunc('month', d) AS «month», d + INTERVAL 1 month FROM t", Output.SparkSql, "SELECT date_trunc('month', d) AS {{x|sparkName}}, d + INTERVAL 1 month FROM t")]
    [InlineData("df.groupBy(F.date_trunc(\"month\", \"d\").alias(\"«month»\"))", Output.PySpark, "df.groupBy(F.date_trunc(\"month\", \"d\").alias(\"{{x|plain}}\"))")]
    [InlineData("df.select(\"«uf»\").where(F.col(\"uf\") == \"uf\")", Output.PySpark, "df.select(\"{{x|plain}}\").where(F.col(\"{{x|plain}}\") == \"uf\")")]
    public void Importacao_unidade_de_tempo_e_valor_com_o_nome_da_coluna_nao_mudam_junto(string marked, Output output, string expected) =>
        Assert.Equal(expected, ExtractAll(marked, output));

    /// <summary>Com o valor original tudo parece certo, então a conferência usa outro nome de tabela.</summary>
    [Theory]
    [InlineData("vendas = spark.table(\"«vendas»\")\ndisplay(vendas.limit(10))", Output.PySpark, "vendas = spark.table(\"lake.nova\")\ndisplay(vendas.limit(10))")]
    [InlineData("val vendas = spark.table(\"«vendas»\")\nvendas.show()", Output.Scala, "val vendas = spark.table(\"lake.nova\")\nvendas.show()")]
    [InlineData(
        "a = spark.table(\"«vendas»\")\nb = spark.sql(\"SELECT vendas.id FROM vendas\")", Output.PySpark,
        "a = spark.table(\"lake.nova\")\nb = spark.sql(\"SELECT lake.nova.id FROM lake.nova\")")]
    [InlineData(
        "SELECT vendas.total, c.nome FROM «vendas» JOIN c ON vendas.c_id = c.id", Output.SparkSql,
        "SELECT lake.nova.total, c.nome FROM lake.nova JOIN c ON lake.nova.c_id = c.id")]
    [InlineData("SELECT vendas.total FROM «vendas» JOIN vendas.itens ON 1 = 1", Output.TSql, "SELECT lake.nova.total FROM lake.nova JOIN vendas.itens ON 1 = 1")]
    public void Trocar_a_tabela_leva_junto_so_o_que_se_refere_a_ela(string marked, Output output, string expected)
    {
        var template = ExtractAll(marked, output, ParameterType.Table);
        Assert.Equal(expected, Render(template, output, new() { Id = "x", Label = "X", Type = ParameterType.Table, Example = "vendas" }, "lake.nova"));
    }

    [Theory]
    [InlineData("df = spark.sql(\"SELECT 1 FROM t WHERE status = \\\"«aberto»\\\"\")", Output.PySpark)]
    [InlineData("val df = spark.sql(\"SELECT 1 FROM t WHERE status = \\\"«aberto»\\\"\")", Output.Scala)]
    public void Texto_entre_aspas_com_escape_e_valor_e_nao_nome(string marked, Output output)
    {
        var (code, start, length) = Selection(marked);
        Assert.Equal(ParameterType.Text, Parametrizer.Suggest(code, start, length, output)!.Type);

        // Mesmo escolhendo Coluna à mão, o valor não pode ganhar crases.
        Assert.Contains("\\\"{{x|plain}}\\\"", ExtractAll(marked, output), StringComparison.Ordinal);
        Assert.Contains("\\\"{{x|plain}}\\\"", ExtractAll(marked, output, ParameterType.Text), StringComparison.Ordinal);
    }

    /// <summary>O mesmo texto com escape pode ter outro valor em outro lugar. Só vale a ocorrência equivalente.</summary>
    [Fact]
    public void Outra_ocorrencia_so_muda_quando_guarda_o_mesmo_valor()
    {
        var (code, start, length) = Selection("a = \"«C:\\\\dados»\"\nb = \"C:\\\\dados\\\\novo\"\nc = \"C:\\\\dados\"");
        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, Output.PySpark, "x", ParameterType.Path, everywhere: true));
        Assert.Equal("a = {{x|pyString}}\nb = \"C:\\\\dados\\\\novo\"\nc = {{x|pyString}}", template);
    }

    /// <summary>Um valor nunca fecha as aspas que o cercam, nem vira escape ou expressão.</summary>
    [Theory]
    [InlineData("df = spark.sql(\"SELECT 1 FROM t WHERE cidade = '«Natal»'\")", Output.PySpark, "Santa Bárbara d'Oeste", "aspa simples")]
    [InlineData("df = spark.sql(\"SELECT 1 FROM t WHERE cidade = '«Natal»'\")", Output.PySpark, "5\" pol", "aspa dupla")]
    [InlineData("df = spark.sql(\"SELECT 1 FROM t WHERE cidade = '«Natal»'\")", Output.PySpark, "a\\", "barra invertida")]
    [InlineData("df = spark.sql(\"\"\"SELECT 1 FROM t WHERE cidade = '«Natal»'\"\"\")", Output.Scala, "d'água", "aspa simples")]
    [InlineData("df = spark.sql(\"\"\"SELECT 1 FROM t WHERE cidade = '«Natal»'\"\"\")", Output.PySpark, "5\" pol", null)]
    [InlineData("x = f\"{total} linhas em «São Paulo»\"", Output.PySpark, "lote {a}", "chave")]
    [InlineData("x = f\"{total} linhas em «São Paulo»\"", Output.PySpark, "Natal", null)]
    [InlineData("val m = s\"«Total em aberto»\"", Output.Scala, "Total em R$ 10", "cifrão")]
    [InlineData("val m = raw\"«C:/dados»\"", Output.Scala, "C:\\novo", null)]
    [InlineData("linha.split('«|»')", Output.Scala, ";;", "único caractere")]
    [InlineData("linha.split('«|»')", Output.Scala, ";", null)]
    [InlineData("WHERE x = 'Cidade: «Natal»'", Output.TSql, "d'Oeste", "aspa simples")]
    [InlineData("WHERE x = 'Cidade: «Natal»'", Output.TSql, "C:\\novo", null)]
    [InlineData("x = r\"C:\\«dados»\\x\"", Output.PySpark, "novo\\2024", null)]
    [InlineData("x = r\"C:\\«dados»\"", Output.PySpark, "novo\\", "barra invertida")]
    [InlineData("x = \"a\\tb «fim\\n»\"", Output.PySpark, "outro\\t", null)]
    [InlineData("df.filter(\"cidade = '«São Paulo»'\")", Output.PySpark, "Santa Bárbara d'Oeste", "aspa simples")]
    [InlineData("df.filter(\"cidade = '«São Paulo»'\")", Output.Scala, "x' OR '1'='1", "aspa simples")]
    [InlineData("df.filter(\"cidade = '«São Paulo»'\")", Output.PySpark, "Natal", null)]
    [InlineData("q = \"\"\"SELECT 1 FROM t WHERE a = 'x' AND cidade = '«São Paulo»'\"\"\"", Output.PySpark, "d'água", "aspa simples")]
    [InlineData("q = \"\"\"SELECT 1 FROM t WHERE cidade = \"«São Paulo»\" \"\"\"", Output.PySpark, "5\" pol", "aspa dupla")]
    [InlineData("x = '{\"cidade\": \"«São Paulo»\"}'", Output.PySpark, "5\" pol", "aspa dupla")]
    [InlineData("x = \"copo d'água em «São Paulo» e d'outro\"", Output.PySpark, "Santa Bárbara d'Oeste", null)]
    public void Valor_que_mudaria_o_codigo_ao_redor_e_recusado(string marked, Output output, string typed, string? expected)
    {
        var (code, start, length) = Selection(marked);
        var value = Parametrizer.ValueOf(code, start, length, ParameterType.Text, output);
        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, output, "x", ParameterType.Text, everywhere: false));
        Assert.Contains("|plain}}", template, StringComparison.Ordinal);

        var parameter = new RecipeParameter { Id = "x", Label = "X", Type = ParameterType.Text, Example = value };
        Assert.Equal(code, Render(template, output, parameter, value));
        var result = Run(template, output, parameter, typed);
        if (expected is null)
        {
            Assert.Equal(template.Replace("{{x|plain}}", typed, StringComparison.Ordinal), result.Code);
        }
        else
        {
            Assert.Contains(expected, Assert.Single(result.Issues).Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("x = \"Olá «{{!nome|upper}}», veja\"")]
    [InlineData("x = \"Olá {{!«nome»|upper}}, veja\"")]
    [InlineData("x = «\"uf\" + \"a»b\"")]
    public void Marcador_protegido_ou_texto_cortado_ao_meio_nao_vira_campo(string marked)
    {
        var (code, start, length) = Selection(marked);
        Assert.Null(Parametrizer.Suggest(code, start, length, Output.PySpark));
    }

    [Fact]
    public void Todas_as_ocorrencias_mudam_sem_atingir_nomes_maiores()
    {
        const string Code = "a = spark.table(\"bronze.vendas\")\nb = spark.table(\"bronze.vendas_2024\")\nc = spark.table(\"bronze.vendas\")\nd = spark.table(\"lake.bronze.vendas\")";
        var start = Code.IndexOf("bronze.vendas", StringComparison.Ordinal);
        var edits = Parametrizer.Extract(Code, start, "bronze.vendas".Length, Output.PySpark, "tabela", ParameterType.Table, everywhere: true);
        Assert.Equal(
            "a = spark.table(\"{{tabela|sparkName}}\")\nb = spark.table(\"bronze.vendas_2024\")\nc = spark.table(\"{{tabela|sparkName}}\")\nd = spark.table(\"lake.bronze.vendas\")",
            Parametrizer.Apply(Code, edits));
        Assert.Equal(2, Parametrizer.Suggest(Code, start, "bronze.vendas".Length, Output.PySpark)!.Occurrences);
    }

    [Theory]
    [InlineData("«»abc")]
    [InlineData("«   »abc")]
    [InlineData("«a = 1\nb = 2»")]
    [InlineData("x = «{{tabela|plain}}»")]
    [InlineData("«x = {{tabela|plain}}»")]
    public void Selecao_que_nao_serve_nao_cria_campo(string marked)
    {
        var (code, start, length) = Selection(marked);
        Assert.Null(Parametrizer.Suggest(code, start, length, Output.PySpark));
        Assert.Empty(Parametrizer.Extract(code, start, length, Output.PySpark, "x", ParameterType.Text, everywhere: true));
    }

    [Theory]
    [InlineData("Tabela", "tabela")]
    [InlineData("Situação do pedido", "situacao_do_pedido")]
    [InlineData("  Nº 1 ", "n_1")]
    [InlineData("2024", "campo_2024")]
    [InlineData("!!!", "campo")]
    public void Identificador_vem_do_rotulo(string label, string expected)
    {
        Assert.Equal(expected, Parametrizer.NewId(label, []));
        Assert.Equal(expected + "_2", Parametrizer.NewId(label, [expected]));
        Assert.True(RecipeReader.IsValidParameterId(Parametrizer.NewId(new string('á', 90), [])));
    }

    [Theory]
    [InlineData("x = \"«C:\\\\dados»\"", "C:\\dados")]
    [InlineData("x = r\"«C:\\dados\\novos»\"", "C:\\dados\\novos")]
    public void Escape_do_texto_original_vira_o_valor_real(string marked, string value)
    {
        var (code, start, length) = Selection(marked);
        Assert.Equal(value, Parametrizer.ValueOf(code, start, length, ParameterType.Path, Output.PySpark));
    }

    [Fact]
    public void Escape_que_o_campo_nao_sabe_regerar_fica_como_esta()
    {
        var (code, start, length) = Selection("x = \"«linha 1\\nlinha 2»\"");
        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, Output.PySpark, "x", ParameterType.Text, everywhere: false));
        Assert.Equal("x = \"{{x|plain}}\"", template);
    }

    /// <summary>
    /// Cada nome, número, texto e lista do catálogo inteiro vira campo e volta. O catálogo já usa as aspas
    /// que os formatos geram, então a igualdade é exata.
    /// </summary>
    [Fact]
    public void Qualquer_trecho_do_catalogo_pode_virar_campo_sem_mudar_o_codigo()
    {
        var checkedCount = 0;
        foreach (var (name, output, code) in Samples())
        {
            foreach (var (start, length) in Selections(code, output))
            {
                if (Parametrizer.Suggest(code, start, length, output) is not { } suggestion)
                {
                    continue;
                }

                foreach (var type in Enum.GetValues<ParameterType>())
                {
                    var value = Parametrizer.ValueOf(code, start, length, type, output);
                    var parameter = new RecipeParameter { Id = "x", Label = "X", Type = type, Example = value };
                    if (ParameterReader.Read(parameter, value, Target.Generic).Value is null)
                    {
                        Assert.True(type != suggestion.Type, $"{name}: o palpite {type} não aceita “{value}”.");
                        continue;
                    }

                    foreach (var everywhere in new[] { false, true })
                    {
                        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, output, "x", type, everywhere));
                        Assert.True(Render(template, output, parameter, value) == code, $"{name}, {type}, “{code.Substring(start, length)}”:\n{template}");
                        Assert.Equal(code, Parametrizer.Apply(template, Parametrizer.Inline(template, parameter)));
                        checkedCount++;
                    }
                }
            }
        }

        Assert.True(checkedCount > 2000, $"Só {checkedCount} trechos foram conferidos.");
    }

    /// <summary>
    /// Qualquer seleção que uma pessoa faria em código comum, com qualquer tipo. O resultado só pode diferir do
    /// original em espaços entre itens, estilo das aspas e delimitadores, que não mudam o sentido.
    /// </summary>
    [Theory]
    [MemberData(nameof(Snippets))]
    public void Selecao_livre_em_codigo_comum_nao_muda_o_sentido(Output output, string code)
    {
        var cuts = Regex.Matches(code, @"[\w$]+|[^\w\s]|\s+").SelectMany(m => new[] { m.Index, m.Index + m.Length }).Distinct().Order().ToList();
        var checkedCount = 0;
        for (var i = 0; i < cuts.Count; i++)
        {
            for (var j = i + 1; j < Math.Min(cuts.Count, i + 16); j++)
            {
                var (start, length) = (cuts[i], cuts[j] - cuts[i]);
                if (Parametrizer.Suggest(code, start, length, output) is not { } suggestion)
                {
                    continue;
                }

                foreach (var type in Enum.GetValues<ParameterType>())
                {
                    var value = Parametrizer.ValueOf(code, start, length, type, output);
                    var parameter = new RecipeParameter { Id = "x", Label = "X", Type = type, Example = value };
                    if (Parametrizer.ExplainMismatch(code, start, length, type, output) is not null || ParameterReader.Read(parameter, value, Target.Generic).Value is null)
                    {
                        Assert.True(type != suggestion.Type, $"O palpite {type} não aceita “{code.Substring(start, length)}”.");
                        continue;
                    }

                    foreach (var everywhere in new[] { false, true })
                    {
                        var template = Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, output, "x", type, everywhere));
                        var run = Run(template, output, parameter, value);
                        Assert.True(run.IsValid, $"{type}, “{code.Substring(start, length)}”: {template}\n{string.Join(" ", run.Issues.Select(x => x.Message))}");
                        var result = run.Code!;
                        Assert.True(Canonical(result) == Canonical(code), $"{type}, “{code.Substring(start, length)}”:\n{template}\n{result}");
                        checkedCount++;
                    }
                }
            }
        }

        Assert.True(checkedCount > 300, $"Só {checkedCount} casos foram conferidos.");

        string Canonical(string text)
        {
            text = text.Replace("r\"C:\\dados\\vendas\"", "\"C:\\\\dados\\\\vendas\"", StringComparison.Ordinal);

            // Delimitar um nome que não precisava é equivalente. Perder o delimitador não é, então ele fica na comparação.
            text = output == Output.TSql
                ? Regex.Replace(text, @"(?<![\w\]\[])(dbo|vendas|total|lojas|loja_id|status|l|v)(?![\w\]])", "[$1]")
                : Regex.Replace(text, @"(?<![\w`])(bronze|prata|vendas|lojas|total|loja_id)(?![\w`])", "`$1`");
            text = Regex.Replace(text, @"\s+", "");
            if (output is Output.PySpark or Output.SparkSql)
            {
                text = text.Replace('\'', '"').Replace("\"\"\"", "\"", StringComparison.Ordinal);
            }

            return text;
        }
    }

    public static TheoryData<Output, string> Snippets => new()
    {
        {
            Output.PySpark,
            """
            vendas = spark.table("bronze.vendas")
            resumo = (
                vendas
                .where(F.col("status") == "aberto")
                .where(F.col("uf").isin("SP", "RJ", "MG"))
                .groupBy(
                    "loja_id",
                    "pedido_id",
                )
                .agg(F.sum("total").alias("total"), F.count("*").alias("count"))
            )
            """.ReplaceLineEndings("\n")
        },
        {
            Output.PySpark,
            """
            caminho = r"C:\dados\vendas"
            df = spark.read.option("header", True).option("sep", ";").csv('Files/vendas/2024/05')
            df = df.withColumn("nome", F.concat_ws(" - ", "loja", 'filial'))
            df = df.select("loja_id", total, "pedido_id")
            """.ReplaceLineEndings("\n")
        },
        {
            Output.PySpark,
            """"
            df = spark.sql(f"SELECT loja_id, total FROM bronze.vendas WHERE ano = {ano} AND uf = 'SP'")
            df2 = spark.sql("""SELECT `loja_id`, `total` FROM `bronze`.`vendas` WHERE uf IN ('SP', 'RJ') LIMIT 10""")
            """".ReplaceLineEndings("\n")
        },
        {
            Output.SparkSql,
            """
            SELECT
              loja_id,
              `região`,
              SUM(total) AS total
            FROM bronze.vendas AS v
            JOIN `prata`.`lojas` l ON v.loja_id = l.loja_id
            WHERE v.status = 'aberto' AND l.uf IN ('SP', "RJ")
              AND v.obs LIKE '%d\'água%' AND v.data >= DATE '2024-01-01'
            GROUP BY loja_id, `região`
            ORDER BY total DESC
            """.ReplaceLineEndings("\n")
        },
        {
            Output.TSql,
            """
            SELECT TOP (10) [user], total, [order], N'São Paulo' AS cidade
            FROM [dbo].[vendas] AS v
            INNER JOIN dbo.lojas AS l ON l.[loja_id] = v.[loja_id]
            WHERE v.[status] = 'aberto' AND l.nome <> 'd''água' AND caminho = 'C:\dados\'
            GROUP BY [user], total, [order]
            """.ReplaceLineEndings("\n")
        },
        {
            Output.Scala,
            """"
            val df = spark.read.parquet(s"Files/vendas/$ano")
            val partes = linha.split('|')
            val r = df.groupBy("loja_id", "pedido_id").agg(sum("total").as("total"))
            val x = df.where($"status" === "aberto").select($"loja_id", $"total")
            val re = "\\d+".r
            val re2 = """\\d+/x""".r
            val t = spark.table("`bronze`.`vendas`")
            """".ReplaceLineEndings("\n")
        },
    };

    private static IEnumerable<(string Name, Output Output, string Code)> Samples()
    {
        foreach (var recipe in Repository.Catalog)
        {
            foreach (var variant in recipe.Variants)
            {
                var values = recipe.ParametersOf(variant).ToDictionary(p => p.Id, p => p.ExampleFor(variant.Targets[0]));
                var result = RecipeRenderer.Render(recipe, variant, variant.Targets[0], values);
                Assert.True(result.IsValid, $"{recipe.Id}: {string.Join(" ", result.Issues.Select(i => i.Message))}");
                yield return ($"{recipe.Id}/{variant.Output}", variant.Output, result.Code!);
            }
        }
    }

    private static IEnumerable<(int Start, int Length)> Selections(string code, Output output)
    {
        foreach (var literal in CodeHighlighter.Literals(code, output))
        {
            yield return (literal.ContentStart, literal.ContentEnd - literal.ContentStart);
            yield return (literal.Start, literal.End - literal.Start);
        }

        foreach (Match match in Regex.Matches(code, @"\w+(?:(?:\.|, )\w+)*|`\w+`(?:(?:\.|, )`\w+`)*|\[\w+\](?:(?:\.|, )\[\w+\])*|""\w+""(?:, ""\w+"")+"))
        {
            yield return (match.Index, match.Length);
        }
    }

    private static string ExtractAll(string marked, Output output, ParameterType type = ParameterType.Column)
    {
        var (code, start, length) = Selection(marked);
        return Parametrizer.Apply(code, Parametrizer.Extract(code, start, length, output, "x", type, everywhere: true));
    }

    private static (string Code, int Start, int Length) Selection(string marked)
    {
        var start = marked.IndexOf('«', StringComparison.Ordinal);
        var end = marked.IndexOf('»', StringComparison.Ordinal) - 1;
        return (marked.Remove(start, 1).Remove(end, 1), start, end - start);
    }

    private static string Render(string template, Output output, RecipeParameter parameter, string value)
    {
        var result = Run(template, output, parameter, value);
        Assert.True(result.IsValid, string.Join(" ", result.Issues.Select(i => i.Message)));
        return result.Code!;
    }

    private static RenderResult Run(string template, Output output, RecipeParameter parameter, string value)
    {
        var recipe = new Recipe
        {
            Id = "teste",
            Title = "Teste",
            Origin = RecipeOrigin.Personal,
            Parameters = [parameter],
            Variants = [new() { Output = output, Targets = [Target.Generic], Body = Template.Parse(template) }],
        };
        Assert.Empty(RecipeReader.Validate(recipe));
        return RecipeRenderer.Render(recipe, recipe.Variants[0], Target.Generic, new Dictionary<string, string> { ["x"] = value });
    }
}
