using CodeCookbook.Core.Recipes;
using CodeCookbook.Core.Search;
using CodeCookbook.Windows.Controls;
using CodeCookbook.Windows.Desktop;
using CodeCookbook.Windows.Editor;
using CodeCookbook.Windows.Storage;

namespace CodeCookbook.Windows.Palette;

/// <summary>
/// Estado da paleta. A busca é síncrona: cada tecla produz uma lista nova antes da próxima ser lida, então
/// Enter e Copiar sempre agem sobre a consulta visível e não existe resposta atrasada para descartar.
/// </summary>
public sealed class PaletteViewModel : ObservableObject
{
    private readonly RecipeLibrary library;
    private readonly UserData userData;
    private readonly IClipboard clipboard;
    private readonly Dictionary<string, Draft> drafts = new(StringComparer.Ordinal);

    private string query = "";
    private SearchFilters filters = SearchFilters.None;
    private bool browseAll;
    private bool isAdjusting;
    private bool isCopying;
    private bool isCodeCut;
    private SearchResponse response;
    private IReadOnlyList<ResultItem> results = [];
    private ResultItem? selected;
    private DetailViewModel? detail;
    private DetailViewModel? shownDetail;
    private EmptyState? empty;
    private StatusMessage? status;
    private IReadOnlyList<FilterChip> chips = [];
    private IReadOnlyList<MenuGroup> preferenceGroups = [];
    private IReadOnlyList<MenuGroup> targetGroups = [];
    private IReadOnlyList<MenuGroup> outputGroups = [];
    private IReadOnlyList<MenuGroup> moreGroups = [];
    private Notice? notice;
    private string hotkeyLabel = "";
    private bool isWelcomeVisible;

    public PaletteViewModel(RecipeLibrary library, UserData userData, IClipboard clipboard)
    {
        this.library = library;
        this.userData = userData;
        this.clipboard = clipboard;
        library.Changed += (_, _) => Refresh(keepSelection: true);

        ClearFilters = new(RemoveAllFilters);
        BrowseCatalog = new(() =>
        {
            // O botão some depois de usado. Sem isto, as setas e as letras ficariam sem destino.
            browseAll = true;
            Refresh(keepSelection: false);
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
        });
        Primary = new(() => _ = RunPrimaryAsync(), () => Detail is not null && !isCopying);
        CopyDiagnostic = new(() => _ = CopyDiagnosticAsync(), () => Detail?.Review?.Diagnostic is { Result.IsValid: true });
        Favorite = new(ToggleFavorite, () => Detail is not null);
        NewRecipe = new(RequestNewRecipe);
        EditRecipe = new(() => RequestEditor(Detail!.IsPersonal ? EditorIntent.Edit : EditorIntent.Duplicate), () => Detail is not null);
        DuplicateRecipe = new(() => RequestEditor(EditorIntent.Duplicate), () => Detail is not null);
        OpenPreferences = new(() => PreferencesRequested?.Invoke(this, EventArgs.Empty));
        DismissNotice = new(CloseNotice);

        response = library.Index.Search(Request());
        Refresh(keepSelection: false);
    }

    public event EventHandler<CopiedRecipe>? Copied;

    public event EventHandler<EditorRequest>? EditorRequested;

    public event EventHandler? PreferencesRequested;

    /// <summary>Pede que a janela leve o foco ao campo indicado. Nulo significa o botão principal.</summary>
    public event EventHandler<FieldViewModel?>? FieldFocusRequested;

    public event EventHandler? SearchFocusRequested;

    public ActionCommand ClearFilters { get; }

    public ActionCommand BrowseCatalog { get; }

    public ActionCommand Primary { get; }

    public ActionCommand CopyDiagnostic { get; }

    public ActionCommand Favorite { get; }

    public ActionCommand NewRecipe { get; }

    public ActionCommand EditRecipe { get; }

    public ActionCommand DuplicateRecipe { get; }

    public ActionCommand OpenPreferences { get; }

    public ActionCommand DismissNotice { get; }

    /// <summary>Último campo que recebeu o teclado.</summary>
    public FieldViewModel? ActiveField { get; set; }

    // ---------------------------------------------------------------- busca

    public string Query
    {
        get => query;
        set
        {
            if (Set(ref query, value ?? ""))
            {
                browseAll = false;
                Refresh(keepSelection: false);
            }
        }
    }

    public IReadOnlyList<ResultItem> Results
    {
        get => results;
        private set => Set(ref results, value);
    }

    public ResultItem? Selected
    {
        get => selected;
        set
        {
            if (Set(ref selected, value))
            {
                UpdateDetail();
            }
        }
    }

    /// <summary>Filtros reconhecidos no texto, para desenhar a marca sob cada palavra.</summary>
    public IReadOnlyList<DetectedFilter> DetectedFilters => response.Query.Filters;

    public IReadOnlyList<FilterChip> Chips
    {
        get => chips;
        private set => Set(ref chips, value);
    }

    public bool HasRestrictions => !filters.IsEmpty || response.Query.Filters.Count > 0;

    /// <summary>Aviso discreto sobre a lista: termo sem correspondência ou filtro ainda incompleto.</summary>
    public string? ListNote { get; private set; }

    /// <summary>Mostra "Ver todas" somente em repouso.</summary>
    public bool CanBrowse => query.Length == 0 && !HasRestrictions && !browseAll;

    public string BrowseLabel => $"Ver todas as {library.Index.Count} receitas";

    public EmptyState? Empty
    {
        get => empty;
        private set => Set(ref empty, value);
    }

    public string PreferenceLabel
    {
        get
        {
            var preference = userData.Settings.Preference;
            var platform = preference.Platform switch
            {
                Platform.Fabric => "Fabric",
                Platform.Databricks => "Databricks",
                _ => "Todos",
            };
            return $"{platform} · {preference.Output.Info().Label}";
        }
    }

    public IReadOnlyList<MenuGroup> PreferenceGroups
    {
        get => preferenceGroups;
        private set => Set(ref preferenceGroups, value);
    }

    public IReadOnlyList<MenuGroup> TargetGroups
    {
        get => targetGroups;
        private set => Set(ref targetGroups, value);
    }

    public IReadOnlyList<MenuGroup> OutputGroups
    {
        get => outputGroups;
        private set => Set(ref outputGroups, value);
    }

    public IReadOnlyList<MenuGroup> MoreGroups
    {
        get => moreGroups;
        private set => Set(ref moreGroups, value);
    }

    // ---------------------------------------------------------------- detalhe

    /// <summary>Detalhe do resultado selecionado. Toda ação usa este, mesmo que a janela ainda vá desenhá-lo.</summary>
    public DetailViewModel? Detail
    {
        get => detail;
        private set
        {
            var previous = detail;
            if (Set(ref detail, value))
            {
                if (previous is not null)
                {
                    previous.Changed -= OnDetailChanged;
                }

                if (value is not null)
                {
                    value.Changed += OnDetailChanged;
                }
            }
        }
    }

    /// <summary>
    /// Detalhe desenhado na janela. Montar formulário e prévia leva mais tempo que buscar, então a janela o
    /// atualiza logo depois da lista, e quem está digitando não espera por ele.
    /// </summary>
    public DetailViewModel? ShownDetail
    {
        get => shownDetail;
        private set => Set(ref shownDetail, value);
    }

    /// <summary>O foco está nos campos, não na busca. Em janela estreita decide o que aparece.</summary>
    public bool IsAdjusting
    {
        get => isAdjusting;
        set
        {
            if (Set(ref isAdjusting, value))
            {
                NotifyPrimary();
            }
        }
    }

    public bool IsReviewing => Detail?.Review is not null;

    public string PrimaryLabel => Detail switch
    {
        { Review: not null } => "Copiar código de escrita",
        { IsWrite: true, Result.IsValid: true } => "Revisar",
        null or { Result.IsValid: true } => "Copiar",
        _ => "Ajustar",
    };

    public string PrimaryKeys => Detail switch
    {
        { IsReadyToCopy: false, IsWrite: false, Result.IsValid: true } => "Ctrl + Enter",
        not null when !IsAdjusting => "Enter",
        _ => "Ctrl + Enter",
    };

    public bool IsPrimaryWrite => IsReviewing;

    public IReadOnlyList<KeyHint> Hints
    {
        get
        {
            if (IsReviewing)
            {
                return [new("↑ ↓", "Rolar"), new("Esc", "Voltar aos campos")];
            }

            if (Results.Count == 0)
            {
                return [new("Ctrl + N", "Criar receita"), new("Esc", "Ocultar")];
            }

            var hints = new List<KeyHint>();
            if (IsAdjusting)
            {
                hints.Add(new("Tab", "Próximo campo"));
            }
            else
            {
                hints.Add(new("↑ ↓", "Escolher"));
            }

            // O rodapé corta o que não cabe, então a saída vem antes do que é só conveniência.
            hints.Add(new("Esc", IsAdjusting ? "Voltar à busca" : "Ocultar"));
            if (Detail?.HasSeveralTabs == true)
            {
                hints.Add(new("Ctrl + Tab", "Linguagem"));
            }

            if (IsCodeCut)
            {
                hints.Add(new(IsAdjusting ? "Page Down" : "Ctrl + Page Down", "Rolar o código"));
            }

            return hints;
        }
    }

    /// <summary>A prévia não cabe inteira. A janela informa, e o rodapé passa a dizer como rolar.</summary>
    public bool IsCodeCut
    {
        get => isCodeCut;
        set
        {
            if (Set(ref isCodeCut, value))
            {
                Notify(nameof(Hints));
            }
        }
    }

    public StatusMessage? Status
    {
        get => status;
        private set => Set(ref status, value);
    }

    /// <summary>Faixa de aviso sobre arquivos ou gravação. Some quando a pessoa a dispensa.</summary>
    public Notice? Notice
    {
        get => notice;
        set => Set(ref notice, value);
    }

    public string HotkeyLabel
    {
        get => hotkeyLabel;
        set => Set(ref hotkeyLabel, value);
    }

    /// <summary>Boas-vindas da primeira execução, com o atalho visível.</summary>
    public bool IsWelcomeVisible
    {
        get => isWelcomeVisible;
        set => Set(ref isWelcomeVisible, value);
    }

    /// <summary>Há algo que a pessoa perderia se a janela sumisse ao clicar fora.</summary>
    public bool HasWorkInProgress => drafts.Values.Any(d => d.HasValues);

    // ---------------------------------------------------------------- teclado

    public void MoveSelection(int delta)
    {
        if (Results.Count == 0)
        {
            return;
        }

        var index = Selected is null ? 0 : Math.Clamp(IndexOf(Selected) + delta, 0, Results.Count - 1);
        Selected = Results[index];
    }

    /// <summary>Enter na busca: copia o que está pronto, abre campos ou a revisão. Nunca copia uma escrita.</summary>
    public Task UseSelectionAsync()
    {
        if (Detail is null)
        {
            return Task.CompletedTask;
        }

        if (IsReviewing)
        {
            // A escrita só sai pelo botão da própria revisão.
            FieldFocusRequested?.Invoke(this, null);
            return Task.CompletedTask;
        }

        if (Detail.IsReadyToCopy || Detail is { IsWrite: true, Result.IsValid: true })
        {
            return RunPrimaryAsync();
        }

        Adjust(Detail.Fields.FirstOrDefault());
        return Task.CompletedTask;
    }

    /// <summary>
    /// Ctrl + Enter e o botão principal. Uma escrita passa pela revisão primeiro e só a segunda ação copia.
    /// </summary>
    public Task RunPrimaryAsync()
    {
        if (Detail is not { } current)
        {
            return Task.CompletedTask;
        }

        if (!current.Result.IsValid)
        {
            Adjust(current.RevealProblems());
            return Task.CompletedTask;
        }

        if (current is { IsWrite: true, Review: null })
        {
            current.OpenReview();
            IsAdjusting = true;
            Status = null;
            NotifyPrimary();
            FieldFocusRequested?.Invoke(this, null);
            return Task.CompletedTask;
        }

        return CopyAsync(current);
    }

    /// <summary>Esc. Falso significa que não há mais para onde voltar e a janela deve ser ocultada.</summary>
    public bool Back()
    {
        if (IsReviewing)
        {
            // "Tentar novamente" copiaria a escrita fora da revisão.
            Status = null;
            Detail!.CloseReview();
            NotifyPrimary();
            FieldFocusRequested?.Invoke(this, Detail.Fields.FirstOrDefault());
            return true;
        }

        if (IsAdjusting)
        {
            FocusSearch();
            return true;
        }

        return false;
    }

    public void FocusSearch()
    {
        LeaveDetail();
        SearchFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A pessoa voltou para a busca, pelo teclado ou com um clique. Uma revisão aberta é encerrada.</summary>
    public void LeaveDetail()
    {
        if (IsReviewing)
        {
            Status = null;
            Detail!.CloseReview();
        }

        IsAdjusting = false;
        NotifyPrimary();
    }

    public void CycleVariant(int delta) => Detail?.Cycle(delta);

    public void ShowDetail() => ShownDetail = Detail;

    /// <summary>
    /// Backspace sobre um filtro. Logo depois de uma palavra reconhecida remove a expressão inteira; no
    /// início do campo remove o último filtro clicado. Devolve a nova posição do cursor, ou nulo para
    /// deixar a tecla agir normalmente.
    /// </summary>
    public int? RemoveFilterBefore(int caret)
    {
        if (response.Query.Raw == query && DetectedFilters.FirstOrDefault(f => f.Start + f.Length == caret) is { } typed)
        {
            Query = query.Remove(typed.Start, typed.Length);
            return typed.Start;
        }

        if (caret == 0 && Chips.LastOrDefault(c => !c.IsFromText) is { } chip)
        {
            chip.Remove.Execute(null);
            return 0;
        }

        return null;
    }

    public void ToggleFavorite()
    {
        if (Detail is not { } current)
        {
            return;
        }

        var value = !current.IsFavorite;
        var saved = userData.SetFavorite(current.Recipe.Id, value);
        current.IsFavorite = value;
        foreach (var item in Results.Where(r => r.Recipe.Id == current.Recipe.Id))
        {
            item.IsFavorite = value;
        }

        Status = saved.Saved
            ? new(value ? "Adicionada aos favoritos." : "Removida dos favoritos.", StatusKind.Info)
            : new(saved.Message, StatusKind.Problem);
    }

    // ---------------------------------------------------------------- ciclo de vida

    /// <summary>
    /// Ao ocultar: descarta rascunhos, consulta e filtros. Cada abertura começa previsível e nenhum valor
    /// preenchido fica na memória da interface.
    /// </summary>
    public void Reset()
    {
        drafts.Clear();
        query = "";
        filters = SearchFilters.None;
        browseAll = false;
        isAdjusting = false;
        IsWelcomeVisible = false;
        Status = null;
        Notify(nameof(Query));
        Notify(nameof(IsAdjusting));
        Detail = null;
        Refresh(keepSelection: false);
    }

    /// <summary>Preferências mudaram fora daqui, ou uma receita foi salva no editor.</summary>
    public void Refresh(bool keepSelection)
    {
        response = library.Index.Search(Request());
        var previousId = keepSelection ? Selected?.Recipe.Id : null;
        var selector = Selector();
        var items = new List<ResultItem>(response.Hits.Count);
        HitSection? section = null;
        foreach (var hit in response.Hits)
        {
            items.Add(new ResultItem(
                hit,
                ActiveChoice(hit.Recipe, selector, new(hit.Variant, hit.Target)),
                response,
                hit.Section == section ? null : SectionTitle(hit.Section, isFirst: section is null),
                userData.IsFavorite(hit.Recipe.Id)));
            section = hit.Section;
        }

        Chips = BuildChips();
        ListNote = BuildListNote();
        Empty = items.Count == 0 ? BuildEmptyState() : null;
        Results = items;
        selected = null;
        Selected = items.Find(i => i.Recipe.Id == previousId) ?? items.FirstOrDefault();
        if (items.Count == 0)
        {
            Detail = null;
            Notify(nameof(Selected));
        }

        Notify(nameof(HasRestrictions));
        Notify(nameof(DetectedFilters));
        Notify(nameof(ListNote));
        Notify(nameof(CanBrowse));
        Notify(nameof(BrowseLabel));
        Notify(nameof(PreferenceLabel));
        NotifyPrimary();
    }

    /// <summary>Mostra no resultado a receita recém-salva, mesmo que um filtro a escondesse.</summary>
    public void Reveal(SavedRecipe saved)
    {
        var recipe = saved.Recipe;
        drafts.Remove(recipe.Id);
        Detail = null;
        filters = SearchFilters.None;
        query = recipe.Title;
        Notify(nameof(Query));
        Refresh(keepSelection: false);
        if (Results.FirstOrDefault(r => r.Recipe.Id == recipe.Id) is null)
        {
            // Um título como "Notebook Databricks" é feito só de filtros. Entre aspas ele volta a ser texto.
            query = $"\"{recipe.Title.Replace('"', ' ')}\"";
            Notify(nameof(Query));
            Refresh(keepSelection: false);
        }

        if (Results.FirstOrDefault(r => r.Recipe.Id == recipe.Id) is { } item)
        {
            Selected = item;
        }

        Status = new(saved.Note.Length > 0 ? $"Receita salva. {saved.Note}" : "Receita salva em Minhas receitas.", StatusKind.Info);
    }

    public void Show(StatusMessage message) => Status = message;

    // ---------------------------------------------------------------- filtros

    public void OpenPreferenceMenu()
    {
        var current = userData.Settings.Preference;
        MenuOption Platform(string label, Platform? value) =>
            new(label, null, current.Platform == value, () => SavePreference(current with { Platform = value }));

        PreferenceGroups =
        [
            new("Mostrar primeiro", [Platform("Fabric", Core.Recipes.Platform.Fabric), Platform("Databricks", Core.Recipes.Platform.Databricks), Platform("Todos", null)]),
            new("Linguagem preferida", [.. Vocabulary.Outputs.Where(o => o.Output != Output.Text).Select(o =>
                new MenuOption(o.Label, null, current.Output == o.Output, () => SavePreference(current with { Output = o.Output })))]),
        ];
    }

    public void OpenTargetMenu()
    {
        TargetGroups =
        [
            new("Plataforma", [.. new[] { Platform.Fabric, Platform.Databricks }.Select(p => Option(
                p.Info().Label,
                filters.Platforms.Contains(p),
                filters with { Platforms = [p] },
                filters with { Platforms = Toggle(filters.Platforms, p) }))]),
            new("Destino", [.. Vocabulary.Targets
                .Where(t => t.Target != Target.Generic || library.PersonalCount > 0)
                .Select(t => Option(
                    t.ShortLabel,
                    filters.Targets.Contains(t.Target),
                    filters with { Targets = [t.Target] },
                    filters with { Targets = Toggle(filters.Targets, t.Target) }))]),
        ];
    }

    public void OpenOutputMenu()
    {
        OutputGroups =
        [
            new("Linguagem", [.. Vocabulary.Outputs
                .Where(o => o.Output != Output.Text || library.Index.Recipes.Any(r => r.Variants.Any(v => v.Output == Output.Text)))
                .Select(o => Option(
                    o.Label,
                    filters.Outputs.Contains(o.Output),
                    filters with { Outputs = [o.Output] },
                    filters with { Outputs = Toggle(filters.Outputs, o.Output) }))]),
        ];
    }

    public void OpenMoreMenu()
    {
        var categories = library.Index.Recipes
            .Select(r => r.Category)
            .Where(c => c.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase);
        MoreGroups =
        [
            new("Biblioteca",
            [
                Option("Favoritos", filters.FavoritesOnly, filters with { FavoritesOnly = true }, filters with { FavoritesOnly = !filters.FavoritesOnly }),
                Option("Minhas receitas", filters.PersonalOnly, filters with { PersonalOnly = true }, filters with { PersonalOnly = !filters.PersonalOnly }),
            ]),
            new("Efeito", [.. Enum.GetValues<Effect>()
                .Where(e => e != Effect.Unknown || library.PersonalCount > 0)
                .Select(e => Option(
                    e.Label(),
                    filters.Effects.Contains(e),
                    filters with { Effects = [e] },
                    filters with { Effects = Toggle(filters.Effects, e) }))]),
            new("Assunto", [.. categories.Select(c => Option(
                Capitalize(c),
                filters.Categories.Contains(c, StringComparer.OrdinalIgnoreCase),
                filters with { Categories = [c] },
                filters with { Categories = Toggle(filters.Categories, c) }))]),
        ];
    }

    private MenuOption Option(string label, bool isSelected, SearchFilters alone, SearchFilters toggled) =>
        new(label, library.Index.CountWith(Request(), alone), isSelected, () =>
        {
            filters = toggled;
            Refresh(keepSelection: true);

            // As contagens das outras opções mudam com a nova restrição.
            RebuildOpenMenus();
        });

    private void RebuildOpenMenus()
    {
        if (TargetGroups.Count > 0)
        {
            OpenTargetMenu();
        }

        if (OutputGroups.Count > 0)
        {
            OpenOutputMenu();
        }

        if (MoreGroups.Count > 0)
        {
            OpenMoreMenu();
        }
    }

    public void CloseMenus()
    {
        PreferenceGroups = [];
        TargetGroups = [];
        OutputGroups = [];
        MoreGroups = [];
    }

    private void SavePreference(SearchPreference preference)
    {
        var saved = userData.Save(userData.Settings with { Preference = preference });
        foreach (var draft in drafts.Values)
        {
            draft.Output = null;
        }

        Refresh(keepSelection: query.Length > 0);
        OpenPreferenceMenu();
        if (!saved.Saved)
        {
            Status = new($"Vale até fechar o aplicativo. {saved.Message}", StatusKind.Problem);
        }
    }

    /// <summary>Dispensar o aviso devolve o teclado para onde a pessoa estava: a revisão, o campo ou a busca.</summary>
    private void CloseNotice()
    {
        Notice = null;
        if (IsReviewing || IsAdjusting)
        {
            FieldFocusRequested?.Invoke(this, IsReviewing ? null : Detail?.Fields.FirstOrDefault(f => ReferenceEquals(f, ActiveField)) ?? Detail?.Fields.FirstOrDefault());
        }
        else
        {
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RemoveAllFilters()
    {
        filters = SearchFilters.None;
        var text = query;
        foreach (var typed in response.Query.Filters.OrderByDescending(f => f.Start))
        {
            text = text.Remove(typed.Start, typed.Length);
        }

        SetQueryAfterRemoval(text);
    }

    private void SetQueryAfterRemoval(string text)
    {
        query = string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Notify(nameof(Query));
        Refresh(keepSelection: false);
        SearchFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    private List<FilterChip> BuildChips()
    {
        var items = new List<FilterChip>();
        void Add(string label, SearchFilters without) => items.Add(new(label, false, new(() =>
        {
            filters = without;
            Refresh(keepSelection: true);
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
        })));

        foreach (var typed in response.Query.Filters)
        {
            items.Add(new(typed.Label, true, new(() => SetQueryAfterRemoval(query.Remove(typed.Start, typed.Length)))));
        }

        foreach (var p in filters.Platforms)
        {
            Add(p.Info().Label, filters with { Platforms = Toggle(filters.Platforms, p) });
        }

        foreach (var t in filters.Targets)
        {
            Add(t.Info().ShortLabel, filters with { Targets = Toggle(filters.Targets, t) });
        }

        foreach (var o in filters.Outputs)
        {
            Add(o.Info().Label, filters with { Outputs = Toggle(filters.Outputs, o) });
        }

        foreach (var c in filters.Categories)
        {
            Add(Capitalize(c), filters with { Categories = Toggle(filters.Categories, c) });
        }

        foreach (var e in filters.Effects)
        {
            Add(e.Label(), filters with { Effects = Toggle(filters.Effects, e) });
        }

        if (filters.FavoritesOnly)
        {
            Add("Favoritos", filters with { FavoritesOnly = false });
        }

        if (filters.PersonalOnly)
        {
            Add("Minhas receitas", filters with { PersonalOnly = false });
        }

        return items;
    }

    // ---------------------------------------------------------------- lista vazia

    private EmptyState BuildEmptyState()
    {
        var create = new EmptyAction("Criar receita", NewRecipe);
        var clear = new EmptyAction("Limpar filtros", ClearFilters);
        var text = response.Query.Text.Length > 0 ? response.Query.Text : string.Join(' ', response.Query.Literals);

        if (response.Conflict is { } conflict)
        {
            return new(
                "Esses filtros não combinam",
                $"Nenhuma receita pode atender a {conflict.First} e {conflict.Second} ao mesmo tempo. Remova um deles.",
                [.. Chips.Take(3).Select(c => new EmptyAction($"Remover {c.Label}", c.Remove)), clear]);
        }

        if (filters.PersonalOnly && library.PersonalCount == 0)
        {
            return new("Você ainda não tem receitas próprias", "Guarde um trecho que você usa sempre. Basta título, linguagem e código.", [create, clear]);
        }

        if (filters.FavoritesOnly && userData.Favorites.Count == 0)
        {
            return new("Nenhum favorito ainda", "Selecione uma receita e pressione Ctrl + D para deixá-la sempre à mão.", [clear]);
        }

        if (HasRestrictions)
        {
            var explanation = library.Index.ExplainEmpty(Request());
            if (explanation.WithoutFilters > 0)
            {
                var actions = explanation.OtherTargets
                    .OrderBy(t => MatchesPreference(t.Target) ? 0 : 1)
                    .Take(2)
                    .Select(t => new EmptyAction($"Mudar destino para {t.Target.Info().ShortLabel}", new(() => SwitchTarget(t.Target))));
                var count = explanation.WithoutFilters;
                return new(
                    text.Length > 0 ? $"Nada para “{text}” com estes filtros" : "Nenhuma receita com estes filtros",
                    count == 1 ? "Há 1 receita quando os filtros são removidos." : $"Há {count} receitas quando os filtros são removidos.",
                    [.. actions, clear]);
            }
        }

        var browse = new EmptyAction(BrowseLabel, new(() =>
        {
            SetQueryAfterRemoval("");
            BrowseCatalog.Execute(null);
        }));
        return new(
            $"Nada encontrado para “{text}”",
            "Tente outra palavra, em português ou inglês. Se a tarefa ainda não existe aqui, guarde a sua solução.",
            HasRestrictions ? [create, clear] : [browse, create]);
    }

    /// <summary>Troca só o destino. Os termos e os demais filtros continuam.</summary>
    private void SwitchTarget(Target target)
    {
        var text = query;
        foreach (var typed in response.Query.Filters.Where(f => f.Category != FilterCategory.Output).OrderByDescending(f => f.Start))
        {
            text = text.Remove(typed.Start, typed.Length);
        }

        var outputs = filters.Outputs.Where(o => Vocabulary.CanRun(o, target)).ToList();
        filters = filters with { Platforms = [], Targets = [target], Outputs = outputs };
        SetQueryAfterRemoval(text);
    }

    private bool MatchesPreference(Target target) =>
        userData.Settings.Preference.Platform is not { } platform || target.Info().Platform == platform;

    private string? BuildListNote()
    {
        if (response.Hits.Count == 0)
        {
            return null;
        }

        if (response.PendingFilter is { } pending)
        {
            return $"Continue digitando “{pending}” para filtrar.";
        }

        // As palavras escondidas por um filtro levam à lista vazia, então aqui só restam as desconhecidas.
        var unknown = response.UnmatchedTerms.Take(3).Select(t => $"“{t}”").ToList();
        return unknown.Count switch
        {
            0 => null,
            1 => $"Nenhuma receita menciona {unknown[0]}. Estas combinam com o resto da busca.",
            _ => $"Nenhuma receita menciona {string.Join(", ", unknown.SkipLast(1))} nem {unknown[^1]}. Estas combinam com o resto da busca.",
        };
    }

    // ---------------------------------------------------------------- seleção e cópia

    private void UpdateDetail()
    {
        if (Selected is not { } item)
        {
            return;
        }

        var choices = Selector().Compatible(item.Recipe);
        if (Detail is { } current && ReferenceEquals(current.Recipe, item.Recipe))
        {
            current.Retarget(choices, item.Choice);
            current.IsFavorite = item.IsFavorite;
        }
        else
        {
            Status = null;
            Detail = new DetailViewModel(item.Recipe, choices, item.Choice, DraftOf(item.Recipe.Id), item.IsFavorite);
        }

        NotifyPrimary();
    }

    private void OnDetailChanged(object? sender, EventArgs e)
    {
        if (Detail is { } current && Selected is { } item && ReferenceEquals(item.Recipe, current.Recipe))
        {
            item.Choice = current.Choice;
        }

        Status = null;
        NotifyPrimary();
    }

    private void Adjust(FieldViewModel? field)
    {
        IsAdjusting = true;
        NotifyPrimary();
        FieldFocusRequested?.Invoke(this, field);
    }

    /// <summary>O texto é capturado aqui, do mesmo resultado que a prévia mostra.</summary>
    private async Task CopyAsync(DetailViewModel source)
    {
        if (isCopying || source.Result.Code is not { } code)
        {
            return;
        }

        isCopying = true;
        try
        {
            if (!await clipboard.SetTextAsync(code))
            {
                Status = new(
                    "Outro programa está usando a área de transferência. Nada foi perdido.",
                    StatusKind.Problem, "Tentar novamente", new(() => _ = CopyAsync(source)));
                return;
            }

            var saved = userData.RecordCopy(source.Recipe.Id);
            Status = saved.Saved ? null : new(saved.Message, StatusKind.Problem);
            Copied?.Invoke(this, new(source.Title, source.Choice.Variant.Output.Info().Label, source.PasteHint));
        }
        finally
        {
            isCopying = false;
        }
    }

    /// <summary>Copia só a consulta de leitura e mantém a revisão aberta para o passo seguinte.</summary>
    private async Task CopyDiagnosticAsync()
    {
        if (isCopying || Detail?.Review?.Diagnostic?.Result.Code is not { } code)
        {
            return;
        }

        isCopying = true;
        try
        {
            Status = await clipboard.SetTextAsync(code)
                ? new("Diagnóstico copiado. Execute no notebook e volte aqui para copiar a escrita.", StatusKind.Info)
                : new("Outro programa está usando a área de transferência.", StatusKind.Problem, "Tentar novamente", new(() => _ = CopyDiagnosticAsync()));
        }
        finally
        {
            isCopying = false;
        }
    }

    /// <summary>Quando a busca não acha nada, o que foi digitado vira o título da receita nova.</summary>
    private void RequestNewRecipe() =>
        EditorRequested?.Invoke(this, new(EditorIntent.New, null, Results.Count == 0 ? response.Query.Text : null));

    private void RequestEditor(EditorIntent intent)
    {
        if (Detail is { } current)
        {
            EditorRequested?.Invoke(this, new(intent, current.Recipe, null, current.Choice));
        }
    }

    private VariantChoice ActiveChoice(Recipe recipe, VariantSelector selector, VariantChoice suggested)
    {
        if (!drafts.TryGetValue(recipe.Id, out var draft) || draft.Output is not { } output)
        {
            return suggested;
        }

        return selector.Compatible(recipe).FirstOrDefault(c => c.Variant.Output == output) ?? suggested;
    }

    private Draft DraftOf(string id)
    {
        if (!drafts.TryGetValue(id, out var draft))
        {
            drafts[id] = draft = new Draft();
        }

        return draft;
    }

    private VariantSelector Selector() => new(response.EffectiveFilters, userData.Settings.Preference);

    private SearchRequest Request() => new()
    {
        Text = query,
        Filters = filters,
        Preference = userData.Settings.Preference,
        Favorites = userData.Favorites,
        Recent = userData.Recent,
        BrowseAll = browseAll,
    };

    private int IndexOf(ResultItem item)
    {
        for (var i = 0; i < Results.Count; i++)
        {
            if (ReferenceEquals(Results[i], item))
            {
                return i;
            }
        }

        return 0;
    }

    private void NotifyPrimary()
    {
        Notify(nameof(IsReviewing));
        Notify(nameof(PrimaryLabel));
        Notify(nameof(PrimaryKeys));
        Notify(nameof(IsPrimaryWrite));
        Notify(nameof(Hints));
    }

    private static string? SectionTitle(HitSection section, bool isFirst) => section switch
    {
        HitSection.Approximate => "Parecidas",
        HitSection.Favorites => "Favoritos",
        HitSection.Recent => "Recentes",
        HitSection.Suggestions => "Para começar",
        HitSection.All => isFirst ? "Todas as receitas" : "Mais receitas",
        _ => null,
    };

    private static List<T> Toggle<T>(IReadOnlyList<T> values, T value)
    {
        var next = values.ToList();
        if (!next.Remove(value))
        {
            next.Add(value);
        }

        return next;
    }

    private static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpper(text[0], System.Globalization.CultureInfo.CurrentCulture) + text[1..];
}
