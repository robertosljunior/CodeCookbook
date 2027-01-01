using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Rendering;
using CodeCookbook.Windows.Controls;
using CodeCookbook.Windows.Palette;
using CodeCookbook.Windows.Storage;

namespace CodeCookbook.Windows.Editor;

/// <summary>Uma versão do código em uma linguagem. O texto é o que a pessoa vê na caixa de código.</summary>
public sealed class VariantDraft
{
    public required Output Output { get; set; }

    public required IReadOnlyList<Target> Targets { get; set; }

    public string Code { get; set; } = "";

    /// <summary>Versão em Spark SQL da qual esta é gerada. Nulo quando há código próprio para editar.</summary>
    public VariantDraft? Source { get; private set; }

    public string? Binding { get; init; }

    public string Note { get; init; } = "";

    public static List<VariantDraft> FromAll(IReadOnlyList<RecipeVariant> variants, bool hasParameters)
    {
        var pairs = variants.Select(v => (Variant: v, Draft: From(v, hasParameters))).ToList();
        foreach (var (variant, draft) in pairs.Where(p => p.Variant.DeriveFrom is not null))
        {
            // A leitura do contrato já garantiu que a origem existe e cobre os mesmos destinos.
            draft.Source = pairs.First(p =>
                p.Variant.DeriveFrom is null && p.Variant.Output == variant.DeriveFrom && variant.Targets.All(p.Variant.Targets.Contains)).Draft;
        }

        return [.. pairs.Select(p => p.Draft)];
    }

    private static VariantDraft From(RecipeVariant variant, bool hasParameters) => new()
    {
        Output = variant.Output,
        Targets = variant.Targets,

        // Sem campos, a caixa mostra o texto final e a receita volta ao modo literal.
        Code = variant.Body.IsLiteral || hasParameters
            ? variant.Body.Source
            : Parametrizer.Apply(variant.Body.Source, Template.UnescapeEdits(variant.Body.Source)),
        Binding = variant.Binding,
        Note = variant.Note,
    };
}

/// <summary>Campo já criado, com o texto original como exemplo.</summary>
public sealed class ParameterRow(RecipeParameter parameter, Action onChanged, Action<ParameterRow> remove) : ObservableObject
{
    private string label = parameter.Label;
    private bool isUsed = true;

    public RecipeParameter Parameter => parameter with { Label = string.IsNullOrWhiteSpace(label) ? parameter.Id : label.Trim() };

    public string Id => parameter.Id;

    public string Label
    {
        get => label;
        set
        {
            if (Set(ref label, value))
            {
                onChanged();
            }
        }
    }

    public string Example => parameter.Example;

    public string TypeLabel => ParameterTypes.Label(parameter.Type);

    public ActionCommand Remove => new(() => remove(this));

    public string RemoveName => $"Remover campo {Label} e devolver o texto original ao código";

    /// <summary>Falso depois de apagar o marcador do código. O campo não será salvo.</summary>
    public bool IsUsed
    {
        get => isUsed;
        set => Set(ref isUsed, value);
    }
}

public static class ParameterTypes
{
    public static IReadOnlyList<ParameterType> All { get; } =
        [ParameterType.Table, ParameterType.Column, ParameterType.Columns, ParameterType.Integer, ParameterType.Path, ParameterType.Text];

    public static string Label(ParameterType type) => type switch
    {
        ParameterType.Table => "Tabela",
        ParameterType.Column => "Coluna",
        ParameterType.Columns => "Lista de colunas",
        ParameterType.Integer => "Número",
        ParameterType.Path => "Caminho",
        _ => "Texto",
    };
}


/// <summary>Destino que pode ser marcado junto com outros.</summary>
public sealed class TargetOption(Target target, bool isSelected, Action<Target, bool> change) : ObservableObject
{
    private bool isSelected = isSelected;

    public string Label { get; } = target.Info().ShortLabel;

    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (Set(ref isSelected, value))
            {
                change(target, value);
            }
        }
    }
}

/// <summary>Formulário de "Transformar em parâmetro". Nada muda no código até a confirmação.</summary>
public sealed class NewParameter : ObservableObject
{
    private readonly Func<ParameterType, string> suggestLabel;
    private readonly Action onChanged;
    private string label;
    private ParameterType type;
    private bool everywhere;
    private bool labelWasTyped;

    public NewParameter(ParameterSuggestion suggestion, int start, int length, Func<ParameterType, string> suggestLabel, Action onChanged)
    {
        Types = [.. ParameterTypes.All.Select(t => new Choice(ParameterTypes.Label(t), () => t == type, () => Type = t))];
        (this.suggestLabel, this.onChanged) = (suggestLabel, onChanged);
        (Start, Length) = (start, length);
        label = suggestLabel(suggestion.Type);
        type = suggestion.Type;
        Occurrences = suggestion.Occurrences;
        everywhere = suggestion.Occurrences > 1 && type is not (ParameterType.Integer or ParameterType.Text);
    }

    public int Start { get; }

    public int Length { get; }

    public int Occurrences { get; }

    public bool HasOthers => Occurrences > 1;

    public string EverywhereLabel => Occurrences == 2 ? "Trocar também a outra ocorrência" : $"Trocar também as outras {Occurrences - 1} ocorrências";

    public string Label
    {
        get => label;
        set
        {
            labelWasTyped = true;
            if (Set(ref label, value))
            {
                onChanged();
            }
        }
    }

    public ParameterType Type
    {
        get => type;
        set
        {
            if (!Set(ref type, value))
            {
                return;
            }

            if (!labelWasTyped)
            {
                label = suggestLabel(value);
                Notify(nameof(Label));
            }

            Choice.RefreshAll(Types);
            onChanged();
        }
    }

    public bool Everywhere
    {
        get => everywhere;
        set
        {
            if (Set(ref everywhere, value))
            {
                onChanged();
            }
        }
    }

    public IReadOnlyList<Choice> Types { get; }
}

/// <summary>Pergunta que precisa de resposta antes de continuar, mostrada dentro da própria janela.</summary>
/// <param name="IsDestructive">A confirmação não pode ser desfeita, então o foco começa em Voltar.</param>
public sealed record Question(
    string Title, string Message, string ConfirmLabel, ActionCommand Confirm, string? AlternativeLabel, ActionCommand? Alternative, ActionCommand Dismiss, bool IsDestructive = false);

/// <summary>Receita gravada, com um aviso quando a gravação teve algo que a pessoa precisa saber.</summary>
public sealed record SavedRecipe(Recipe Recipe, string Note);

/// <summary>
/// Edição de uma receita pessoal. Uma receita distribuída sempre vira uma cópia com identificador próprio,
/// e cancelar nunca altera o que já estava salvo.
/// </summary>
public sealed class EditorViewModel : ObservableObject
{
    private static readonly char[] ListSeparators = [',', ';', '\n'];

    private readonly RecipeLibrary library;
    private readonly Recipe? source;
    private readonly string id;
    private readonly int revision;
    private readonly List<VariantDraft> diagnostics;
    private readonly List<VariantDraft> variants;
    private readonly string baseline;
    private VariantDraft current;
    private string title;
    private string summary;
    private string category;
    private string aliases;
    private string tags;
    private Effect effect;
    private string? titleProblem;
    private string? codeProblem;
    private string? status;
    private bool showDetails;
    private NewParameter? newParameter;
    private string newParameterNote = "";
    private string? newParameterProblem;
    private Question? question;
    private CodePreview? preview;
    private (int Start, int Length) selection;
    private IReadOnlyList<Choice> languages = [];
    private IReadOnlyList<TargetOption> targets = [];

    public EditorViewModel(RecipeLibrary library, EditorRequest request, Output preferred)
    {
        this.library = library;
        source = request.Recipe;
        IsExisting = request is { Intent: EditorIntent.Edit, Recipe.IsPersonal: true };
        id = IsExisting ? source!.Id : library.NewId();
        revision = IsExisting ? source!.Revision + 1 : 1;
        title = source is null ? request.SuggestedTitle ?? "" : IsExisting ? source.Title : $"{source.Title} (cópia)";
        summary = source?.Summary ?? "";
        category = source?.Category ?? "";
        aliases = string.Join(", ", source?.Aliases ?? []);
        tags = string.Join(", ", source?.Tags ?? []);
        effect = source?.Effect ?? Effect.Unknown;

        var hasParameters = source is { Parameters.Count: > 0 };
        variants = source is null ? [NewVariant(preferred)] : VariantDraft.FromAll(source.Variants, hasParameters);
        diagnostics = VariantDraft.FromAll(source?.Review?.Diagnostic?.Variants ?? [], hasParameters);
        foreach (var parameter in source?.Parameters ?? [])
        {
            Parameters.Add(new(parameter, Refresh, RemoveParameter));
        }

        current = variants.Find(v => v.Output == request.Choice?.Variant.Output && v.Targets.Contains(request.Choice.Target)) ?? variants[0];
        baseline = Fingerprint();
        Effects = [.. new[] { Effect.Unknown, Effect.Read, Effect.Write }.Select(e => new Choice(e.Label(), () => e == effect, () => ChangeEffect(e)))];

        SaveCommand = new(() => Save());
        CancelCommand = new(() => CloseRequested?.Invoke(this, EventArgs.Empty));
        ParametrizeCommand = new(BeginParameter, () => selection.Length > 0 && IsEditable);
        ConfirmParameter = new(ApplyParameter);
        CancelParameter = new(() => NewParameter = null);
        RemoveVariant = new(RemoveCurrentVariant, () => variants.Count > 1);
        DeleteCommand = new(AskToDelete);
        NotifyVariant();
    }

    public event EventHandler<SavedRecipe>? Saved;

    /// <summary>A pessoa desistiu de fechar, ou a gravação pedida ao fechar não deu certo.</summary>
    public event EventHandler? StayRequested;

    public event EventHandler<Recipe>? Deleted;

    /// <summary>A pessoa pediu para fechar. A janela confere antes se há algo a perder.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Trocas a aplicar na caixa de código, para que Ctrl + Z continue funcionando.</summary>
    public event EventHandler<IReadOnlyList<TextEdit>>? CodeEditsRequested;

    public event EventHandler<string>? FocusRequested;

    public bool IsExisting { get; }

    public string WindowTitle => IsExisting ? "Editar receita" : source is null ? "Nova receita" : "Cópia editável";

    public string OriginNote => IsExisting || source is null
        ? ""
        : source.IsPersonal
            ? $"Cópia de “{source.Title}”. A original continua como está."
            : $"Cópia de “{source.Title}”, do catálogo. A original continua como está.";

    public ActionCommand SaveCommand { get; }

    public ActionCommand CancelCommand { get; }

    public ActionCommand ParametrizeCommand { get; }

    public ActionCommand ConfirmParameter { get; }

    public ActionCommand CancelParameter { get; }

    public ActionCommand RemoveVariant { get; }

    public ActionCommand DeleteCommand { get; }

    public string Title
    {
        get => title;
        set
        {
            if (Set(ref title, value))
            {
                TitleProblem = null;
                Status = null;
            }
        }
    }

    public string? TitleProblem
    {
        get => titleProblem;
        private set => Set(ref titleProblem, value);
    }

    // ---------------------------------------------------------------- linguagens

    /// <summary>
    /// Com uma versão só, escolhe a linguagem do código. Com várias, alterna entre as que já existem.
    /// </summary>
    public IReadOnlyList<Choice> Languages
    {
        get => languages;
        private set => Set(ref languages, value);
    }

    public bool HasSeveralVariants => variants.Count > 1;

    public bool CanAddVariant => variants.Select(v => v.Output).Distinct().Count() < Vocabulary.Outputs.Count;

    /// <summary>Linguagens que ainda não têm código nesta receita.</summary>
    public IReadOnlyList<MenuGroup> MissingLanguages() =>
    [
        new("Nova versão em", [.. Vocabulary.Outputs
            .Where(o => variants.TrueForAll(v => v.Output != o.Output))
            .Select(o => new MenuOption(o.Label, null, false, () => AddVariant(o.Output)))]),
    ];

    // ---------------------------------------------------------------- código

    public string Code
    {
        get => IsEditable ? current.Code : "";
        set
        {
            var text = Template.NormalizeLineBreaks(value ?? "");
            if (IsEditable && current.Code != text)
            {
                current.Code = text;
                CodeProblem = null;
                Status = null;
                Notify();
                Refresh();
            }
        }
    }

    public string? CodeProblem
    {
        get => codeProblem;
        private set => Set(ref codeProblem, value);
    }

    /// <summary>Falso para a versão gerada a partir do Spark SQL.</summary>
    public bool IsEditable => current.Source is null;

    public string DerivedNote => $"Esta versão é gerada a partir do código em {(current.Source ?? current).Output.Info().Label}. Edite aquela aba para mudar as duas.";

    /// <summary>Resultado com os exemplos no lugar dos campos. Só aparece quando há campos.</summary>
    public CodePreview? Preview
    {
        get => preview;
        private set => Set(ref preview, value);
    }

    public bool ShowsPreview => Parameters.Count > 0 || NewParameter is not null || !IsEditable;

    // ---------------------------------------------------------------- campos

    public System.Collections.ObjectModel.ObservableCollection<ParameterRow> Parameters { get; } = [];

    public bool HasParameters => Parameters.Count > 0;

    public string SelectionHint => selection.Length == 0
        ? "Selecione no código um nome ou valor que muda a cada uso."
        : Parametrizer.Suggest(current.Code, selection.Start, selection.Length, current.Output) is { } s
            ? $"Trecho: {Shorten(s.Value)}"
            : "Este trecho não pode virar um campo. Selecione um nome ou valor de uma linha.";

    public NewParameter? NewParameter
    {
        get => newParameter;
        private set
        {
            if (Set(ref newParameter, value))
            {
                NewParameterProblem = null;
                Refresh();
            }
        }
    }

    public string NewParameterNote
    {
        get => newParameterNote;
        private set => Set(ref newParameterNote, value);
    }

    public string? NewParameterProblem
    {
        get => newParameterProblem;
        private set => Set(ref newParameterProblem, value);
    }

    public void SetSelection(int start, int length)
    {
        selection = (start, length);
        Notify(nameof(SelectionHint));
    }

    // ---------------------------------------------------------------- detalhes opcionais

    public bool ShowDetails
    {
        get => showDetails;
        set => Set(ref showDetails, value);
    }

    public string Summary
    {
        get => summary;
        set => Set(ref summary, value);
    }

    public string Category
    {
        get => category;
        set => Set(ref category, value);
    }

    public string Aliases
    {
        get => aliases;
        set => Set(ref aliases, value);
    }

    public string Tags
    {
        get => tags;
        set => Set(ref tags, value);
    }

    public IReadOnlyList<Choice> Effects { get; }

    /// <summary>
    /// Destinos possíveis para a linguagem atual. Nenhum marcado significa "Sem destino definido". Uma versão
    /// gerada segue os destinos da origem, então não oferece a escolha.
    /// </summary>
    public IReadOnlyList<TargetOption> Targets
    {
        get => targets;
        private set => Set(ref targets, value);
    }

    // ---------------------------------------------------------------- situação

    public string? Status
    {
        get => status;
        private set => Set(ref status, value);
    }

    public Question? Question
    {
        get => question;
        private set => Set(ref question, value);
    }

    public bool HasChanges => Fingerprint() != baseline;

    /// <summary>Grava e avisa quem abriu o editor. Falso mantém a janela aberta com tudo preenchido.</summary>
    public bool Save()
    {
        Question = null;
        TitleProblem = string.IsNullOrWhiteSpace(Title) ? "Dê um título para encontrar a receita depois." : null;
        var (faulty, problem) = FindCodeProblem();
        if (faulty is not null && !ReferenceEquals(faulty, current))
        {
            Select(faulty);
        }

        CodeProblem = problem;
        if (TitleProblem is not null || CodeProblem is not null)
        {
            FocusRequested?.Invoke(this, TitleProblem is not null ? nameof(Title) : nameof(Code));
            return false;
        }

        var recipe = Build();
        var result = library.Save(recipe);
        if (!result.Saved)
        {
            Status = result.Message;
            return false;
        }

        Saved?.Invoke(this, new(recipe, result.Message));
        return true;
    }

    /// <summary>Verdadeiro quando a janela pode fechar já. Caso contrário mostra a pergunta.</summary>
    public bool ConfirmClose(Action close)
    {
        if (!HasChanges)
        {
            return true;
        }

        Question = new(
            "Salvar antes de fechar?",
            "As alterações desta receita ainda não foram salvas.",
            "Salvar", new(() =>
            {
                if (!Save())
                {
                    StayRequested?.Invoke(this, EventArgs.Empty);
                }
            }),
            "Descartar", new(() =>
            {
                Question = null;
                close();
            }),
            new(() =>
            {
                Question = null;
                StayRequested?.Invoke(this, EventArgs.Empty);
            }));
        return false;
    }

    private void AskToDelete() => Question = new(
        $"Excluir “{Shorten(source!.Title)}”?",
        "O arquivo sai da pasta data e não há como desfazer.",
        "Excluir", new(() =>
        {
            Question = null;
            var result = library.Delete(id);
            if (result.Saved)
            {
                Deleted?.Invoke(this, source);
            }
            else
            {
                Status = result.Message;
            }
        }),
        null, null,
        new(() => Question = null),
        IsDestructive: true);

    public void Show(string problem) => Status = problem;

    /// <summary>A primeira versão que não pode ser salva e o motivo.</summary>
    private (VariantDraft? Variant, string? Problem) FindCodeProblem()
    {
        var ids = Parameters.Select(p => p.Id).ToList();
        foreach (var variant in variants.Where(v => v.Source is null))
        {
            if (string.IsNullOrWhiteSpace(variant.Code))
            {
                return (variant, variants.Count == 1 ? "Cole ou digite o código." : $"Falta o código em {LabelOf(variant)}.");
            }

            if (Template.FindMalformedMarkers(variant.Code, ids) is [var marker, ..])
            {
                return (variant, $"“{marker}” não é um campo válido e sairia como texto. Apague e use Transformar em parâmetro no lugar.");
            }

            var foreign = Template.FindMarkers(variant.Code).FirstOrDefault(m => ids.Contains(m.ParameterId) && TemplateFormats.Find(m.Format) is { } f && !f.Outputs.Contains(variant.Output));
            if (foreign.ParameterId is not null)
            {
                var label = Parameters.First(p => p.Id == foreign.ParameterId).Label;
                return (variant, $"O campo {label} foi criado para outra linguagem e não serve para {variant.Output.Info().Label}. Remova o campo e transforme o trecho de novo.");
            }
        }

        return (null, null);
    }

    private Recipe Build()
    {
        var bodies = Editable().Select(v => v.Code).ToList();
        var used = Parameters.Select(p => p.Parameter).Where(p => bodies.Exists(b => Template.FindMarkers(b).Any(m => m.ParameterId == p.Id))).ToList();
        var isTemplate = used.Count > 0;
        return new Recipe
        {
            Id = id,
            Revision = revision,
            Title = Title.Trim(),
            Summary = Summary.Trim(),
            Category = Category.Trim(),
            Aliases = Split(Aliases),
            Tags = Split(Tags),
            Effect = effect,

            // Um campo só pode se comparar com outro que ainda exista.
            Parameters = [.. used.Select(p => p with { DistinctFrom = [.. p.DistinctFrom.Where(d => used.Exists(u => u.Id == d))] })],
            Variants = [.. variants.Select(v => ToVariant(v, isTemplate))],
            Review = source?.Review is { } review
                ? review with { Diagnostic = review.Diagnostic is { } d ? d with { Variants = [.. diagnostics.Select(v => ToVariant(v, isTemplate))] } : null }
                : null,
            Origin = RecipeOrigin.Personal,
        };
    }

    private RecipeVariant ToVariant(VariantDraft draft, bool isTemplate)
    {
        var code = (draft.Source ?? draft).Code;
        if (!isTemplate && Parameters.Count > 0)
        {
            // O marcador do último campo foi apagado à mão. O código volta a ser texto, sem a proteção das chaves.
            code = Parametrizer.Apply(code, Template.UnescapeEdits(code));
        }

        return new RecipeVariant
        {
            Output = draft.Output,
            Targets = draft.Targets,
            Body = isTemplate ? Template.Parse(code) : Template.Literal(code),
            DeriveFrom = draft.Source?.Output,
            Wrapper = draft.Source is null ? Wrapper.None : Wrapper.SparkSqlPython,
            Binding = draft.Binding,
            Note = draft.Note,
        };
    }

    /// <summary>Conteúdo comparável. A revisão muda a cada gravação e não conta como edição.</summary>
    private string Fingerprint() => RecipeWriter.Write(Build() with { Id = "x", Revision = 1 });

    // ---------------------------------------------------------------- mudanças

    private static VariantDraft NewVariant(Output output) => new() { Output = output, Targets = [Target.Generic] };

    private string LabelOf(VariantDraft variant) =>
        variants.Count(v => v.Output == variant.Output) > 1
            ? $"{variant.Output.Info().Label} · {variant.Targets[0].Info().ShortLabel}"
            : variant.Output.Info().Label;

    private void ChangeLanguage(Output output)
    {
        if (output == current.Output)
        {
            return;
        }

        current.Output = output;
        var kept = current.Targets.Where(t => Vocabulary.CanRun(output, t)).ToList();
        current.Targets = kept.Count > 0 ? kept : [Target.Generic];
        NotifyVariant();
        if (Parametrizer.Translate(current.Code, output) is { Count: > 0 } edits)
        {
            CodeEditsRequested?.Invoke(this, edits);
        }
    }

    private void Select(VariantDraft variant)
    {
        current = variant;
        NewParameter = null;
        selection = default;
        CodeProblem = null;
        NotifyVariant();
    }

    private void AddVariant(Output output)
    {
        var added = NewVariant(output);
        variants.Add(added);
        Select(added);
        FocusRequested?.Invoke(this, nameof(Code));
    }

    private void RemoveCurrentVariant()
    {
        var removed = current;
        variants.Remove(removed);

        // Sem o Spark SQL de origem, a versão gerada a partir dele não tem de onde vir.
        variants.RemoveAll(v => ReferenceEquals(v.Source, removed));
        if (variants.Count == 0)
        {
            variants.Add(NewVariant(removed.Output));
        }

        Select(variants[0]);
    }

    private void ChangeEffect(Effect next)
    {
        effect = next;
        Choice.RefreshAll(Effects);
    }

    private void ChangeTarget(Target target, bool isSelected)
    {
        var next = current.Targets.Where(t => t != target && t != Target.Generic).ToList();
        if (isSelected)
        {
            next.Add(target);
        }

        // A versão gerada acompanha os destinos da versão de origem.
        current.Targets = next.Count > 0 ? [.. next.Order()] : [Target.Generic];
        foreach (var derived in variants.Where(v => ReferenceEquals(v.Source, current)))
        {
            derived.Targets = current.Targets;
        }

        Refresh();
    }

    private void BeginParameter()
    {
        if (Parametrizer.Suggest(current.Code, selection.Start, selection.Length, current.Output) is not { } suggestion)
        {
            Notify(nameof(SelectionHint));
            return;
        }

        var (start, length) = selection;
        NewParameter = new(suggestion, start, length, type => SuggestLabel(type, Parametrizer.ValueOf(current.Code, start, length, type, current.Output)), Refresh);
        FocusRequested?.Invoke(this, nameof(NewParameter));
    }

    /// <summary>
    /// O mesmo valor volta ao campo que já existe. Um valor diferente ganha um nome livre, porque repetir o nome
    /// juntaria duas tabelas em um campo só.
    /// </summary>
    private string SuggestLabel(ParameterType type, string value)
    {
        if (Parameters.FirstOrDefault(p => p.Parameter.Type == type && p.Parameter.Example == value) is { } same)
        {
            return same.Label;
        }

        var name = Parametrizer.DefaultLabel(type);
        var label = name;
        for (var n = 2; Parameters.Any(p => IsSameLabel(p.Label, label)); n++)
        {
            label = $"{name} {n}";
        }

        return label;
    }

    private static bool IsSameLabel(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Um campo com o mesmo nome e tipo é reaproveitado, o que serve para ligar duas linguagens.</summary>
    private RecipeParameter? ExistingParameter(NewParameter draft) =>
        Parameters.FirstOrDefault(p => IsSameLabel(p.Label, draft.Label) && p.Parameter.Type == draft.Type)?.Parameter;

    private void ApplyParameter()
    {
        if (NewParameter is not { } draft)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(draft.Label))
        {
            NewParameterProblem = "Dê um nome ao campo.";
            return;
        }

        if (CheckExample(draft) is { } problem)
        {
            NewParameterProblem = problem;
            return;
        }

        var (edits, parameter, isNew) = PlanParameter(draft);
        if (Parameters.Count == 0)
        {
            foreach (var other in Editable().Where(v => !ReferenceEquals(v, current)))
            {
                other.Code = Template.EscapeLiteral(other.Code);
            }
        }

        if (isNew)
        {
            Parameters.Add(new(parameter, Refresh, RemoveParameter));
        }

        newParameter = null;
        Notify(nameof(NewParameter));
        CodeEditsRequested?.Invoke(this, edits);
        Refresh();
        FocusRequested?.Invoke(this, nameof(Code));
    }

    /// <summary>
    /// Trocas do campo em criação. No primeiro campo, um trecho que já parecia um marcador é protegido, para
    /// que o código original não seja reinterpretado.
    /// </summary>
    private (IReadOnlyList<TextEdit> Edits, RecipeParameter Parameter, bool IsNew) PlanParameter(NewParameter draft)
    {
        var label = draft.Label.Trim();
        var existing = ExistingParameter(draft);
        var parameter = existing ?? new RecipeParameter
        {
            // Um código com {{ tabela }}, de outra ferramenta, não pode passar a citar o campo novo.
            Id = Parametrizer.NewId(label, [.. Parameters.Select(p => p.Id), .. Editable().SelectMany(v => Template.NamesInBraces(v.Code))]),
            Label = label,
            Type = draft.Type,
            Example = Parametrizer.ValueOf(current.Code, draft.Start, draft.Length, draft.Type, current.Output),
        };
        var edits = Parametrizer.Extract(current.Code, draft.Start, draft.Length, current.Output, parameter.Id, draft.Type, draft.Everywhere);
        return (Parameters.Count > 0 ? edits : InOrder(edits, Template.EscapeEdits(current.Code)), parameter, existing is null);
    }

    /// <summary>O trecho original precisa ser um valor válido do tipo escolhido.</summary>
    private string? CheckExample(NewParameter draft)
    {
        if (Parametrizer.ExplainMismatch(current.Code, draft.Start, draft.Length, draft.Type, current.Output) is { } mismatch)
        {
            return mismatch;
        }

        var value = Parametrizer.ValueOf(current.Code, draft.Start, draft.Length, draft.Type, current.Output);
        var probe = new RecipeParameter { Id = "x", Label = draft.Label.Length > 0 ? draft.Label : "Campo", Type = draft.Type };
        return ParameterReader.Read(probe, value, current.Targets[0]).Issue?.Message;
    }

    private void RemoveParameter(ParameterRow row)
    {
        Parameters.Remove(row);
        IReadOnlyList<TextEdit> Edits(string code)
        {
            var inline = Parametrizer.Inline(code, row.Parameter);
            return Parameters.Count > 0 ? inline : InOrder(inline, Template.UnescapeEdits(code));
        }

        foreach (var other in Editable().Where(v => !ReferenceEquals(v, current)))
        {
            other.Code = Parametrizer.Apply(other.Code, Edits(other.Code));
        }

        if (IsEditable)
        {
            CodeEditsRequested?.Invoke(this, Edits(current.Code));
        }

        Refresh();
    }

    private IEnumerable<VariantDraft> Editable() => variants.Concat(diagnostics).Where(v => v.Source is null);

    private static List<TextEdit> InOrder(IEnumerable<TextEdit> first, IEnumerable<TextEdit> second) => [.. first.Concat(second).OrderBy(e => e.Start)];

    private void NotifyVariant()
    {
        // Recriar os botões tiraria o foco de quem navega pelo teclado, então só acontece quando a lista muda.
        if (Languages.Count != (variants.Count == 1 ? Vocabulary.Outputs.Count : variants.Count))
        {
            Languages = variants.Count == 1
                ? [.. Vocabulary.Outputs.Select(o => new Choice(o.Label, () => o.Output == current.Output, () => ChangeLanguage(o.Output)))]
                : [.. variants.Select(v => new Choice(LabelOf(v), () => ReferenceEquals(v, current), () => Select(v)))];
        }

        Choice.RefreshAll(Languages);
        Targets = [.. Vocabulary.Targets
            .Where(t => IsEditable && t.Target != Target.Generic && Vocabulary.CanRun(current.Output, t.Target))
            .Select(t => new TargetOption(t.Target, current.Targets.Contains(t.Target), ChangeTarget))];
        Notify(nameof(HasSeveralVariants));
        Notify(nameof(CanAddVariant));
        Notify(nameof(IsEditable));
        Notify(nameof(DerivedNote));
        Notify(nameof(Code));
        Notify(nameof(SelectionHint));
        Refresh();
    }

    private void Refresh()
    {
        foreach (var row in Parameters)
        {
            row.IsUsed = Editable().Any(v => Template.FindMarkers(v.Code).Any(m => m.ParameterId == row.Id));
        }

        if (NewParameter is { } draft)
        {
            NewParameterNote = DescribeParameter(draft);
            NewParameterProblem = CheckExample(draft);
        }

        Preview = ShowsPreview ? BuildPreview() : null;
        Notify(nameof(HasParameters));
        Notify(nameof(ShowsPreview));
    }

    private string DescribeParameter(NewParameter draft)
    {
        var note = Parametrizer.ExplainSurroundings(current.Code, draft.Start, draft.Length, draft.Type, current.Output);
        return ExistingParameter(draft) is { } existing
            && existing.Example != Parametrizer.ValueOf(current.Code, draft.Start, draft.Length, draft.Type, current.Output)
                ? $"O campo {existing.Label.Trim()} já existe com o exemplo {Shorten(existing.Example)}. O trecho passa a usar o mesmo valor. {note}".TrimEnd()
                : note;
    }

    /// <summary>Durante a criação de um campo, mostra como o código ficaria sem alterá-lo.</summary>
    private CodePreview BuildPreview()
    {
        var recipe = Build();
        var variant = recipe.Variants[variants.IndexOf(current)];
        if (NewParameter is { } draft && IsEditable)
        {
            var (edits, parameter, isNew) = PlanParameter(draft);
            var code = Parametrizer.Apply(current.Code, edits);
            variant = variant with { Body = Template.Parse(code) };
            recipe = recipe with { Parameters = isNew ? [.. recipe.Parameters, parameter] : recipe.Parameters, Variants = [variant] };
        }

        // Um marcador digitado à mão pode citar um campo inexistente. Nesse caso mostra o texto como está.
        var isComplete = variant.Body.Markers.All(m => recipe.FindParameter(m.ParameterId) is not null && TemplateFormats.Find(m.Format) is not null);
        if (!isComplete)
        {
            variant = variant with { Body = Template.Literal(variant.Body.Source), DeriveFrom = null, Wrapper = Wrapper.None };
        }

        var examples = recipe.Parameters.ToDictionary(p => p.Id, p => p.Example, StringComparer.Ordinal);
        return new(RecipeRenderer.Render(recipe, variant, variant.Targets[0], examples), variant.Output);
    }

    private static List<string> Split(string text) =>
        [.. text.Split(ListSeparators, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static string Shorten(string text) => text.Length <= 48 ? text : string.Concat(text.AsSpan(0, 47), "…");
}
