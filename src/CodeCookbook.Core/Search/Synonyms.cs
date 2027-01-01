using System.Collections.Frozen;

namespace CodeCookbook.Core.Search;

/// <summary>
/// Vocabulário equivalente em português e inglês, no sentido que as palavras têm em tarefas de dados.
/// Cada linha é um grupo. Não há regra por consulta nem por receita.
/// </summary>
public static class Synonyms
{
    private static readonly string[] Groups =
    [
        "ler leitura carregar abrir importar consultar read load open select",
        "tabela table",
        "arquivo ficheiro file",
        "pasta diretorio caminho folder directory path",
        "nulo null vazio ausente isnull nan empty blank preenchido",
        "contar contagem conta quantidade count total",
        "duplicado duplicidade duplicata repetido repeticao dobrado duplicate repeated",
        "deduplicar deduplicacao dedup dedupe deduplicate",
        "remover tirar eliminar remove drop",
        "chave key id",
        "ultimo recente atual latest last newest recent",
        "dia diario data date day daily",
        "frequente comum frequent common",
        "ranking rank top maior",
        "historico history auditoria log",
        "versao version release",
        "atualizar update sincronizar sync",
        "inserir incluir insert",
        "juntar juncao join cruzar",
        "faltar faltando faltante missing orfao orphan",
        "correspondencia par match",
        "comparar diferenca diff compare",
        "esquema schema estrutura structure",
        "tipo type",
        "coluna campo column field",
        "esquerda left",
        "direita right",
        "volume evolucao",
    ];

    private static readonly FrozenDictionary<string, string[]> ByStem = Build();

    /// <summary>Radicais equivalentes, sem incluir o próprio.</summary>
    public static IReadOnlyList<string> Of(string stem) => ByStem.GetValueOrDefault(stem) ?? [];

    private static FrozenDictionary<string, string[]> Build()
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var group in Groups)
        {
            var stems = group.Split(' ').Select(SearchText.Stem).Distinct(StringComparer.Ordinal).ToArray();
            foreach (var stem in stems)
            {
                if (!map.TryGetValue(stem, out var others))
                {
                    map[stem] = others = new(StringComparer.Ordinal);
                }

                others.UnionWith(stems.Where(s => s != stem));
            }
        }

        return map.ToFrozenDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.Ordinal);
    }
}
