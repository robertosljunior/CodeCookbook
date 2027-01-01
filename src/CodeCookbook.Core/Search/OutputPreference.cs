using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Search;

/// <summary>
/// Qual saída oferecer quando a tarefa não existe na linguagem preferida. A ordem prioriza o que cola na
/// mesma célula: quem trabalha em PySpark recebe SQL em Python antes de Spark SQL puro.
/// </summary>
public static class OutputPreference
{
    private static readonly Dictionary<Output, Output[]> Nearest = new()
    {
        [Output.PySpark] = [Output.PySpark, Output.PythonSql, Output.SparkSql, Output.Scala, Output.TSql, Output.Python, Output.Text],
        [Output.SparkSql] = [Output.SparkSql, Output.PythonSql, Output.PySpark, Output.TSql, Output.Scala, Output.Python, Output.Text],
        [Output.PythonSql] = [Output.PythonSql, Output.PySpark, Output.SparkSql, Output.Scala, Output.TSql, Output.Python, Output.Text],
        [Output.Scala] = [Output.Scala, Output.SparkSql, Output.PySpark, Output.PythonSql, Output.TSql, Output.Python, Output.Text],
        [Output.TSql] = [Output.TSql, Output.SparkSql, Output.PythonSql, Output.PySpark, Output.Scala, Output.Python, Output.Text],
        [Output.Text] = [Output.Text, Output.PySpark, Output.SparkSql, Output.PythonSql, Output.Scala, Output.TSql, Output.Python],
        [Output.Python] = [Output.Python, Output.PySpark, Output.PythonSql, Output.SparkSql, Output.Scala, Output.TSql, Output.Text],
    };

    public static int Distance(Output preferred, Output offered) => Array.IndexOf(Nearest[preferred], offered);
}
