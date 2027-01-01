using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Search;

namespace CodeCookbook.Core.Tests;

/// <summary>
/// Relevância além dos 44 casos iniciais, com as consultas de <c>docs/exemplos/busca-ampliada.json</c>, e as
/// regras do motor uma a uma.
/// </summary>
public class SearchRankingTests(ITestOutputHelper output)
{
    private static readonly SearchIndex Index = SearchIndex.Build(Repository.Catalog);

    [Theory]
    [InlineData("blind")]
    [InlineData("heldOut")]
    [InlineData("natural")]
    [InlineData("business")]
    public void Consultas_ampliadas_acertam_95_por_cento_na_primeira_posicao(string set)
    {
        using var json = Repository.Json(Repository.Example("busca-ampliada.json"));
        var cases = json.RootElement.GetProperty("sets").GetProperty(set).GetProperty("ranking").EnumerateArray().ToList();
        int first = 0, three = 0;
        foreach (var item in cases)
        {
            var (query, expected) = (item.GetProperty("query").GetString()!, item.GetProperty("first").GetString()!);
            var ids = Ids(query);
            var position = ids.IndexOf(expected);
            first += position == 0 ? 1 : 0;
            three += position is >= 0 and < 3 ? 1 : 0;
            if (position != 0)
            {
                output.WriteLine($"“{query}”: {expected} na posição {position + 1}. Lista: {string.Join(", ", ids.Take(4))}");
            }
        }

        output.WriteLine($"{set}: {first} de {cases.Count} em primeiro, {three} entre as três primeiras");
        Assert.True(first >= cases.Count * 0.95, $"Só {first} de {cases.Count} em primeiro lugar.");
        Assert.True(three >= cases.Count * 0.98, $"Só {three} de {cases.Count} entre as três primeiras.");
    }

    [Theory]
    [InlineData("notebookutils.runtime.context", "fabric.context")]
    [InlineData("caminho abfs", "onelake.abfss")]
    [InlineData("notebookutils.fs.ls", "onelake.list")]
    [InlineData("notebookutils.fs.exists", "onelake.exists")]
    [InlineData("notebookutils.fs.head", "onelake.head")]
    [InlineData("tamanho da pasta", "onelake.size")]
    [InlineData("arquivos vazios", "onelake.empty")]
    [InlineData("arquivos por extensão", "onelake.extensions")]
    [InlineData("ler arquivo csv", "fabric.csv")]
    [InlineData("ler json", "fabric.jsonl")]
    [InlineData("ler delta por caminho", "fabric.delta")]
    [InlineData("schema parquet", "fabric.parquetschema")]
    [InlineData("linhas por arquivo", "fabric.sourcefiles")]
    [InlineData("versionAsOf", "fabric.deltaversion")]
    [InlineData("contar distintos", "fabric.distinct")]
    [InlineData("data mínima e máxima", "fabric.dates")]
    [InlineData("campos em branco", "fabric.blanks")]
    [InlineData("estatísticas descritivas", "fabric.numeric")]
    [InlineData("fabric pyspark listar arquivos", "onelake.list")]
    [InlineData("abfss", "onelake.abfss")]
    public void Tarefas_do_Fabric_aparecem_em_primeiro(string query, string expected)
    {
        var hits = Search(query).Hits;
        Assert.NotEmpty(hits);
        Assert.Equal(expected, hits[0].Recipe.Id);
        Assert.Equal(Output.PySpark, hits[0].Variant.Output);
        Assert.Equal(Target.FabricNotebook, hits[0].Target);
        Assert.NotEqual(HitSection.Approximate, hits[0].Section);
    }

    [Fact]
    public void Tarefa_que_o_catalogo_nao_tem_nunca_recebe_resposta_afirmativa()
    {
        using var json = Repository.Json(Repository.Example("busca-ampliada.json"));
        var wrong = json.RootElement.GetProperty("absentTasks").EnumerateArray()
            .Select(q => q.GetString()!)
            .Where(q => Search(q).Hits.Any(h => h.Section != HitSection.Approximate));
        Assert.Empty(wrong);
    }

    [Fact]
    public void Filtro_que_esconde_a_resposta_leva_a_lista_vazia_com_explicacao()
    {
        using var json = Repository.Json(Repository.Example("busca-ampliada.json"));
        var requests = json.RootElement.GetProperty("hiddenByFilter").EnumerateArray()
            .Select(q => new SearchRequest { Text = q.GetString()! })
            .Append(new() { Text = "merge tabela", Filters = new() { Targets = [Target.FabricEndpoint] } });
        Assert.All(requests, request =>
        {
            Assert.Empty(Index.Search(request).Hits);
            Assert.NotEqual(0, Index.ExplainEmpty(request).WithoutFilters);
        });
    }

    [Fact]
    public void Favorito_e_recente_so_desempatam()
    {
        var request = new SearchRequest { Text = "duplicadas", Favorites = ["window.latest"], Recent = ["agg.top"] };
        Assert.Equal("quality.duplicates", Index.Search(request).Hits[0].Recipe.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Favorito_e_recente_tambem_obedecem_ao_destino(bool favoritesOnly)
    {
        string[] known = ["delta.merge", "quality.duplicates"];
        var request = new SearchRequest { Favorites = known, Recent = known };
        Assert.Contains(Index.Search(request).Hits, h => h.Recipe.Id == "delta.merge");

        var endpoint = request with { Filters = new() { Targets = [Target.FabricEndpoint], FavoritesOnly = favoritesOnly } };
        var hits = Index.Search(endpoint).Hits;
        Assert.Contains(hits, h => h.Recipe.Id == "quality.duplicates");
        Assert.All(hits, h => Assert.Equal((Output.TSql, Target.FabricEndpoint), (h.Variant.Output, h.Target)));
    }

    [Theory]
    [InlineData("databricks tsql duplicadas", "Databricks", "T-SQL")]
    [InlineData("warehouse pyspark", "Warehouse", "PySpark")]
    public void Filtros_que_se_contradizem_sao_informados(string query, string first, string second)
    {
        var response = Search(query);
        Assert.Empty(response.Hits);
        Assert.Equal(new(first, second), response.Conflict);
    }

    [Theory]
    [InlineData("COUNT_BIG", Output.TSql)]
    [InlineData("\"COUNT_BIG\"", Output.TSql)]
    [InlineData("spark.sql(", Output.PythonSql)]
    [InlineData("\"spark.sql(\"", Output.PythonSql)]
    [InlineData("orderBy", Output.PySpark)]
    public void Termo_que_so_existe_no_codigo_abre_a_linguagem_que_o_contem(string query, Output expected)
    {
        var hits = Search(query).Hits.Where(h => h.Band == MatchBand.Code && h.Recipe.Variants.Any(v => v.Output == expected)).ToList();
        Assert.NotEmpty(hits);
        Assert.All(hits, h => Assert.Equal(expected, h.Variant.Output));
    }

    [Fact]
    public void Termo_do_codigo_nao_passa_por_cima_do_filtro() =>
        Assert.Empty(Index.Search(new() { Text = "COUNT_BIG", Filters = new() { Outputs = [Output.PySpark] } }).Hits);

    [Fact]
    public void Opcoes_do_mesmo_filtro_somam_e_filtros_diferentes_restringem()
    {
        var either = Hits(new() { Outputs = [Output.Scala, Output.TSql] });
        Assert.Equal(Repository.Catalog.Count(r => r.Variants.Any(v => v.Output is Output.Scala or Output.TSql)), either.Count);
        Assert.All(either, h => Assert.Contains(h.Variant.Output, new[] { Output.Scala, Output.TSql }));
        Assert.Contains(either, h => h.Variant.Output == Output.Scala);

        var category = Repository.Catalog[0].Category;
        var narrow = Hits(new() { Outputs = [Output.Scala, Output.TSql], Categories = [category] });
        Assert.InRange(narrow.Count, 1, either.Count - 1);
        Assert.All(narrow, h => Assert.Equal(category, h.Recipe.Category));

        static IReadOnlyList<SearchHit> Hits(SearchFilters filters) => Index.Search(new() { Filters = filters }).Hits;
    }

    [Fact]
    public void Minhas_receitas_e_a_contagem_do_menu_usam_a_mesma_regra_da_lista()
    {
        var index = SearchIndex.Build([.. Repository.Catalog, Personal("Duplicadas do mês")]);
        var personal = new SearchFilters { PersonalOnly = true };
        Assert.Equal("minha", Assert.Single(index.Search(new() { Filters = personal }).Hits).Recipe.Id);

        var request = new SearchRequest { Text = "duplicadas" };
        foreach (var filters in new[] { personal, new() { Targets = [Target.FabricEndpoint] }, new() { Outputs = [Output.Scala] } })
        {
            Assert.Equal(index.Search(request with { Filters = filters }).Hits.Count, index.CountWith(request, filters));
        }

        Assert.Equal(Repository.Catalog.Count + 1, index.CountWith(new(), SearchFilters.None));
    }

    [Theory]
    [InlineData("duplicadas", "Encontrar chaves duplicadas", "duplicadas")]
    [InlineData("dupl", "Encontrar chaves duplicadas", "dupl")]
    [InlineData("duplicadas", "Ler tabela", "")]
    public void Destaque_marca_o_que_foi_digitado(string query, string text, string expected) =>
        Assert.Equal(expected, string.Join('|', Search(query).Highlight(text).Select(r => text.Substring(r.Start, r.Length))));

    [Theory]
    [InlineData("\"spark sql\"", "", "", "spark sql")]
    [InlineData("sql_cliente", "sql_cliente", "", "")]
    [InlineData("sql duplicadas", "duplicadas", "Spark SQL, SQL em Python, T-SQL", "")]
    [InlineData("duplicadas \"group by", "duplicadas", "", "group by")]
    [InlineData("spark sql duplicadas", "duplicadas", "Spark SQL", "")]
    public void Texto_digitado_separa_filtros_termos_e_trechos_entre_aspas(string raw, string text, string outputs, string literals)
    {
        var query = QueryParser.Parse(raw);
        Assert.Equal(text, query.Text);
        Assert.Equal(outputs, string.Join(", ", query.Filters.SelectMany(f => f.Outputs).Select(o => o.Info().Label)));
        Assert.Equal(literals, string.Join('|', query.Literals));
    }

    /// <summary>"lag" está a uma letra de "tag". Corrigir termo tão curto responderia outra pergunta.</summary>
    [Theory]
    [InlineData("lag")]
    [InlineData("cdc")]
    public void Termo_curto_nao_e_corrigido(string query) =>
        Assert.DoesNotContain(Search(query).Hits, h => h.Band == MatchBand.Typo);

    [Fact]
    public void Palavra_desconhecida_nao_esconde_a_resposta_e_e_informada()
    {
        var response = Search("fornecedores duplicados");
        Assert.Equal("quality.duplicates", response.Hits[0].Recipe.Id);
        Assert.Equal(HitSection.Approximate, response.Hits[0].Section);
        Assert.Equal(["fornecedores"], response.UnmatchedTerms);
    }

    [Theory]
    [InlineData("ler pedidos", "table.read")]
    [InlineData("pedidos nulos", "quality.nulls")]
    [InlineData("pedidos que aparecem duas vezes", "quality.duplicates")]
    [InlineData("pedidos", "quality.duplicates")]
    public void Pergunta_de_exemplo_responde_inteira_e_nao_por_uma_palavra_solta(string query, string expected) =>
        Assert.Equal(expected, Ids(query)[0]);

    [Theory]
    [InlineData("vizualizar tabela", "table.read")]
    [InlineData("utlimo por chave", "window.latest")]
    [InlineData("mescla", "delta.merge")]
    public void Erro_ou_palavra_incompleta_vale_tambem_para_sinonimos(string query, string expected) =>
        Assert.Equal(expected, Ids(query)[0]);

    [Fact]
    public void Correcao_por_sinonimo_exige_a_mesma_inicial() => Assert.Empty(Ids("criar funcao"));

    [Fact]
    public void Palavra_achada_so_no_resumo_sugere_sem_afirmar() =>
        Assert.All(Search("excluir tabela").Hits, h => Assert.Equal(HitSection.Approximate, h.Section));

    [Fact]
    public void Empate_favorece_a_receita_que_mais_trata_do_assunto() => Assert.Equal("schema.inspect", Ids("colunas")[0]);

    [Theory]
    [InlineData("@@@")]
    [InlineData("=")]
    [InlineData("%")]
    [InlineData("\U0001F600")]
    public void Busca_so_com_simbolos_nao_lista_o_catalogo(string query) => Assert.Empty(Ids(query));

    [Fact]
    public void Notebook_Python_sem_Spark_e_um_destino_distinto()
    {
        Assert.True(Vocabulary.CanRun(Output.Python, Target.FabricPython));
        Assert.False(Vocabulary.CanRun(Output.PySpark, Target.FabricPython));
        Assert.False(Vocabulary.CanRun(Output.PythonSql, Target.FabricPython));
        Assert.False(Vocabulary.CanRun(Output.Python, Target.FabricNotebook));
        Assert.False(Vocabulary.CanRun(Output.Python, Target.DatabricksNotebook));
        Assert.Equal("python", Output.Python.Info().Id);
        Assert.Equal("fabric.python", Target.FabricPython.Info().Id);
    }

    [Fact]
    public void Prefixo_noteb_encontra_NotebookUtils_e_so_espera_quando_nao_ha_palavra_conhecida()
    {
        var response = Search("noteb");
        Assert.Null(response.PendingFilter);
        Assert.Contains(response.Hits, h => h.Recipe.Id == "onelake.list");

        var small = SearchIndex.Build([Repository.Recipe("table.read")]);
        Assert.NotNull(small.Search(new() { Text = "noteb" }).PendingFilter);
    }

    [Theory]
    [InlineData("databr", 12)]
    [InlineData("duplicadas databr", 1)]
    [InlineData("wareh", 12)]
    public void Comeco_de_um_filtro_espera_a_palavra_terminar(string query, int atLeast)
    {
        var response = Search(query);
        Assert.NotNull(response.PendingFilter);
        Assert.InRange(response.Hits.Count, atLeast, Repository.Catalog.Count);
    }

    [Theory]
    [InlineData("Listar arquivos no Databricks")]
    [InlineData("Consulta SQL de vendas")]
    [InlineData("Agendar notebook")]
    public void Titulo_digitado_inteiro_encontra_a_receita_mesmo_com_nome_de_filtro(string title)
    {
        var index = SearchIndex.Build([.. Repository.Catalog, Personal(title)]);
        Assert.Equal("minha", index.Search(new() { Text = title }).Hits[0].Recipe.Id);
        Assert.Equal("minha", index.Search(new() { Text = title.ToUpperInvariant() }).Hits[0].Recipe.Id);
    }

    [Fact]
    public void Titulo_igual_a_um_filtro_nao_desliga_o_filtro()
    {
        var index = SearchIndex.Build([.. Repository.Catalog, Personal("Databricks")]);
        Assert.NotEmpty(index.Search(new() { Text = "databricks" }).Query.Filters);
    }

    [Fact]
    public void Nenhum_texto_do_catalogo_contem_nome_de_filtro() =>
        Assert.All(Repository.Catalog.SelectMany(r => r.Aliases.Prepend(r.Title)), text => Assert.Empty(QueryParser.Parse(text).Filters));

    [Fact]
    public void Metade_de_um_emoji_nao_derruba_a_busca() => Assert.Equal("quality.duplicates", Ids("duplicadas \ud83d")[0]);

    [Theory]
    [InlineData("duplicado duplicada duplicados duplicar duplicando duplicou duplicação duplicidade")]
    [InlineData("atualizar atualiza atualizado atualizando atualizou atualização atualizações")]
    [InlineData("inserir insere inserido inserindo inserção")]
    [InlineData("preencher preenchido preenchendo preenchimento")]
    [InlineData("frequente frequentes frequência frequent frequency")]
    [InlineData("diário diária diariamente")]
    [InlineData("merge merged merging")]
    [InlineData("order orders ordered")]
    [InlineData("aggregate aggregated aggregation")]
    public void Formas_da_mesma_familia_tem_o_mesmo_radical(string words) =>
        Assert.Single(words.Split(' ').Select(w => SearchText.Stem(SearchText.Fold(w))).Distinct());

    [Theory]
    [InlineData("pedido", "pedid")]
    [InlineData("string", "string")]
    [InlineData("estado", "estad")]
    [InlineData("ler", "ler")]
    public void Radical_nao_encolhe_demais(string word, string stem) => Assert.Equal(stem, SearchText.Stem(word));

    private static SearchResponse Search(string query) => Index.Search(new() { Text = query });

    private static List<string> Ids(string query) => [.. Search(query).Hits.Select(h => h.Recipe.Id)];

    private static Recipe Personal(string title)
    {
        var json = $$"""
            { "schemaVersion": 1, "id": "minha", "title": "{{title}}", "effect": "read",
              "variants": [ { "output": "pyspark", "targets": ["generic"], "template": "x = 1" } ] }
            """;
        var result = RecipeReader.Read(json, RecipeOrigin.Personal);
        Assert.True(result.IsValid, string.Join(" ", result.Errors));
        return result.Recipe!;
    }
}
