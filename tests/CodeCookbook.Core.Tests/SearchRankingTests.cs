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
    public void Consultas_ineditas_acertam_95_por_cento_na_primeira_posicao(string set)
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

    [Theory]
    [InlineData("databr", 12)]
    [InlineData("duplicadas databr", 1)]
    [InlineData("noteb", 12)]
    public void Comeco_de_um_filtro_espera_a_palavra_terminar(string query, int atLeast)
    {
        var response = Search(query);
        Assert.NotNull(response.PendingFilter);
        Assert.InRange(response.Hits.Count, atLeast, 12);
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
