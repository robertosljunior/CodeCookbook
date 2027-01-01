using System.Collections.Frozen;

namespace CodeCookbook.Core.Rendering;

/// <summary>
/// Palavras que o dialeto não aceita como nome sem delimitador, ou aceita com outro sentido, como USER em T-SQL.
/// </summary>
internal static class ReservedWords
{
    /// <summary>
    /// Reservadas no modo ANSI estrito, conforme as gramáticas do Spark 3.5.5 e 4.1.1. No modo padrão quase todas
    /// servem como nome, e as crases não mudam o resultado.
    /// </summary>
    public static FrozenSet<string> Spark { get; } = Words(
        "all and any as authorization both call case cast check collate collation column constraint create cross " +
        "current_date current_time current_timestamp current_user distinct else end escape except execute false fetch " +
        "filter for foreign from full grant group having in inner intersect into is join lateral leading left natural not " +
        "null offset on only or order outer overlaps percentile_cont percentile_disc primary recursive references right " +
        "select session_user some sql table then time to trailing union unique unknown user using when where with within");

    /// <summary>Recusadas ou lidas de outro jeito pelo analisador da Microsoft para o Fabric Data Warehouse.</summary>
    public static FrozenSet<string> Tsql { get; } = Words(
        "add all alter and any as asc authorization backup begin between break browse bulk by cascade case check checkpoint " +
        "close clustered coalesce collate column commit compute constraint contains containstable continue convert create " +
        "cross current current_date current_time current_timestamp current_user cursor database dbcc deallocate declare " +
        "default delete deny desc distinct distributed double drop else end errlvl escape except exec execute exists exit " +
        "external fetch file fillfactor for foreign freetext freetexttable from full function goto grant group having " +
        "holdlock identity identitycol identity_insert if in index inner insert intersect into is join key kill left like " +
        "lineno merge national nocheck nonclustered not null nullif of off offsets on open opendatasource openquery " +
        "openrowset openxml option or order outer over percent pivot plan primary print proc procedure public raiserror read " +
        "readtext reconfigure references replication restore restrict return revert revoke right rollback rowcount " +
        "rowguidcol rule save schema select semantickeyphrasetable semanticsimilaritydetailstable semanticsimilaritytable " +
        "session_user set setuser shutdown some statistics stoplist system_user table tablesample textsize then to top tran " +
        "transaction trigger truncate try_convert tsequal union unique unpivot update updatetext use user values varying " +
        "view waitfor when where while with writetext");

    private static FrozenSet<string> Words(string words) => words.Split(' ').ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
