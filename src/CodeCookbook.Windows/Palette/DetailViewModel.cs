using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;
using CodeCookbook.Core.Search;
using CodeCookbook.Windows.Controls;

namespace CodeCookbook.Windows.Palette;

/// <summary>
/// O que a pessoa já preencheu em uma receita. Vive só enquanto a paleta está aberta e nunca é salvo.
/// </summary>
public sealed class Draft
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

    /// <summary>Linguagem escolhida nas abas. Nula enquanto vale a sugestão da busca.</summary>
    public Output? Output { get; set; }

    public bool HasValues => Values.Values.Any(v => !string.IsNullOrWhiteSpace(v));
}

public sealed class FieldViewModel : ObservableObject
{
    private readonly Action<FieldViewModel> onChanged;
    private readonly bool showsConvention;
    private Target target;
    private string text;
    private string? problem;
    private string? advice;
    private bool isRevealed;

    public FieldViewModel(RecipeParameter parameter, Target target, string text, bool showsConvention, Action<FieldViewModel> onChanged)
    {
        Parameter = parameter;
        this.target = target;
        this.text = text;
        this.showsConvention = showsConvention;
        this.onChanged = onChanged;
    }

    public RecipeParameter Parameter { get; }

    public string Id => Parameter.Id;

    public string Label => Parameter.Label;

    public string Hint => Parameter.ExampleFor(target) is { Length: > 0 } example ? $"ex.: {example}" : "";

    /// <summary>Um aviso sobre o valor digitado ocupa o lugar da ajuda, que já cumpriu o papel dela.</summary>
    public string Help => advice ?? (Parameter.UsesConventionAsHelp && !showsConvention ? "" : Parameter.HelpFor(target));

    public bool IsAdvice => advice is not null;

    public bool AcceptsList => Parameter.Type == ParameterType.Columns;

    /// <summary>Nome acessível com a condição de preenchimento.</summary>
    public string AccessibleName => Parameter.Required ? $"{Label}, obrigatório" : $"{Label}, opcional";

    public string Text
    {
        get => text;
        set
        {
            if (Set(ref text, value))
            {
                onChanged(this);
            }
        }
    }

    /// <summary>Correção sugerida. Aparece depois que a pessoa sai do campo ou tenta copiar.</summary>
    public string? VisibleProblem => isRevealed ? problem : null;

    public bool HasProblem => VisibleProblem is not null;

    internal void Apply(Target current, ParameterIssue? issue, ParameterAdvice? note)
    {
        target = current;
        advice = note?.Message;
        Notify(nameof(Hint));
        Notify(nameof(Help));
        Notify(nameof(IsAdvice));
        problem = issue?.Message;
        if (issue is null)
        {
            isRevealed = false;
        }

        NotifyProblem();
    }

    internal void Reveal()
    {
        isRevealed = problem is not null;
        NotifyProblem();
    }

    /// <summary>Sair de um campo vazio não é erro. Sair com um valor inválido é.</summary>
    public void Leave()
    {
        if (!string.IsNullOrWhiteSpace(Text))
        {
            Reveal();
        }
    }

    private void NotifyProblem()
    {
        Notify(nameof(VisibleProblem));
        Notify(nameof(HasProblem));
    }
}

public sealed record ReviewRow(string Label, string Value);

/// <summary>Conteúdo da revisão de uma escrita. O diagnóstico tem resultado próprio, sem o código de escrita.</summary>
public sealed record ReviewContent(
    IReadOnlyList<ReviewRow> Rows,
    IReadOnlyList<string> Preconditions,
    string Warning,
    string? DiagnosticTitle,
    string? DiagnosticSummary,
    CodePreview? Diagnostic);

/// <summary>Receita selecionada: campos, abas de linguagem e prévia. Sempre renderiza a partir do rascunho.</summary>
public sealed class DetailViewModel : ObservableObject
{
    private readonly Draft draft;
    private IReadOnlyList<VariantChoice> choices;
    private VariantChoice choice;
    private RenderResult result;
    private IReadOnlyList<Choice> tabs = [];
    private bool isFavorite;
    private bool showOptional;
    private ReviewContent? review;

    public DetailViewModel(Recipe recipe, IReadOnlyList<VariantChoice> choices, VariantChoice choice, Draft draft, bool isFavorite)
    {
        Recipe = recipe;
        this.choices = choices;
        this.choice = choice;
        this.draft = draft;
        this.isFavorite = isFavorite;

        // Com duas tabelas no formulário, a convenção de nomes aparece só na primeira.
        var firstTable = recipe.Parameters.FirstOrDefault(p => p.UsesConventionAsHelp);
        var fields = recipe.Parameters
            .Select(p => new FieldViewModel(p, choice.Target, draft.Values.GetValueOrDefault(p.Id, ""), p == firstTable, OnFieldChanged))
            .ToList();
        RequiredFields = [.. fields.Where(f => f.Parameter.Required)];
        OptionalFields = [.. fields.Where(f => !f.Parameter.Required)];
        showOptional = OptionalFields.Any(f => f.Text.Length > 0);
        result = Render();
        ApplyIssues();
        BuildTabs();
    }

    /// <summary>A prévia mudou por edição de campo ou troca de linguagem.</summary>
    public event EventHandler? Changed;

    public Recipe Recipe { get; }

    public string Title => Recipe.Title;

    public string Summary => Recipe.Summary;

    public string EffectLabel => Recipe.Effect.Label();

    public bool IsWrite => Recipe.Effect == Effect.Write;

    public bool IsUnclassified => Recipe.Effect == Effect.Unknown;

    public bool IsPersonal => Recipe.IsPersonal;

    public IReadOnlyList<FieldViewModel> RequiredFields { get; }

    public IReadOnlyList<FieldViewModel> OptionalFields { get; }

    public IEnumerable<FieldViewModel> Fields => RequiredFields.Concat(OptionalFields);

    public bool HasFields => RequiredFields.Count + OptionalFields.Count > 0;

    public bool HasOptionalFields => OptionalFields.Count > 0;

    /// <summary>"Mais opções" aberto. Um opcional já preenchido nunca fica escondido.</summary>
    public bool ShowOptional
    {
        get => showOptional;
        set => Set(ref showOptional, value);
    }

    public IReadOnlyList<Choice> Tabs
    {
        get => tabs;
        private set => Set(ref tabs, value);
    }

    public bool HasSeveralTabs => choices.Count > 1;

    public VariantChoice Choice => choice;

    public string PasteHint => Vocabulary.PasteHint(choice.Variant.Output, choice.Target);

    /// <summary>Destinos da saída ativa, com o atual primeiro.</summary>
    public string TargetsLabel => string.Join(" · ", choice.Variant.Targets
        .OrderBy(t => t == choice.Target ? 0 : 1)
        .Select(t => t.Info().ShortLabel));

    public string VariantNote => choice.Variant.Note;

    public bool IsFavorite
    {
        get => isFavorite;
        set
        {
            if (Set(ref isFavorite, value))
            {
                Notify(nameof(FavoriteName));
            }
        }
    }

    public string FavoriteName => IsFavorite ? "Remover dos favoritos" : "Adicionar aos favoritos";

    /// <summary>O mesmo objeto alimenta a prévia e a cópia.</summary>
    public RenderResult Result => result;

    public CodePreview Preview => new(result, choice.Variant.Output);

    public bool IsReadyToCopy => result.IsValid && Recipe.IsReadyToCopy(choice.Variant);

    public ReviewContent? Review
    {
        get => review;
        private set => Set(ref review, value);
    }

    public bool HasDraft => draft.HasValues;

    /// <summary>Troca de linguagem. Os valores permanecem e são validados de novo para o destino.</summary>
    public void Select(VariantChoice next)
    {
        if (next == choice)
        {
            return;
        }

        draft.Output = next.Variant.Output;
        choice = next;
        Controls.Choice.RefreshAll(Tabs);
        Update();
        foreach (var field in Fields)
        {
            field.Leave();
        }
    }

    public void Cycle(int delta)
    {
        if (choices.Count < 2)
        {
            return;
        }

        var index = choices.ToList().FindIndex(c => c.Variant.Output == choice.Variant.Output);
        Select(choices[(index + delta + choices.Count) % choices.Count]);
    }

    /// <summary>Filtros ou preferência mudaram com a mesma receita selecionada.</summary>
    public void Retarget(IReadOnlyList<VariantChoice> nextChoices, VariantChoice nextChoice)
    {
        if (choices.SequenceEqual(nextChoices) && choice == nextChoice)
        {
            return;
        }

        choices = nextChoices;
        choice = nextChoice;
        BuildTabs();
        Notify(nameof(HasSeveralTabs));
        Update();
    }

    /// <summary>Mostra todos os problemas e devolve o primeiro campo a corrigir.</summary>
    public FieldViewModel? RevealProblems()
    {
        foreach (var field in Fields)
        {
            field.Reveal();
        }

        var first = result.Issues.Count == 0 ? null : Fields.First(f => f.Id == result.Issues[0].ParameterId);
        if (first is not null && OptionalFields.Contains(first))
        {
            ShowOptional = true;
        }

        return first;
    }

    public void OpenReview() => Review = BuildReview();

    public void CloseReview() => Review = null;

    private void OnFieldChanged(FieldViewModel field)
    {
        draft.Values[field.Id] = field.Text;
        Update();
    }

    private void Update()
    {
        result = Render();
        ApplyIssues();

        // Trocar de linguagem durante a revisão atualiza o conteúdo dela. Um valor inválido a encerra.
        if (Review is not null)
        {
            Review = result.IsValid ? BuildReview() : null;
        }

        Notify(nameof(Choice));
        Notify(nameof(Result));
        Notify(nameof(Preview));
        Notify(nameof(PasteHint));
        Notify(nameof(TargetsLabel));
        Notify(nameof(VariantNote));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private RenderResult Render() => RecipeRenderer.Render(Recipe, choice.Variant, choice.Target, draft.Values);

    private void ApplyIssues()
    {
        foreach (var field in Fields)
        {
            field.Apply(
                choice.Target,
                result.Issues.FirstOrDefault(i => i.ParameterId == field.Id),
                result.Advices.FirstOrDefault(a => a.ParameterId == field.Id));
        }
    }

    private void BuildTabs() => Tabs =
        [.. choices.Select(c => new Choice(c.Variant.Output.Info().Label, () => c.Variant.Output == choice.Variant.Output, () => Select(c)))];

    private ReviewContent BuildReview()
    {
        var rows = new List<ReviewRow>();
        foreach (var parameter in Recipe.ParametersOf(choice.Variant))
        {
            if (ParameterReader.Read(parameter, draft.Values.GetValueOrDefault(parameter.Id), choice.Target).Value is { } value)
            {
                rows.Add(new(parameter.Label, value.Text));
            }
        }

        var diagnostic = Recipe.Review?.Diagnostic;
        var variant = diagnostic?.Variants.FirstOrDefault(v => v.Output == choice.Variant.Output && v.Targets.Contains(choice.Target));
        return new ReviewContent(
            rows,
            Recipe.Review?.Preconditions ?? [],
            Recipe.Review?.Warning is { Length: > 0 } warning ? warning : "Este código altera dados quando for executado. Confira cada linha antes de copiar.",
            variant is null ? null : diagnostic!.Title,
            variant is null ? null : diagnostic!.Summary,
            variant is null ? null : new CodePreview(RecipeRenderer.Render(Recipe, variant, choice.Target, draft.Values), variant.Output));
    }
}
