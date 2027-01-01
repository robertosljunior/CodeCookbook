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
        "ler leitura lendo leio carregar abrir importar consultar visualizar read load open select query",
        "ver visualizar mostrar exibir olhar show display view preview",
        "amostra preview sample",
        "primeiro inicial first head",
        "tabela table",
        "arquivo ficheiro file",
        "pasta diretorio caminho folder directory path",
        "nulo null vazio ausente branco preenchido completude isnull nan empty blank filled completeness",
        "contar contagem conta quantidade qtd qtde quantos count total",
        "duplicado duplicidade duplicata repetido repetem dobrado duplicate repeated",
        "unico unicidade unique uniqueness",
        "deduplicar dedup dedupe deduplicate",
        "remover tirar eliminar excluir apagar deletar remove drop delete",
        "chave identificador key id ids",
        "primaria primary",
        "ultimo recente atual latest last newest recent",
        "dia diario data mes mensal semana semanal ano anual date day daily month monthly week weekly year yearly",
        "frequente comum ocorrencia aparecem ocorrem frequent common occurrence",
        "ranking rank top maior principal",
        "historico auditoria history audit log",
        "versao version release",
        "alterar mudar mudanca modificar change modify",
        "atualizar sincronizar update sync",
        "inserir incluir insert",
        "mesclar merge",
        "novo new",
        "existe existem existente exists existing",
        "outro outra other another",
        "juntar juncao unir cruzar join",
        "faltar faltam faltante orfao ausente missing orphan",
        "correspondencia corresponde par match unmatched",
        "sem nao not without",
        "comparar diferenca divergencia diff difference compare",
        "conciliar reconcile",
        "esquema estrutura schema structure layout",
        "metadado dicionario metadata dictionary",
        "descrever descricao describe",
        "tipo type",
        "coluna campo atributo column field attribute",
        "esquerda left",
        "direita right",
        "volume volumetria evolucao",
        "agrupar grupo group",
        "linha registro row record",
        "vez vezes times",
        "sessao session",
        "ambiente environment",
    ];

    private static readonly FrozenDictionary<string, string[]> ByStem = Build();

    /// <summary>Todas as palavras dos grupos, como a pessoa as escreve.</summary>
    public static IReadOnlyList<string> Words { get; } = [.. Groups.SelectMany(g => g.Split(' ')).Distinct(StringComparer.Ordinal)];

    private static readonly FrozenSet<string> KnownWords = Words.ToFrozenSet(StringComparer.Ordinal);

    public static bool Contains(string word) => KnownWords.Contains(word);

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
