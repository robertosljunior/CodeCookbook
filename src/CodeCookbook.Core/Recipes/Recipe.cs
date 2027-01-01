using System.Collections.Frozen;

namespace CodeCookbook.Core.Recipes;

public enum RecipeOrigin
{
    /// <summary>Distribuída com o aplicativo. Somente leitura na interface.</summary>
    Factory,

    /// <summary>Criada pela pessoa e guardada em <c>data/recipes</c>.</summary>
    Personal,
}

public enum ParameterType
{
    Table,
    Column,
    Columns,
    Integer,
    Path,

    /// <summary>Texto livre de uma linha. Aceito somente em receitas pessoais.</summary>
    Text,
}

/// <summary>Uma tarefa com uma ou mais saídas. Imutável: editar produz outra instância.</summary>
public sealed record Recipe
{
    public const int CurrentSchemaVersion = 1;

    public required string Id { get; init; }

    public int Revision { get; init; } = 1;

    public required string Title { get; init; }

    public string Summary { get; init; } = "";

    public string Category { get; init; } = "";

    public IReadOnlyList<string> Aliases { get; init; } = [];

    public IReadOnlyList<string> Tags { get; init; } = [];

    public Effect Effect { get; init; } = Effect.Unknown;

    public IReadOnlyList<RecipeParameter> Parameters { get; init; } = [];

    public required IReadOnlyList<RecipeVariant> Variants { get; init; }

    /// <summary>Precondições e diagnóstico mostrados antes de copiar uma escrita.</summary>
    public RecipeReview? Review { get; init; }

    public RecipeOrigin Origin { get; init; } = RecipeOrigin.Factory;

    public bool IsPersonal => Origin == RecipeOrigin.Personal;

    public RecipeParameter? FindParameter(string id) => Parameters.FirstOrDefault(p => p.Id == id);

    /// <summary>Campos usados por uma variante, na ordem declarada pela receita.</summary>
    public IReadOnlyList<RecipeParameter> ParametersOf(RecipeVariant variant) =>
        [.. Parameters.Where(p => variant.Body.UsesParameter(p.Id))];

    /// <summary>Verdadeiro quando a ação principal pode copiar sem formulário.</summary>
    public bool IsReadyToCopy(RecipeVariant variant) =>
        Effect != Effect.Write && !ParametersOf(variant).Any(p => p.Required);
}

public sealed record RecipeParameter
{
    /// <summary>Menor inteiro aceito quando a receita não informa outro. Quantidades começam em 1.</summary>
    public const int DefaultMin = 1;

    public required string Id { get; init; }

    public required string Label { get; init; }

    public required ParameterType Type { get; init; }

    public bool Required { get; init; } = true;

    /// <summary>Dica visual. Nunca é usada como valor.</summary>
    public string Example { get; init; } = "";

    /// <summary>Ajuda de uma linha, presente somente quando muda a decisão de quem preenche.</summary>
    public string Help { get; init; } = "";

    /// <summary>Nomes que a própria receita produz e que causariam colisão.</summary>
    public IReadOnlyList<string> Reserved { get; init; } = [];

    /// <summary>Campos com os quais este não pode coincidir, nem em parte no caso de listas.</summary>
    public IReadOnlyList<string> DistinctFrom { get; init; } = [];

    public int? Min { get; init; }

    public int? Max { get; init; }

    /// <summary>Limite de partes do nome quando o comando aceita menos que o destino.</summary>
    public int? MaxParts { get; init; }

    /// <summary>Exemplo e ajuda próprios de um destino, como o formato de caminho de cada plataforma.</summary>
    public IReadOnlyDictionary<Target, ParameterHint> ByTarget { get; init; } = FrozenDictionary<Target, ParameterHint>.Empty;

    public string ExampleFor(Target target) =>
        ByTarget.TryGetValue(target, out var hint) && hint.Example.Length > 0 ? hint.Example : Example;

    /// <summary>A ajuda mais específica: do destino, do campo ou, para tabelas, da convenção de nomes do destino.</summary>
    public string HelpFor(Target target) =>
        ByTarget.TryGetValue(target, out var hint) && hint.Help.Length > 0 ? hint.Help
        : UsesConventionAsHelp ? target.Info().TableHelp(MaxParts)
        : Help;

    /// <summary>Uma tabela sem ajuda própria mostra como o destino espera o nome.</summary>
    public bool UsesConventionAsHelp => Type == ParameterType.Table && Help.Length == 0;
}

public sealed record ParameterHint(string Example, string Help);

public sealed record RecipeVariant
{
    public required Output Output { get; init; }

    public required IReadOnlyList<Target> Targets { get; init; }

    /// <summary>Corpo já resolvido. Para uma variante derivada, aponta para o modelo de origem.</summary>
    public required Template Body { get; init; }

    public Output? DeriveFrom { get; init; }

    public Wrapper Wrapper { get; init; } = Wrapper.None;

    /// <summary>Nome Python que recebe o resultado do invólucro. Nulo quando não há atribuição.</summary>
    public string? Binding { get; init; }

    /// <summary>Observação própria desta saída, como uma diferença de dialeto.</summary>
    public string Note { get; init; } = "";
}

/// <summary>Invólucros permitidos pelo contrato. Não há avaliação de código.</summary>
public enum Wrapper
{
    None,

    /// <summary>Coloca o SQL renderizado dentro de <c>spark.sql("...")</c>.</summary>
    SparkSqlPython,
}

public sealed record RecipeReview
{
    public required IReadOnlyList<string> Preconditions { get; init; }

    public string Warning { get; init; } = "";

    public RecipeDiagnostic? Diagnostic { get; init; }
}

/// <summary>Consulta de leitura separada da escrita. Tem renderização e cópia próprias.</summary>
public sealed record RecipeDiagnostic
{
    public required string Title { get; init; }

    public string Summary { get; init; } = "";

    public required IReadOnlyList<RecipeVariant> Variants { get; init; }
}
