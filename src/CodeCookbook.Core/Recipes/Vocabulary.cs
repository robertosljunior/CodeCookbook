using System.Collections.Frozen;

namespace CodeCookbook.Core.Recipes;

/// <summary>Plataforma de dados. <see cref="None"/> reúne receitas pessoais sem destino definido.</summary>
public enum Platform
{
    Fabric,
    Databricks,
    None,
}

/// <summary>Lugar onde o código será colado.</summary>
public enum Target
{
    FabricNotebook,
    FabricWarehouse,
    FabricEndpoint,
    DatabricksNotebook,
    Generic,
    FabricPython,
}

/// <summary>Formato do texto copiado.</summary>
public enum Output
{
    PySpark,
    SparkSql,
    PythonSql,
    Scala,
    TSql,

    /// <summary>Outra linguagem. Aceito somente em receitas pessoais.</summary>
    Text,
    Python,
}

/// <summary>O que acontece com os dados quando a pessoa executa o código no ambiente dela.</summary>
public enum Effect
{
    Read,
    Write,
    Unknown,
}

public sealed record TargetInfo(
    Target Target,
    string Id,
    Platform Platform,
    string Label,
    string ShortLabel,
    int MaxTableParts,
    string TableConvention)
{
    /// <summary>Destinos com motor T-SQL, que têm regras próprias para nomes.</summary>
    public bool IsTSql => Target is Target.FabricWarehouse or Target.FabricEndpoint;

    /// <summary>
    /// Como escrever o nome da tabela. Em T-SQL a primeira parte é sempre um schema. No Spark do Fabric o
    /// mesmo nome curto pode ser schema.tabela ou lakehouse.tabela, então a ajuda só mostra a forma completa.
    /// No Fabric, um nome com outra caixa costuma não ser encontrado. No Databricks a caixa não importa.
    /// </summary>
    public string TableHelp(int? maxParts = null)
    {
        if (Target == Target.Generic)
        {
            return "";
        }

        var form = IsTSql
            ? $"Use {TableConvention}. O schema padrão é dbo."
            : $"Aceita até {string.Join('.', TableConvention.Split('.').TakeLast(maxParts ?? MaxTableParts))}.";
        return Platform == Platform.Fabric ? $"{form} Respeite as maiúsculas do nome." : form;
    }
}

public sealed record OutputInfo(Output Output, string Id, string Label);

public sealed record PlatformInfo(Platform Platform, string Id, string Label);

/// <summary>
/// Vocabulário fechado do contrato v1: identificadores do JSON, rótulos da interface e regras
/// de combinação entre destino e saída. Toda tradução entre texto e enumeração passa por aqui.
/// </summary>
public static class Vocabulary
{
    public static IReadOnlyList<PlatformInfo> Platforms { get; } =
    [
        new(Platform.Fabric, "fabric", "Microsoft Fabric"),
        new(Platform.Databricks, "databricks", "Databricks"),
        new(Platform.None, "generic", "Sem destino definido"),
    ];

    public static IReadOnlyList<TargetInfo> Targets { get; } =
    [
        new(Target.FabricNotebook, "fabric.notebook", Platform.Fabric, "Notebook Spark do Fabric", "Notebook Fabric", 4,
            "workspace.lakehouse.schema.tabela"),
        new(Target.FabricWarehouse, "fabric.warehouse", Platform.Fabric, "Fabric Warehouse", "Warehouse", 2,
            "schema.tabela"),
        new(Target.FabricEndpoint, "fabric.endpoint", Platform.Fabric, "SQL analytics endpoint do Lakehouse", "Endpoint SQL", 2,
            "schema.tabela"),
        new(Target.DatabricksNotebook, "databricks.notebook", Platform.Databricks, "Notebook Databricks", "Notebook Databricks", 3,
            "catálogo.schema.tabela"),
        new(Target.Generic, "generic", Platform.None, "Sem destino definido", "Sem destino definido", 4,
            "schema.tabela"),
        new(Target.FabricPython, "fabric.python", Platform.Fabric, "Notebook Python do Fabric (sem Spark)", "Python Fabric", 4,
            "workspace.lakehouse.schema.tabela"),
    ];

    public static IReadOnlyList<OutputInfo> Outputs { get; } =
    [
        new(Output.PySpark, "pyspark", "PySpark"),
        new(Output.SparkSql, "spark-sql", "Spark SQL"),
        new(Output.PythonSql, "python-sql", "SQL em Python"),
        new(Output.Scala, "scala", "Scala"),
        new(Output.TSql, "tsql", "T-SQL"),
        new(Output.Text, "text", "Outra linguagem"),
        new(Output.Python, "python", "Python sem Spark"),
    ];

    private static readonly FrozenDictionary<string, Target> TargetsById =
        Targets.ToFrozenDictionary(t => t.Id, t => t.Target, StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, Output> OutputsById =
        Outputs.ToFrozenDictionary(o => o.Id, o => o.Output, StringComparer.Ordinal);

    public static TargetInfo Info(this Target target) => Targets[(int)target];

    public static OutputInfo Info(this Output output) => Outputs[(int)output];

    public static PlatformInfo Info(this Platform platform) => Platforms[(int)platform];

    public static string Id(this Effect effect) => effect switch
    {
        Effect.Read => "read",
        Effect.Write => "write",
        _ => "unknown",
    };

    /// <summary>Texto do efeito. A cor na interface apenas reforça este rótulo.</summary>
    public static string Label(this Effect effect) => effect switch
    {
        Effect.Read => "Só lê dados",
        Effect.Write => "Altera dados",
        _ => "Efeito não classificado",
    };

    public static bool TryParseTarget(string id, out Target target) => TargetsById.TryGetValue(id, out target);

    public static bool TryParseOutput(string id, out Output output) => OutputsById.TryGetValue(id, out output);

    public static bool TryParseEffect(string id, out Effect effect)
    {
        (var known, effect) = id switch
        {
            "read" => (true, Effect.Read),
            "write" => (true, Effect.Write),
            "unknown" => (true, Effect.Unknown),
            _ => (false, Effect.Unknown),
        };
        return known;
    }

    /// <summary>Uma saída só pode ser oferecida em um destino que a execute.</summary>
    public static bool CanRun(Output output, Target target) => target switch
    {
        Target.Generic => true,
        Target.FabricPython => output == Output.Python,
        Target.FabricWarehouse or Target.FabricEndpoint => output is Output.TSql,
        _ => output is Output.PySpark or Output.SparkSql or Output.PythonSql or Output.Scala,
    };

    /// <summary>
    /// Onde colar. O produto não prefixa magias no código, então precisa dizer isso em texto. Vazio quando a
    /// receita não diz a linguagem.
    /// </summary>
    public static string PasteHint(Output output, Target target) => (output, target) switch
    {
        (Output.Python, Target.FabricPython) => "Notebook Python do Fabric, sem Spark",
        (Output.Python, _) => "Célula Python",
        (Output.PySpark or Output.PythonSql, Target.Generic) => "Célula Python com sessão Spark",
        (Output.PySpark or Output.PythonSql, Target.DatabricksNotebook) => "Célula Python (%python)",
        (Output.PySpark or Output.PythonSql, _) => "Célula PySpark (%%pyspark)",
        (Output.SparkSql, Target.Generic) => "Célula SQL do notebook",
        (Output.SparkSql, Target.DatabricksNotebook) => "Célula SQL (%sql)",
        (Output.SparkSql, _) => "Célula Spark SQL (%%sql)",
        (Output.Scala, Target.Generic) => "Célula Scala",
        (Output.Scala, Target.DatabricksNotebook) => "Célula Scala (%scala), fora do serverless",
        (Output.Scala, _) => "Célula Spark Scala (%%spark)",
        (Output.TSql, Target.FabricWarehouse) => "Editor SQL do Warehouse",
        (Output.TSql, Target.FabricEndpoint) => "Editor SQL do endpoint",
        (Output.TSql, _) => "Editor T-SQL",
        _ => "",
    };
}
