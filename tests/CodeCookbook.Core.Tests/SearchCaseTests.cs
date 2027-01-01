using System.Text.Json;
using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Search;

namespace CodeCookbook.Core.Tests;

/// <summary>Os 44 casos de <c>docs/exemplos/busca.json</c> contra o catálogo e o motor reais.</summary>
public class SearchCaseTests(ITestOutputHelper output)
{
    private static readonly SearchIndex Index = SearchIndex.Build(Repository.Catalog);

    [Fact]
    public void Ranking_acerta_ao_menos_27_de_30_na_primeira_posicao_e_todos_nas_tres_primeiras()
    {
        using var json = Repository.Json(Repository.Example("busca.json"));
        var cases = json.RootElement.GetProperty("ranking").EnumerateArray().ToList();
        Assert.Equal(30, cases.Count);

        var first = 0;
        var outside = new List<string>();
        foreach (var item in cases)
        {
            var query = item.GetProperty("query").GetString()!;
            var expected = item.GetProperty("first").GetString()!;
            var ids = Index.Search(new SearchRequest { Text = query }).Hits.Select(h => h.Recipe.Id).ToList();
            var position = ids.IndexOf(expected);
            first += position == 0 ? 1 : 0;
            if (position != 0)
            {
                output.WriteLine($"“{query}”: {expected} na posição {position + 1}. Lista: {string.Join(", ", ids.Take(5))}");
            }

            if (position is < 0 or > 2)
            {
                outside.Add(query);
            }
        }

        output.WriteLine($"Primeira posição: {first} de {cases.Count}");
        Assert.Empty(outside);
        Assert.True(first >= 27, $"Só {first} de 30 na primeira posição.");
    }

    public static TheoryData<int> FilterCases() => [.. Enumerable.Range(0, 14)];

    [Theory]
    [MemberData(nameof(FilterCases))]
    public void Filtros_cumprem_cada_caso(int number)
    {
        using var json = Repository.Json(Repository.Example("busca.json"));
        var cases = json.RootElement.GetProperty("filters");
        Assert.Equal(14, cases.GetArrayLength());
        var item = cases[number];
        var request = new SearchRequest
        {
            Text = item.GetProperty("query").GetString()!,
            Filters = Filters(item),
            Favorites = Strings(item, "favorites"),
            Recent = Strings(item, "recent"),
        };
        var hits = Index.Search(request).Hits;
        var ids = hits.Select(h => h.Recipe.Id).ToList();

        // Uma expectativa que o teste não conhece não pode passar em silêncio.
        foreach (var property in item.EnumerateObject())
        {
            switch (property.Name)
            {
                case "query" or "filters" or "favorites" or "recent":
                    break;
                case "first":
                    Assert.Equal(property.Value.GetString(), ids.FirstOrDefault());
                    break;
                case "output":
                    Assert.Equal(property.Value.GetString(), hits[0].Variant.Output.Info().Id);
                    break;
                case "effect":
                    Assert.Equal(property.Value.GetString(), hits[0].Recipe.Effect.Id());
                    break;
                case "empty":
                    Assert.Empty(hits);
                    break;
                case "orderedPrefix":
                    var prefix = property.Value.EnumerateArray().Select(v => v.GetString()).ToList();
                    Assert.Equal(prefix, ids.Take(prefix.Count));
                    break;
                case "noDuplicates":
                    Assert.Equal(ids.Count, ids.Distinct().Count());
                    break;
                case "onlyEffect":
                    Assert.All(hits, h => Assert.Equal(property.Value.GetString(), h.Recipe.Effect.Id()));
                    break;
                case "onlyOutput":
                    Assert.All(hits, h => Assert.Equal(property.Value.GetString(), h.Variant.Output.Info().Id));
                    break;
                case "count":
                    Assert.Equal(property.Value.GetInt32(), hits.Count);
                    break;
                default:
                    Assert.Fail($"Expectativa desconhecida: {property.Name}");
                    break;
            }
        }
    }

    private static SearchFilters Filters(JsonElement item)
    {
        if (!item.TryGetProperty("filters", out var filters))
        {
            return SearchFilters.None;
        }

        var result = SearchFilters.None;
        foreach (var filter in filters.EnumerateObject())
        {
            var value = filter.Value.GetString()!;
            switch (filter.Name)
            {
                case "target":
                    Assert.True(Vocabulary.TryParseTarget(value, out var target));
                    result = result with { Targets = [target] };
                    break;
                case "output":
                    Assert.True(Vocabulary.TryParseOutput(value, out var output));
                    result = result with { Outputs = [output] };
                    break;
                case "effect":
                    Assert.True(Vocabulary.TryParseEffect(value, out var effect));
                    result = result with { Effects = [effect] };
                    break;
                default:
                    Assert.Fail($"Filtro desconhecido: {filter.Name}");
                    break;
            }
        }

        return result;
    }

    private static List<string> Strings(JsonElement item, string name) =>
        item.TryGetProperty(name, out var values) ? [.. values.EnumerateArray().Select(v => v.GetString()!)] : [];
}
