using System.Collections.Frozen;
using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Search;

public enum FilterCategory
{
    Platform,
    Target,
    Output,
}

/// <summary>Restrição reconhecida no texto digitado. A posição permite mostrar e remover só esse trecho.</summary>
public sealed record DetectedFilter(
    FilterCategory Category,
    string Label,
    IReadOnlyList<Platform> Platforms,
    IReadOnlyList<Target> Targets,
    IReadOnlyList<Output> Outputs,
    int Start,
    int Length);

/// <summary>Consulta separada em restrições, trechos literais e termos livres.</summary>
public sealed record ParsedQuery(
    string Raw,
    string Text,
    IReadOnlyList<string> Literals,
    IReadOnlyList<DetectedFilter> Filters)
{
    public static ParsedQuery Empty { get; } = new("", "", [], []);

    public bool HasText => Text.Length > 0 || Literals.Count > 0;
}

/// <summary>
/// Reconhece filtros escritos por extenso. Só considera palavras isoladas, com a expressão mais longa
/// primeiro: <c>spark sql</c> antes de <c>sql</c>. Nomes como <c>sql_cliente</c>, chamadas como
/// <c>spark.sql(...)</c> e texto entre aspas nunca viram filtro.
/// </summary>
public static class QueryParser
{
    private sealed record Alias(FilterCategory Category, string Label, Platform[] Platforms, Target[] Targets, Output[] Outputs);

    private static readonly Target[] SparkNotebooks = [Target.FabricNotebook, Target.DatabricksNotebook];

    private static readonly FrozenDictionary<string, Alias> Aliases = BuildAliases();

    private static readonly int LongestAlias = Aliases.Keys.Max(k => k.Count(c => c == ' ') + 1);

    /// <summary>Nomes que a paleta espera a pessoa terminar de escrever.</summary>
    private static readonly string[] FilterNames =
        ["pyspark", "python", "pysql", "spark", "scala", "tsql", "fabric", "databricks", "notebook", "warehouse", "endpoint"];

    public static ParsedQuery Parse(string? raw)
    {
        raw ??= "";
        var literals = new List<string>();
        var words = new List<(string Folded, int Start, int Length)>();
        var position = 0;
        while (position < raw.Length)
        {
            if (raw[position] == '"')
            {
                // Uma aspa ainda sem par conta como literal até o fim: é o estado normal de quem está digitando.
                var end = raw.IndexOf('"', position + 1);
                var content = raw[(position + 1)..(end < 0 ? raw.Length : end)];
                if (!string.IsNullOrWhiteSpace(content))
                {
                    literals.Add(CollapseSpaces(SearchText.Fold(content)));
                }

                position = end < 0 ? raw.Length : end + 1;
                continue;
            }

            if (char.IsWhiteSpace(raw[position]))
            {
                position++;
                continue;
            }

            var start = position;
            while (position < raw.Length && !char.IsWhiteSpace(raw[position]) && raw[position] != '"')
            {
                position++;
            }

            AddWord(raw, start, position, words);
        }

        var filters = new List<DetectedFilter>();
        var text = new List<string>();
        for (var i = 0; i < words.Count;)
        {
            var used = MatchAlias(words, i, out var alias);
            if (alias is null)
            {
                text.Add(raw.Substring(words[i].Start, words[i].Length));
                i++;
                continue;
            }

            var last = words[i + used - 1];
            filters.Add(new(alias.Category, alias.Label, alias.Platforms, alias.Targets, alias.Outputs,
                words[i].Start, last.Start + last.Length - words[i].Start));
            i += used;
        }

        return new(raw, string.Join(' ', text), literals, filters);
    }

    /// <summary>
    /// A última palavra ainda incompleta de um filtro, como <c>databr</c>. Evita mostrar
    /// "nada encontrado" no meio da digitação de um nome conhecido.
    /// </summary>
    public static string? PendingFilterWord(ParsedQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Raw.Length == 0 || query.Text.Length == 0 || char.IsWhiteSpace(query.Raw[^1]))
        {
            return null;
        }

        var last = query.Text[(query.Text.LastIndexOf(' ') + 1)..];
        var folded = SearchText.Fold(last);
        return folded.Length >= 2
            && query.Raw.EndsWith(last, StringComparison.Ordinal)
            && FilterNames.Any(w => w.Length > folded.Length && w.StartsWith(folded, StringComparison.Ordinal))
                ? last
                : null;
    }

    private static void AddWord(string raw, int start, int end, List<(string, int, int)> words)
    {
        const string Edges = ",;:()[]{}!?";
        while (start < end && Edges.Contains(raw[start], StringComparison.Ordinal))
        {
            start++;
        }

        // Mantém os parênteses de uma chamada, para que spark.sql(...) continue sendo termo técnico.
        while (end > start && Edges.Contains(raw[end - 1], StringComparison.Ordinal)
            && !(raw[end - 1] == ')' && raw.AsSpan(start, end - start).Contains('(')))
        {
            end--;
        }

        if (end > start)
        {
            words.Add((SearchText.Fold(raw[start..end]), start, end - start));
        }
    }

    private static int MatchAlias(List<(string Folded, int Start, int Length)> words, int index, out Alias? alias)
    {
        for (var count = Math.Min(LongestAlias, words.Count - index); count > 0; count--)
        {
            var key = count == 1 ? words[index].Folded : string.Join(' ', words.Skip(index).Take(count).Select(w => w.Folded));
            if (Aliases.TryGetValue(key, out alias))
            {
                return count;
            }
        }

        alias = null;
        return 0;
    }

    private static string CollapseSpaces(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static FrozenDictionary<string, Alias> BuildAliases()
    {
        var map = new Dictionary<string, Alias>(StringComparer.Ordinal);

        void AddOutput(string label, Output[] outputs, params string[] names) =>
            Add(new(FilterCategory.Output, label, [], [], outputs), names);

        void AddTarget(string label, Target[] targets, params string[] names) =>
            Add(new(FilterCategory.Target, label, [], targets, []), names);

        void AddPlatform(Platform platform, params string[] names) =>
            Add(new(FilterCategory.Platform, platform.Info().Label, [platform], [], []), names);

        void Add(Alias alias, string[] names)
        {
            foreach (var name in names)
            {
                map.Add(name, alias);
            }
        }

        AddOutput("PySpark", [Output.PySpark], "pyspark", "py spark");
        AddOutput("Spark SQL", [Output.SparkSql], "spark sql", "sparksql");
        AddOutput("SQL em Python", [Output.PythonSql],
            "pysql", "sql em python", "sql no python", "sql python", "python sql", "sql in python", "pyspark sql", "sql pyspark");
        AddOutput("Python sem Spark", [Output.Python], "python", "python sem spark", "python puro", "sem spark", "sem pyspark");
        AddOutput("Scala", [Output.Scala], "scala", "spark scala", "scala spark");
        AddOutput("T-SQL", [Output.TSql], "tsql", "t-sql", "t sql", "transact-sql", "transact sql");
        AddOutput("SQL", [Output.SparkSql, Output.PythonSql, Output.TSql], "sql");

        AddPlatform(Platform.Fabric, "fabric", "microsoft fabric", "ms fabric");
        AddPlatform(Platform.Databricks, "databricks", "data bricks");

        AddTarget("Notebook", [.. SparkNotebooks, Target.FabricPython], "notebook");
        AddTarget("Notebook Spark", SparkNotebooks, "notebook spark", "spark notebook");
        AddTarget(Target.FabricPython.Info().ShortLabel, [Target.FabricPython], "notebook python", "notebook python do fabric");
        AddTarget(Target.FabricNotebook.Info().ShortLabel, [Target.FabricNotebook],
            "notebook spark do fabric");
        AddTarget("Notebooks Fabric", [Target.FabricNotebook, Target.FabricPython], "notebook fabric", "fabric notebook", "notebook do fabric");
        AddTarget(Target.DatabricksNotebook.Info().ShortLabel, [Target.DatabricksNotebook],
            "notebook databricks", "databricks notebook", "notebook do databricks");
        AddTarget(Target.FabricWarehouse.Info().ShortLabel, [Target.FabricWarehouse],
            "warehouse", "fabric warehouse", "warehouse do fabric", "data warehouse", "dw");
        AddTarget(Target.FabricEndpoint.Info().ShortLabel, [Target.FabricEndpoint],
            "endpoint", "endpoint sql", "sql endpoint", "analytics endpoint", "sql analytics endpoint",
            "endpoint do lakehouse", "endpoint sql do lakehouse");

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
