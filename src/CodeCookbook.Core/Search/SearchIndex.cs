using System.Globalization;
using System.Numerics;
using CodeCookbook.Core.Recipes;

namespace CodeCookbook.Core.Search;

/// <summary>
/// Índice em memória, imutável. Editar uma receita troca o índice inteiro, então uma consulta nunca
/// enxerga um estado intermediário.
/// </summary>
public sealed class SearchIndex
{
    private const int MaxTerms = 24;
    private const int MinFuzzyLength = 5;
    private const int MaxIndexedCode = 50_000;

    /// <summary>Parte da consulta que um resultado parcial precisa atender. Abaixo disso ele atrapalha.</summary>
    private const double MinCoverage = 0.35;

    /// <summary>Nota mínima de um resultado parcial. Uma palavra perdida no resumo ou no código não basta.</summary>
    private const double MinPartialScore = 0.25;

    /// <summary>
    /// Palavra que nenhuma receita conhece, como "fornecedor", pesa tanto quanto uma que todas têm. Ela não
    /// ajuda a escolher, então também não pode esconder a resposta às outras.
    /// </summary>
    private static readonly double UnknownWeight = Math.Log(2);

    private static readonly string[] SuggestedIds = ["table.read", "quality.duplicates", "spark.version"];

    private static readonly CompareInfo Alphabetical = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;

    private readonly Entry[] entries;
    private readonly Dictionary<string, int> entryById;

    /// <summary>Lugar de cada receita na ordem alfabética. Comparar títulos pelas regras do idioma é caro para cada tecla.</summary>
    private readonly int[] titleRanks;
    private readonly PhraseInfo[] phrases;
    private readonly Dictionary<string, List<int>> exactPhrases;
    private readonly string[] vocabulary;
    private readonly Posting[][] postings;
    private readonly Dictionary<string, List<int>> tokensByStem;

    /// <summary>Palavras dos sinônimos que não estão em nenhuma receita, para corrigir a digitação delas.</summary>
    private readonly string[] otherWords;

    /// <summary>Posições dos apelidos em forma de pergunta.</summary>
    private readonly int[] questions;

    private enum Field : byte
    {
        Phrase,
        Tag,
        Summary,
        Code,
    }

    private enum TermMatch : byte
    {
        Title,
        TitleSynonym,
        TitlePrefix,
        Tag,
        Summary,
        Code,
        Typo,
        TypoSynonym,
        None,
    }

    /// <summary>Posição de um token. <c>Index</c> é o título ou alias, ou a variante quando é código.</summary>
    private readonly record struct Posting(int Entry, Field Field, int Index);

    /// <summary>As frases de uma receita são contíguas: primeiro o título, depois os aliases.</summary>
    private sealed record Entry(Recipe Recipe, int Position, int TitlePhrase, int EndPhrase, string FoldedDetails, string[] FoldedCode);

    private sealed record PhraseInfo(string Text, string Folded, int TokenCount, int QuestionTokens);

    private sealed record Term(string Text, string Stem, bool IsWeak, bool IsLast);

    private readonly record struct Candidate(int Token, TermMatch Match, double Quality, int HighlightLength);

    private SearchIndex(
        Entry[] entries, PhraseInfo[] phrases, Dictionary<string, List<int>> exactPhrases, string[] vocabulary,
        Posting[][] postings, Dictionary<string, List<int>> tokensByStem)
    {
        this.entries = entries;
        this.phrases = phrases;
        this.exactPhrases = exactPhrases;
        this.vocabulary = vocabulary;
        this.postings = postings;
        this.tokensByStem = tokensByStem;
        entryById = entries.ToDictionary(e => e.Recipe.Id, e => e.Position, StringComparer.Ordinal);
        titleRanks = new int[entries.Length];
        var alphabetical = entries
            .OrderBy(e => e.Recipe.Title, Comparer<string>.Create((a, b) => Alphabetical.Compare(a, b, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)))
            .ThenBy(e => e.Recipe.Id, StringComparer.Ordinal);
        foreach (var (rank, entry) in alphabetical.Index())
        {
            titleRanks[entry.Position] = rank;
        }

        questions = [.. Enumerable.Range(0, phrases.Length).Where(i => phrases[i].QuestionTokens > 0)];
        otherWords = [.. Synonyms.Words.Where(w => w.Length >= MinFuzzyLength - 1 && Array.BinarySearch(vocabulary, w, StringComparer.Ordinal) < 0)];
    }

    public int Count => entries.Length;

    public IEnumerable<Recipe> Recipes => entries.Select(e => e.Recipe);

    public Recipe? Find(string id) => entryById.TryGetValue(id, out var position) ? entries[position].Recipe : null;

    public static SearchIndex Build(IEnumerable<Recipe> recipes)
    {
        ArgumentNullException.ThrowIfNull(recipes);

        var entries = new List<Entry>();
        var phrases = new List<PhraseInfo>();
        var exact = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var tokens = new Dictionary<string, HashSet<Posting>>(StringComparer.Ordinal);

        void Add(string token, Posting posting)
        {
            if (!tokens.TryGetValue(token, out var list))
            {
                tokens[token] = list = [];
            }

            list.Add(posting);
        }

        void AddText(string text, Posting posting)
        {
            foreach (var token in SearchText.Segments(text))
            {
                if (!SearchText.IsConnective(token.Text))
                {
                    Add(token.Text, posting);
                }
            }

            foreach (var name in SearchText.TechnicalNames(text))
            {
                Add(name, posting);
            }
        }

        foreach (var recipe in recipes)
        {
            var id = entries.Count;
            var titlePhrase = phrases.Count;
            foreach (var text in recipe.Aliases.Prepend(recipe.Title))
            {
                var folded = SearchText.Fold(text);
                var words = SearchText.Segments(text).Where(t => !SearchText.IsConnective(t.Text)).ToList();
                var isQuestion = phrases.Count > titlePhrase && words.Count > 0 && SearchText.IsInterrogative(words[0].Text);
                AddText(text, new(id, Field.Phrase, phrases.Count));
                phrases.Add(new(text, folded, Math.Max(words.Count, 1), isQuestion ? words.Count(w => !SearchText.IsGeneric(w.Text)) : 0));

                var compact = SearchText.Compact(text);
                if (!exact.TryGetValue(compact, out var owners))
                {
                    exact[compact] = owners = [];
                }

                if (!owners.Contains(id))
                {
                    owners.Add(id);
                }
            }

            var tags = string.Join('\n', recipe.Tags.Append(recipe.Category));
            var summary = string.Join('\n', recipe.Parameters.Select(p => p.Label).Prepend(recipe.Summary));
            AddText(tags, new(id, Field.Tag, 0));
            AddText(summary, new(id, Field.Summary, 0));

            var code = new string[recipe.Variants.Count];
            for (var v = 0; v < recipe.Variants.Count; v++)
            {
                code[v] = CodeText(recipe.Variants[v]);
                AddText(code[v], new(id, Field.Code, v));
            }

            entries.Add(new(recipe, id, titlePhrase, phrases.Count, SearchText.Fold($"{tags}\n{summary}"), [.. code.Select(SearchText.Fold)]));
        }

        var vocabulary = tokens.Keys.ToArray();
        Array.Sort(vocabulary, StringComparer.Ordinal);
        var postings = new Posting[vocabulary.Length][];
        var byStem = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var t = 0; t < vocabulary.Length; t++)
        {
            postings[t] = [.. tokens[vocabulary[t]]];
            var stem = SearchText.Stem(vocabulary[t]);
            if (!byStem.TryGetValue(stem, out var siblings))
            {
                byStem[stem] = siblings = [];
            }

            siblings.Add(t);
        }

        return new([.. entries], [.. phrases], exact, vocabulary, postings, byStem);
    }

    public SearchResponse Search(SearchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var query = Interpret(request.Text);
        var pending = QueryParser.PendingFilterWord(query);
        if (pending is not null && !IsStartOfKnownWord(pending))
        {
            return WithoutPending(pending);
        }

        var response = Run(query, request);
        return pending is not null && response.Hits.Count == 0 && response.Conflict is null ? WithoutPending(pending) : response;

        SearchResponse WithoutPending(string word)
        {
            var shorter = query with { Text = query.Text[..^word.Length].TrimEnd() };
            return Run(shorter, request with { BrowseAll = true }) with { Query = query, PendingFilter = word };
        }
    }

    /// <summary>
    /// Quem digita inteiro o título "Listar arquivos no Databricks" quer essa receita. Nesse caso o nome da
    /// plataforma faz parte do título e não vira filtro.
    /// </summary>
    private ParsedQuery Interpret(string text)
    {
        var query = QueryParser.Parse(text);
        return query.Filters.Count > 0 && query.Text.Length > 0 && query.Literals.Count == 0 && exactPhrases.ContainsKey(SearchText.Compact(text))
            ? query with { Text = text.Trim(), Filters = [] }
            : query;
    }

    private bool IsStartOfKnownWord(string word)
    {
        var folded = SearchText.Fold(word);
        return FindCandidates(new(folded, SearchText.Stem(folded), IsWeak: false, IsLast: true))
            .Exists(c => c.Match is not (TermMatch.Typo or TermMatch.TypoSynonym));
    }

    /// <summary>Quantas tarefas cada opção de uma categoria traria, mantendo as demais restrições.</summary>
    public int CountWith(SearchRequest request, SearchFilters filters) =>
        Search(request with { Filters = filters, BrowseAll = true }).Hits.Count;

    /// <summary>Diferencia ausência no catálogo de restrição de filtro e sugere destinos que resolvem.</summary>
    public EmptyExplanation ExplainEmpty(SearchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var query = Interpret(request.Text);
        var unfiltered = query with { Filters = [] };
        var open = request with { Filters = SearchFilters.None, BrowseAll = true };
        var total = Run(unfiltered, open).Hits.Count;
        if (total == 0)
        {
            return new(0, []);
        }

        var effective = Merge(request.Filters, query);
        var others = new List<(Target, int)>();
        if (effective.Targets.Count + effective.Platforms.Count > 0)
        {
            foreach (var target in Vocabulary.Targets.Where(t => t.Target != Target.Generic))
            {
                var filters = effective with { Platforms = [], Targets = [target.Target] };
                var count = Run(unfiltered, open with { Filters = filters }).Hits.Count;
                if (count > 0)
                {
                    others.Add((target.Target, count));
                }
            }
        }

        return new(total, others);
    }

    private SearchResponse Run(ParsedQuery query, SearchRequest request)
    {
        var filters = Merge(request.Filters, query);
        var response = new SearchResponse { Query = query, Hits = [], EffectiveFilters = filters };
        if (FindConflict(filters) is { } conflict)
        {
            return response with { Conflict = conflict };
        }

        var context = new Context(request, filters);
        if (!query.HasText)
        {
            return response with { Hits = List(context, request.BrowseAll) };
        }

        return Match(query, context, response);
    }

    private static SearchFilters Merge(SearchFilters clicked, ParsedQuery query) =>
        query.Filters.Count == 0
            ? clicked
            : clicked with
            {
                Platforms = [.. clicked.Platforms.Union(query.Filters.SelectMany(f => f.Platforms))],
                Targets = [.. clicked.Targets.Union(query.Filters.SelectMany(f => f.Targets))],
                Outputs = [.. clicked.Outputs.Union(query.Filters.SelectMany(f => f.Outputs))],
            };

    private static FilterConflict? FindConflict(SearchFilters filters)
    {
        var allowed = VariantSelector.AllowedTargets(filters);
        if (allowed is null)
        {
            return null;
        }

        if (allowed.Count == 0)
        {
            return new(Names(filters.Platforms.Select(p => p.Info().Label)), Names(filters.Targets.Select(t => t.Info().ShortLabel)));
        }

        var outputsFit = filters.Outputs.Count == 0 || filters.Outputs.Any(o => allowed.Any(t => Vocabulary.CanRun(o, t)));
        return outputsFit
            ? null
            : new(
                Names(filters.Targets.Count > 0 ? filters.Targets.Select(t => t.Info().ShortLabel) : filters.Platforms.Select(p => p.Info().Label)),
                Names(filters.Outputs.Select(o => o.Info().Label)));

        static string Names(IEnumerable<string> names) => string.Join(" ou ", names);
    }

    // ---------------------------------------------------------------- listas sem texto

    private List<SearchHit> List(Context context, bool browseAll)
    {
        var hits = new List<SearchHit>();
        var seen = new HashSet<int>();

        void AddKnown(IEnumerable<string> ids, HitSection section)
        {
            foreach (var id in ids)
            {
                if (entryById.TryGetValue(id, out var position) && !seen.Contains(position)
                    && context.Choose(entries[position].Recipe) is { } choice)
                {
                    seen.Add(position);
                    hits.Add(new(entries[position].Recipe, choice.Variant, choice.Target, section, MatchBand.None, 0, null));
                }
            }
        }

        if (!context.Filters.IsEmpty)
        {
            AddRest(HitSection.Results);
            return hits;
        }

        AddKnown(context.Request.Favorites, HitSection.Favorites);
        AddKnown(context.Request.Recent, HitSection.Recent);
        if (browseAll)
        {
            AddRest(HitSection.All);
        }
        else
        {
            AddKnown(SuggestedIds, HitSection.Suggestions);
        }

        return hits;

        void AddRest(HitSection section) =>
            hits.AddRange(entries
                .Where(e => !seen.Contains(e.Position))
                .Select(e => (e.Recipe, Choice: context.Choose(e.Recipe)))
                .Where(x => x.Choice is not null)
                .Select(x => new SearchHit(x.Recipe, x.Choice!.Variant, x.Choice.Target, section, MatchBand.None, 0, null))
                .OrderBy(h => (context.PreferenceRank(h), titleRanks[entryById[h.Recipe.Id]])));
    }

    // ---------------------------------------------------------------- busca por texto

    private SearchResponse Match(ParsedQuery query, Context context, SearchResponse response)
    {
        var allowed = new uint[entries.Length];
        for (var e = 0; e < entries.Length; e++)
        {
            allowed[e] = context.AllowedVariants(entries[e].Recipe);
        }

        var terms = BuildTerms(query);
        if (terms.Count == 0 && query.Literals.Count == 0)
        {
            // Só símbolos, como "@@@". Não há o que procurar.
            return response;
        }

        var candidates = terms.ConvertAll(FindCandidates);
        var board = Fill(terms, candidates, allowed, wholeQuestions: true);
        var results = Rank(query, context, allowed, terms, board);
        if (results.Count == 0 && board.HasSilencedQuestion)
        {
            // Último recurso: a palavra solta de uma pergunta de exemplo, desde que não falte nenhuma outra.
            board = Fill(terms, candidates, allowed, wholeQuestions: false);
            results = Rank(query, context, allowed, terms, board);
            results.RemoveAll(h => h.Band == MatchBand.Partial);
        }

        // Uma resposta com todos os termos dispensa as que só têm alguns. E, quando os filtros escondem justamente
        // a receita de um termo, como "merge" no endpoint SQL, mostrar o resto enganaria.
        if (board.HasHiddenTerm || results.Exists(h => h.Band != MatchBand.Partial))
        {
            results.RemoveAll(h => h.Band == MatchBand.Partial);
        }
        else if (results.Count > 0)
        {
            var floor = results.Max(h => h.Score) * 0.5;
            results.RemoveAll(h => h.Score < floor);
        }

        // "excluir" aparece no resumo do MERGE, que justamente não exclui nada. Isso sugere, mas não afirma.
        var isApproximate = results.Count > 0 && results.TrueForAll(h => h.Band is MatchBand.Summary or MatchBand.Code or MatchBand.Partial);

        results = context.Sort(results);
        return response with
        {
            Hits = isApproximate ? [.. results.Select(h => h with { Section = HitSection.Approximate })] : results,
            MatchedTokens = Highlights(candidates),
            UnmatchedTerms = isApproximate || results.Count == 0
                ? [.. terms.Where((term, t) => !term.IsWeak && !board.AnyMatch(t)).Select(term => term.Text)]
                : [],
        };
    }

    private List<SearchHit> Rank(ParsedQuery query, Context context, uint[] allowed, List<Term> terms, Scoreboard board)
    {
        var compact = query.Literals.Count == 0 ? SearchText.Compact(query.Text) : "";
        var exact = exactPhrases.GetValueOrDefault(compact) ?? [];
        var folded = SearchText.Fold(query.Text);
        var results = new List<SearchHit>();
        for (var e = 0; e < entries.Length; e++)
        {
            if (allowed[e] == 0)
            {
                continue;
            }

            var entry = entries[e];
            var literalBand = MatchLiterals(entry, query.Literals, allowed[e]);
            if (literalBand is null)
            {
                continue;
            }

            var (band, score, phrase) = exact.Contains(e)
                ? (MatchBand.Exact, 1.0, BestPhrase(board, entry))
                : Score(board, entry, terms);
            if (terms.Count == 0)
            {
                (band, score) = (literalBand.Value, 1.0);
            }
            else if (band == MatchBand.None)
            {
                continue;
            }
            else if (literalBand > band && band != MatchBand.Partial)
            {
                band = literalBand.Value;
            }

            var among = band == MatchBand.Code ? VariantsWithText(query, folded, entry, allowed[e], terms, board) : allowed[e];
            var choice = context.Choose(entry.Recipe, among)!;
            results.Add(new(entry.Recipe, choice.Variant, choice.Target, HitSection.Results, band, score, AliasWorthShowing(board, entry, phrase)));
        }

        return results;
    }

    private Dictionary<string, int> Highlights(List<List<Candidate>> candidates)
    {
        var highlights = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var candidate in candidates.SelectMany(c => c))
        {
            var token = vocabulary[candidate.Token];
            highlights[token] = Math.Max(highlights.GetValueOrDefault(token), candidate.HighlightLength);
        }

        return highlights;
    }

    private static List<Term> BuildTerms(ParsedQuery query)
    {
        var tokens = SearchText.Segments(query.Text).Where(t => !SearchText.IsConnective(t.Text)).Take(MaxTerms).ToList();

        // Uma consulta feita só de ligações, como "a", ainda pode ser o começo de uma palavra.
        if (tokens.Count == 0)
        {
            tokens = [.. SearchText.Segments(query.Text).TakeLast(1)];
        }

        var endsOpen = query.Raw.Length > 0 && !char.IsWhiteSpace(query.Raw[^1]);
        var onlyGeneric = tokens.TrueForAll(t => SearchText.IsGeneric(t.Text));
        var terms = new List<Term>(tokens.Count);
        for (var i = 0; i < tokens.Count; i++)
        {
            var text = tokens[i].Text;
            if (terms.Exists(t => t.Text == text))
            {
                continue;
            }

            var isNumber = text.All(char.IsDigit) && tokens.Count > 1;
            terms.Add(new(text, SearchText.Stem(text), isNumber || (!onlyGeneric && SearchText.IsGeneric(text)), endsOpen && i == tokens.Count - 1));
        }

        return terms;
    }

    /// <summary>
    /// Reúne os tokens do índice que respondem a um termo, cada um pelo motivo mais forte. A aproximação
    /// por erro de digitação só entra quando o termo não tem nenhuma outra correspondência.
    /// </summary>
    private List<Candidate> FindCandidates(Term term)
    {
        var found = new List<Candidate>();
        var seen = new HashSet<int>();

        void Add(int token, TermMatch match, double quality, int highlight)
        {
            if (seen.Add(token))
            {
                found.Add(new(token, match, quality, highlight));
            }
        }

        var position = Array.BinarySearch(vocabulary, term.Text, StringComparer.Ordinal);
        if (position >= 0)
        {
            Add(position, TermMatch.Title, 1.0, term.Text.Length);
        }

        foreach (var token in tokensByStem.GetValueOrDefault(term.Stem) ?? [])
        {
            Add(token, TermMatch.Title, 0.95, vocabulary[token].Length);
        }

        foreach (var synonym in Synonyms.Of(term.Stem))
        {
            foreach (var token in tokensByStem.GetValueOrDefault(synonym) ?? [])
            {
                Add(token, TermMatch.TitleSynonym, 0.85, vocabulary[token].Length);
            }
        }

        if (term.IsLast || term.Text.Length >= 3)
        {
            var isWord = Synonyms.Contains(term.Text);
            for (var i = position >= 0 ? position : ~position; i < vocabulary.Length; i++)
            {
                if (!vocabulary[i].StartsWith(term.Text, StringComparison.Ordinal))
                {
                    break;
                }

                // "mes" é uma palavra completa. Pode ser o começo de "mesclar", mas é menos provável.
                Add(i, TermMatch.TitlePrefix, (0.55 + (0.35 * term.Text.Length / vocabulary[i].Length)) * (isWord ? 0.5 : 1), term.Text.Length);
            }
        }

        // "mescl" já aponta para merge enquanto a pessoa termina de escrever "mesclar".
        if (found.Count == 0 && term.IsLast && term.Text.Length >= 3)
        {
            foreach (var word in otherWords.Where(w => w.StartsWith(term.Text, StringComparison.Ordinal)))
            {
                AddFamily(SearchText.Stem(word), TermMatch.TitleSynonym, 0.5);
            }
        }

        if (found.Count == 0 && term.Text.Length >= MinFuzzyLength)
        {
            var corrected = vocabulary.Concat(otherWords)
                .Where(w => w.Length >= MinFuzzyLength - 1 && SearchText.IsOneEditApart(term.Text, w))
                .ToList();
            foreach (var word in corrected)
            {
                if (Array.BinarySearch(vocabulary, word, StringComparer.Ordinal) is >= 0 and var token)
                {
                    Add(token, TermMatch.Typo, 0.7, word.Length);
                }
            }

            // Um sinônimo já é uma aproximação, então exige ao menos a mesma inicial: "funcao" não vira "juncao".
            foreach (var word in corrected.Where(w => w[0] == term.Text[0]))
            {
                AddFamily(SearchText.Stem(word), TermMatch.TypoSynonym, 0.6);
            }

            // Quem ainda está digitando pode ter errado no começo da palavra.
            if (found.Count == 0 && term.IsLast)
            {
                AddMistypedPrefixes(term.Text, Add);
            }
        }

        return found;

        void AddFamily(string stem, TermMatch match, double quality)
        {
            foreach (var relative in Synonyms.Of(stem).Prepend(stem))
            {
                foreach (var token in tokensByStem.GetValueOrDefault(relative) ?? [])
                {
                    Add(token, match, quality, vocabulary[token].Length);
                }
            }
        }
    }

    private void AddMistypedPrefixes(string text, Action<int, TermMatch, double, int> add)
    {
        for (var i = 0; i < vocabulary.Length; i++)
        {
            if (vocabulary[i].Length > text.Length && SearchText.IsOneEditApart(text, vocabulary[i][..text.Length]))
            {
                add(i, TermMatch.Typo, 0.5, text.Length);
            }
        }
    }

    /// <summary>
    /// Distribui as correspondências pelas receitas. O peso de cada termo sai do índice inteiro, sem olhar os
    /// filtros, então escolher um destino não muda a importância das palavras.
    /// </summary>
    private Scoreboard Fill(List<Term> terms, List<List<Candidate>> candidates, uint[] allowed, bool wholeQuestions)
    {
        var board = new Scoreboard(entries.Length, phrases.Length, terms.Count);
        for (var t = 0; t < terms.Count; t++)
        {
            foreach (var candidate in candidates[t])
            {
                foreach (var posting in postings[candidate.Token])
                {
                    if (posting.Field == Field.Phrase)
                    {
                        board.PhraseTerms[posting.Index] |= 1u << t;
                    }
                }
            }
        }

        if (wholeQuestions)
        {
            SilencePartialQuestions(terms, board);
        }

        var lastSeen = new int[entries.Length];
        for (var t = 0; t < terms.Count; t++)
        {
            var owners = 0;
            foreach (var candidate in candidates[t])
            {
                foreach (var posting in postings[candidate.Token])
                {
                    if (Evidence(board, candidate, posting) is not var (match, quality))
                    {
                        continue;
                    }

                    if (lastSeen[posting.Entry] != t + 1)
                    {
                        lastSeen[posting.Entry] = t + 1;
                        owners++;
                    }

                    // O corpo só conta quando a variante que o contém passou pelos filtros.
                    var variants = allowed[posting.Entry];
                    if (variants != 0 && (posting.Field != Field.Code || (variants & (1u << posting.Index)) != 0))
                    {
                        board.Record(posting.Entry, t, match, quality);
                    }
                }
            }

            // Termos raros pesam mais. "tabela" aparece em quase tudo e decide pouco.
            board.Weights[t] = owners == 0 ? UnknownWeight : Math.Log(1 + ((double)entries.Length / owners));
            board.HasHiddenTerm |= owners > 0 && !terms[t].IsWeak && !board.AnyMatch(t);
        }

        return board;
    }

    /// <summary>
    /// "quais pedidos aparecem duas vezes" responde a quem repete a pergunta. Uma palavra solta dela, como
    /// "pedidos", não diz nada sobre duplicidade.
    /// </summary>
    private void SilencePartialQuestions(List<Term> terms, Scoreboard board)
    {
        var significant = 0u;
        for (var t = 0; t < terms.Count; t++)
        {
            significant |= terms[t].IsWeak ? 0 : 1u << t;
        }

        foreach (var i in questions)
        {
            var mask = board.PhraseTerms[i];
            if (mask != 0 && BitOperations.PopCount(mask & significant) * 2 < phrases[i].QuestionTokens)
            {
                board.PhraseTerms[i] = 0;
                board.HasSilencedQuestion = true;
            }
        }
    }

    /// <summary>Quanto vale encontrar o termo naquele lugar. Nulo quando não vale como resposta.</summary>
    private (TermMatch Match, double Quality)? Evidence(Scoreboard board, Candidate candidate, Posting posting) => posting.Field switch
    {
        Field.Phrase when board.PhraseTerms[posting.Index] != 0 => (candidate.Match, candidate.Quality),
        Field.Tag when !IsTinyPrefix(candidate) => (Weaker(candidate.Match, TermMatch.Tag), candidate.Quality * 0.6),
        Field.Summary when !IsTinyPrefix(candidate) => (Weaker(candidate.Match, TermMatch.Summary), candidate.Quality * 0.45),
        Field.Code when candidate.Match is not (TermMatch.TitleSynonym or TermMatch.TypoSynonym) =>
            (Weaker(candidate.Match, TermMatch.Code), candidate.Quality * 0.3),
        _ => null,
    };

    private bool IsTinyPrefix(Candidate candidate) =>
        candidate.Match == TermMatch.TitlePrefix && vocabulary[candidate.Token].Length <= 2;

    private static TermMatch Weaker(TermMatch a, TermMatch b) => a > b ? a : b;

    private (MatchBand Band, double Score, int? Phrase) Score(Scoreboard board, Entry entry, List<Term> terms)
    {
        var worst = TermMatch.Title;
        double total = 0, found = 0, sum = 0, bonus = 0;
        var strong = 0;
        var matched = 0;
        for (var t = 0; t < terms.Count; t++)
        {
            var match = board.MatchOf(entry.Position, t);
            if (terms[t].IsWeak)
            {
                bonus += match == TermMatch.None ? 0 : 0.03;
                continue;
            }

            strong++;
            total += board.Weights[t];
            if (match > worst)
            {
                worst = match;
            }

            if (match != TermMatch.None)
            {
                matched++;
                found += board.Weights[t];
                sum += board.Weights[t] * board.QualityOf(entry.Position, t) * (0.6 + (0.4 * PhraseCoverage(board, entry, t)));
            }
        }

        if (strong == 0 || matched == 0 || found / total < MinCoverage)
        {
            return (MatchBand.None, 0, null);
        }

        var phrase = BestPhrase(board, entry);
        var together = phrase is { } index ? BitOperations.PopCount(board.PhraseTerms[index]) : 0;
        var score = (sum / total) + bonus + (strong > 1 ? 0.1 * Math.Min(together, strong) / strong : 0) + (0.04 * Focus(board, entry));
        var band = worst switch
        {
            TermMatch.Title => MatchBand.Title,
            TermMatch.TitleSynonym => MatchBand.Synonym,
            TermMatch.TitlePrefix => MatchBand.Prefix,
            TermMatch.Tag => MatchBand.Tag,
            TermMatch.Summary => MatchBand.Summary,
            TermMatch.Code => MatchBand.Code,
            TermMatch.Typo or TermMatch.TypoSynonym => MatchBand.Typo,
            _ => MatchBand.Partial,
        };
        return band == MatchBand.Partial && score < MinPartialScore ? (MatchBand.None, 0, null) : (band, score, phrase);
    }

    /// <summary>
    /// Parte dos títulos e apelidos que fala do que foi digitado. Decide empates: "colunas" está em duas
    /// receitas, mas só uma delas trata de colunas o tempo todo.
    /// </summary>
    private static double Focus(Scoreboard board, Entry entry)
    {
        var related = 0;
        for (var i = entry.TitlePhrase; i < entry.EndPhrase; i++)
        {
            related += board.PhraseTerms[i] == 0 ? 0 : 1;
        }

        return (double)related / (entry.EndPhrase - entry.TitlePhrase);
    }

    /// <summary>Quanto do título ou alias que contém o termo foi coberto pela consulta.</summary>
    private double PhraseCoverage(Scoreboard board, Entry entry, int term)
    {
        double best = 0;
        for (var i = entry.TitlePhrase; i < entry.EndPhrase; i++)
        {
            var mask = board.PhraseTerms[i];
            if ((mask & (1u << term)) != 0)
            {
                best = Math.Max(best, Math.Min(1.0, (double)BitOperations.PopCount(mask) / phrases[i].TokenCount));
            }
        }

        return best;
    }

    /// <summary>O alias só aparece quando cobre algum termo que o título não mostra sozinho.</summary>
    private string? AliasWorthShowing(Scoreboard board, Entry entry, int? phrase) =>
        phrase is { } index && index != entry.TitlePhrase && (board.PhraseTerms[index] & ~board.PhraseTerms[entry.TitlePhrase]) != 0
            ? phrases[index].Text
            : null;

    private int? BestPhrase(Scoreboard board, Entry entry)
    {
        int? best = null;
        (int Terms, double Coverage) bestKey = (0, 0);
        for (var i = entry.TitlePhrase; i < entry.EndPhrase; i++)
        {
            var terms = BitOperations.PopCount(board.PhraseTerms[i]);
            var key = (terms, (double)terms / phrases[i].TokenCount);
            if (terms > 0 && key.CompareTo(bestKey) > 0)
            {
                (best, bestKey) = (i, key);
            }
        }

        return best;
    }

    /// <summary>Texto entre aspas precisa aparecer exatamente, sem aproximação. Nulo quando não aparece.</summary>
    private MatchBand? MatchLiterals(Entry entry, IReadOnlyList<string> literals, uint allowed)
    {
        var worst = MatchBand.Exact;
        foreach (var literal in literals)
        {
            MatchBand? band =
                phrases[entry.TitlePhrase..entry.EndPhrase].Any(p => p.Folded.Contains(literal, StringComparison.Ordinal)) ? MatchBand.Title
                : entry.FoldedDetails.Contains(literal, StringComparison.Ordinal) ? MatchBand.Summary
                : entry.FoldedCode.Where((code, v) => (allowed & (1u << v)) != 0 && code.Contains(literal, StringComparison.Ordinal)).Any() ? MatchBand.Code
                : null;
            if (band is null)
            {
                return null;
            }

            worst = band.Value > worst ? band.Value : worst;
        }

        return worst;
    }

    /// <summary>
    /// Quem digita COUNT_BIG quer o código que tem COUNT_BIG, mesmo preferindo outra linguagem. Sem uma variante
    /// com tudo o que foi digitado, vale a sugestão de sempre.
    /// </summary>
    private static uint VariantsWithText(ParsedQuery query, string folded, Entry entry, uint allowed, List<Term> terms, Scoreboard board)
    {
        var whole = query.Literals.Count == 0 ? With(allowed, folded) : 0;
        if (whole != 0)
        {
            return whole;
        }

        var among = allowed;
        foreach (var literal in query.Literals)
        {
            among &= Found(literal);
        }

        for (var t = 0; t < terms.Count; t++)
        {
            if (board.MatchOf(entry.Position, t) == TermMatch.Code)
            {
                among &= Found(terms[t].Text);
            }
        }

        return among == 0 ? allowed : among;

        // Um termo que só está no título não decide a linguagem.
        uint Found(string text) => With(allowed, text) is var found && found == 0 ? allowed : found;

        uint With(uint variants, string text)
        {
            var found = 0u;
            for (var v = 0; v < entry.FoldedCode.Length && v < 32; v++)
            {
                found |= (variants & (1u << v)) != 0 && HasName(entry.FoldedCode[v], text) ? 1u << v : 0;
            }

            return found;
        }
    }

    /// <summary>O texto aparece sem ser o fim de um nome maior: "spark.sql" não está em "pyspark.sql".</summary>
    private static bool HasName(string code, string text)
    {
        for (var at = code.IndexOf(text, StringComparison.Ordinal); at >= 0; at = code.IndexOf(text, at + 1, StringComparison.Ordinal))
        {
            if (at == 0 || !char.IsLetterOrDigit(code[at - 1]) || !char.IsLetterOrDigit(text[0]))
            {
                return true;
            }
        }

        return false;
    }

    private static string CodeText(RecipeVariant variant)
    {
        var text = string.Join(' ', variant.Body.Segments.OfType<LiteralSegment>().Select(s => s.Text));
        if (variant.Wrapper == Wrapper.SparkSqlPython)
        {
            text = $"{variant.Binding} spark.sql(\"{text}\")";
        }

        return text.Length <= MaxIndexedCode ? text : text[..MaxIndexedCode];
    }

    /// <summary>Melhor correspondência de cada termo em cada receita.</summary>
    private sealed class Scoreboard
    {
        private readonly int termCount;
        private readonly TermMatch[] matches;
        private readonly double[] qualities;

        public Scoreboard(int entryCount, int phraseCount, int termCount)
        {
            this.termCount = termCount;
            matches = new TermMatch[entryCount * termCount];
            Array.Fill(matches, TermMatch.None);
            qualities = new double[entryCount * termCount];
            PhraseTerms = new uint[phraseCount];
            Weights = new double[termCount];
        }

        public double[] Weights { get; }

        public bool HasSilencedQuestion { get; set; }

        /// <summary>Algum termo só existe em receitas que os filtros esconderam.</summary>
        public bool HasHiddenTerm { get; set; }

        /// <summary>Termos presentes em cada título ou alias, um bit por termo.</summary>
        public uint[] PhraseTerms { get; }

        public TermMatch MatchOf(int entry, int term) => matches[(entry * termCount) + term];

        public double QualityOf(int entry, int term) => qualities[(entry * termCount) + term];

        public void Record(int entry, int term, TermMatch match, double quality)
        {
            var slot = (entry * termCount) + term;
            if (match < matches[slot] || (match == matches[slot] && quality > qualities[slot]))
            {
                (matches[slot], qualities[slot]) = (match, quality);
            }
        }

        public bool AnyMatch(int term)
        {
            for (var slot = term; slot < matches.Length; slot += termCount)
            {
                if (matches[slot] != TermMatch.None)
                {
                    return true;
                }
            }

            return false;
        }
    }

    // ---------------------------------------------------------------- filtros e preferência

    private sealed class Context
    {
        private readonly VariantSelector selector;
        private readonly HashSet<string> favorites;
        private readonly Dictionary<string, int> recent = new(StringComparer.Ordinal);

        public Context(SearchRequest request, SearchFilters filters)
        {
            Request = request;
            Filters = filters;
            selector = new VariantSelector(filters, request.Preference);
            favorites = new(request.Favorites, StringComparer.Ordinal);
            for (var i = 0; i < request.Recent.Count; i++)
            {
                recent.TryAdd(request.Recent[i], i);
            }
        }

        public SearchRequest Request { get; }

        public SearchFilters Filters { get; }

        /// <summary>Zero quando a receita ou todas as suas variantes estão fora dos filtros.</summary>
        public uint AllowedVariants(Recipe recipe) =>
            (Filters.Categories.Count > 0 && !Filters.Categories.Contains(recipe.Category, StringComparer.OrdinalIgnoreCase))
            || (Filters.Effects.Count > 0 && !Filters.Effects.Contains(recipe.Effect))
            || (Filters.FavoritesOnly && !favorites.Contains(recipe.Id))
            || (Filters.PersonalOnly && !recipe.IsPersonal)
                ? 0
                : selector.AllowedMask(recipe);

        public VariantChoice? Choose(Recipe recipe, uint among = uint.MaxValue) => AllowedVariants(recipe) == 0 ? null : selector.Choose(recipe, among);

        public int PreferenceRank(SearchHit hit) => selector.PreferenceRank(hit.Variant, hit.Target);

        public List<SearchHit> Sort(List<SearchHit> hits)
        {
            var (keys, sorted) = (hits.ConvertAll(KeyOf).ToArray(), hits.ToArray());
            Array.Sort(keys, sorted);
            return [.. sorted];
        }

        /// <summary>Calculada uma vez por resultado. Uma palavra comum pode trazer milhares deles a cada tecla.</summary>
        private SortKey KeyOf(SearchHit hit) => new(
            hit.Band,
            -Math.Round(hit.Score * 20),
            PreferenceRank(hit),
            favorites.Contains(hit.Recipe.Id) ? 0 : 1,
            recent.GetValueOrDefault(hit.Recipe.Id, int.MaxValue),
            -hit.Score,
            hit.Recipe.Id);
    }

    /// <summary>
    /// Ordem dos resultados, do critério mais forte para o mais fraco. A nota arredondada vem antes porque
    /// diferenças mínimas de cobertura não devem vencer a preferência declarada.
    /// </summary>
    private readonly record struct SortKey(MatchBand Band, double Grade, int Preference, int Favorite, int Recent, double Score, string Id) : IComparable<SortKey>
    {
        public int CompareTo(SortKey other)
        {
            var order = ((int)Band).CompareTo((int)other.Band);
            order = order != 0 ? order : Grade.CompareTo(other.Grade);
            order = order != 0 ? order : Preference.CompareTo(other.Preference);
            order = order != 0 ? order : Favorite.CompareTo(other.Favorite);
            order = order != 0 ? order : Recent.CompareTo(other.Recent);
            order = order != 0 ? order : Score.CompareTo(other.Score);
            return order != 0 ? order : string.CompareOrdinal(Id, other.Id);
        }
    }
}
