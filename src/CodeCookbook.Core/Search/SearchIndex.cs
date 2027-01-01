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

    /// <summary>Abaixo disso um resultado parcial atrapalha mais do que ajuda.</summary>
    private const double MinPartialScore = 0.25;

    private static readonly string[] SuggestedIds = ["table.read", "quality.duplicates", "spark.version"];

    private static readonly CompareInfo Alphabetical = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;

    private readonly Entry[] entries;
    private readonly Dictionary<string, int> entryById;
    private readonly PhraseInfo[] phrases;
    private readonly Dictionary<string, List<int>> exactPhrases;
    private readonly string[] vocabulary;
    private readonly Posting[][] postings;
    private readonly Dictionary<string, List<int>> tokensByStem;

    private enum Field : byte
    {
        Phrase,
        Details,
        Code,
    }

    private enum TermMatch : byte
    {
        Title,
        TitleSynonym,
        TitlePrefix,
        Details,
        Code,
        Typo,
        None,
    }

    /// <summary>Posição de um token. <c>Index</c> é o título ou alias, ou a variante quando é código.</summary>
    private readonly record struct Posting(int Entry, Field Field, int Index);

    private sealed record Entry(Recipe Recipe, int Position, string FoldedDetails, string[] FoldedCode);

    private sealed record PhraseInfo(int Entry, string Text, string Folded, int TokenCount, bool IsTitle);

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
            foreach (var (text, isTitle) in recipe.Aliases.Select(a => (a, false)).Prepend((recipe.Title, true)))
            {
                var folded = SearchText.Fold(text);
                var count = SearchText.Segments(text).Count(t => !SearchText.IsConnective(t.Text));
                AddText(text, new(id, Field.Phrase, phrases.Count));
                phrases.Add(new(id, text, folded, Math.Max(count, 1), isTitle));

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

            var details = string.Join('\n', recipe.Tags
                .Append(recipe.Category)
                .Append(recipe.Summary)
                .Concat(recipe.Parameters.Select(p => p.Label)));
            AddText(details, new(id, Field.Details, 0));

            var code = new string[recipe.Variants.Count];
            for (var v = 0; v < recipe.Variants.Count; v++)
            {
                code[v] = CodeText(recipe.Variants[v]);
                AddText(code[v], new(id, Field.Code, v));
            }

            entries.Add(new(recipe, id, SearchText.Fold(details), [.. code.Select(SearchText.Fold)]));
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

        var query = QueryParser.Parse(request.Text);
        var response = Run(query, request);
        if (response.Hits.Count == 0 && response.Conflict is null && QueryParser.PendingFilterWord(query) is { } pending)
        {
            var shorter = query with { Text = query.Text[..^pending.Length].TrimEnd() };
            var retry = Run(shorter, request with { BrowseAll = true });
            return retry with { Query = query, PendingFilter = pending };
        }

        return response;
    }

    /// <summary>Quantas tarefas cada opção de uma categoria traria, mantendo as demais restrições.</summary>
    public int CountWith(SearchRequest request, SearchFilters filters) =>
        Search(request with { Filters = filters, BrowseAll = true }).Hits.Count;

    /// <summary>Diferencia ausência no catálogo de restrição de filtro e sugere destinos que resolvem.</summary>
    public EmptyExplanation ExplainEmpty(SearchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var query = QueryParser.Parse(request.Text);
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

        var context = new Context(request, filters, AllowedTargets(filters));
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

    /// <summary>Destinos aceitos. Nulo quando não há restrição, caso em que receitas sem destino também valem.</summary>
    private static HashSet<Target>? AllowedTargets(SearchFilters filters)
    {
        if (filters.Platforms.Count + filters.Targets.Count == 0)
        {
            return null;
        }

        return [.. Vocabulary.Targets
            .Where(t => filters.Platforms.Count == 0 || filters.Platforms.Contains(t.Platform))
            .Where(t => filters.Targets.Count == 0 || filters.Targets.Contains(t.Target))
            .Select(t => t.Target)];
    }

    private static FilterConflict? FindConflict(SearchFilters filters)
    {
        var allowed = AllowedTargets(filters);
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
                .OrderBy(h => context.PreferenceRank(h.Variant, h.Target))
                .ThenBy(h => h.Recipe.Title, Comparer<string>.Create((a, b) => Alphabetical.Compare(a, b, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)))
                .ThenBy(h => h.Recipe.Id, StringComparer.Ordinal));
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
        var highlights = new Dictionary<string, int>(StringComparer.Ordinal);
        var board = new Scoreboard(entries.Length, phrases.Length, terms.Count);
        for (var t = 0; t < terms.Count; t++)
        {
            foreach (var candidate in FindCandidates(terms[t]))
            {
                Accumulate(board, t, candidate, allowed);
                var token = vocabulary[candidate.Token];
                highlights[token] = Math.Max(highlights.GetValueOrDefault(token), candidate.HighlightLength);
            }
        }

        var compact = query.Literals.Count == 0 ? SearchText.Compact(query.Text) : "";
        var exact = exactPhrases.GetValueOrDefault(compact) ?? [];
        var idf = InverseFrequency(board, terms, allowed);
        var results = new List<SearchHit>();
        for (var e = 0; e < entries.Length; e++)
        {
            if (allowed[e] == 0)
            {
                continue;
            }

            var literalBand = MatchLiterals(entries[e], query.Literals, allowed[e]);
            if (literalBand is null)
            {
                continue;
            }

            var (band, score, phrase) = exact.Contains(e)
                ? (MatchBand.Exact, 1.0, BestPhrase(board, e))
                : Score(board, e, terms, idf);
            if (terms.Count == 0)
            {
                (band, score) = (literalBand.Value, 1.0);
            }
            else if (band == MatchBand.None || (band == MatchBand.Partial && score < MinPartialScore))
            {
                continue;
            }
            else if (literalBand > band && band != MatchBand.Partial)
            {
                band = literalBand.Value;
            }

            var choice = context.Choose(entries[e].Recipe)!;
            results.Add(new(entries[e].Recipe, choice.Variant, choice.Target, HitSection.Results, band, score,
                phrase is { IsTitle: false } ? phrase.Text : null));
        }

        // Uma resposta com todos os termos dispensa as que só têm alguns.
        var isApproximate = results.Count > 0 && results.TrueForAll(h => h.Band == MatchBand.Partial);
        if (!isApproximate)
        {
            results.RemoveAll(h => h.Band == MatchBand.Partial);
        }
        else
        {
            var floor = results.Max(h => h.Score) * 0.5;
            results.RemoveAll(h => h.Score < floor);
        }

        results.Sort(context.Compare);
        return response with
        {
            Hits = isApproximate ? [.. results.Select(h => h with { Section = HitSection.Approximate })] : results,
            MatchedTokens = highlights,
            UnmatchedTerms = isApproximate || results.Count == 0
                ? [.. terms.Where((term, t) => !term.IsWeak && !board.AnyMatch(t)).Select(term => term.Text)]
                : [],
        };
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
            for (var i = position >= 0 ? position : ~position; i < vocabulary.Length; i++)
            {
                if (!vocabulary[i].StartsWith(term.Text, StringComparison.Ordinal))
                {
                    break;
                }

                Add(i, TermMatch.TitlePrefix, 0.55 + (0.35 * term.Text.Length / vocabulary[i].Length), term.Text.Length);
            }
        }

        if (found.Count == 0 && term.Text.Length >= MinFuzzyLength)
        {
            for (var i = 0; i < vocabulary.Length; i++)
            {
                if (vocabulary[i].Length >= MinFuzzyLength - 1 && SearchText.IsOneEditApart(term.Text, vocabulary[i]))
                {
                    Add(i, TermMatch.Typo, 0.7, vocabulary[i].Length);
                }
            }

            // Quem ainda está digitando pode ter errado no começo da palavra.
            if (found.Count == 0 && term.IsLast)
            {
                AddMistypedPrefixes(term.Text, Add);
            }
        }

        return found;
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

    private void Accumulate(Scoreboard board, int term, Candidate candidate, uint[] allowed)
    {
        foreach (var posting in postings[candidate.Token])
        {
            if (allowed[posting.Entry] == 0)
            {
                continue;
            }

            switch (posting.Field)
            {
                case Field.Phrase:
                    board.Record(posting.Entry, term, candidate.Match, candidate.Quality);
                    board.PhraseTerms[posting.Index] |= 1u << term;
                    break;
                case Field.Details when candidate.Match != TermMatch.TitlePrefix || vocabulary[candidate.Token].Length > 2:
                    board.Record(posting.Entry, term, Weaker(candidate.Match, TermMatch.Details), candidate.Quality * 0.5);
                    break;

                // O corpo só conta quando a variante que o contém passou pelos filtros.
                case Field.Code when (allowed[posting.Entry] & (1u << posting.Index)) != 0 && candidate.Match != TermMatch.TitleSynonym:
                    board.Record(posting.Entry, term, Weaker(candidate.Match, TermMatch.Code), candidate.Quality * 0.3);
                    break;
            }
        }
    }

    private static TermMatch Weaker(TermMatch a, TermMatch b) => a > b ? a : b;

    /// <summary>Termos raros pesam mais. "tabela" aparece em quase tudo e decide pouco.</summary>
    private static double[] InverseFrequency(Scoreboard board, List<Term> terms, uint[] allowed)
    {
        var population = allowed.Count(a => a != 0);
        var weights = new double[terms.Count];
        for (var t = 0; t < terms.Count; t++)
        {
            weights[t] = Math.Log(1 + ((double)population / Math.Max(1, board.CountMatches(t))));
        }

        return weights;
    }

    private (MatchBand Band, double Score, PhraseInfo? Phrase) Score(Scoreboard board, int entry, List<Term> terms, double[] idf)
    {
        var worst = TermMatch.Title;
        double total = 0, sum = 0, bonus = 0;
        var strong = 0;
        var matched = 0;
        for (var t = 0; t < terms.Count; t++)
        {
            var match = board.MatchOf(entry, t);
            if (terms[t].IsWeak)
            {
                bonus += match == TermMatch.None ? 0 : 0.03;
                continue;
            }

            strong++;
            total += idf[t];
            if (match > worst)
            {
                worst = match;
            }

            if (match != TermMatch.None)
            {
                matched++;
                sum += idf[t] * board.QualityOf(entry, t) * (0.6 + (0.4 * PhraseCoverage(board, entry, t)));
            }
        }

        if (strong == 0 || matched == 0)
        {
            return (MatchBand.None, 0, null);
        }

        var phrase = BestPhrase(board, entry);
        var together = phrase is null ? 0 : BitOperations.PopCount(board.PhraseTerms[PhraseIndex(entry, phrase)]);
        var score = (sum / total) + bonus + (strong > 1 ? 0.1 * Math.Min(together, strong) / strong : 0);
        var band = worst switch
        {
            TermMatch.Title => MatchBand.Title,
            TermMatch.TitleSynonym => MatchBand.Synonym,
            TermMatch.TitlePrefix => MatchBand.Prefix,
            TermMatch.Details => MatchBand.Details,
            TermMatch.Code => MatchBand.Code,
            TermMatch.Typo => MatchBand.Typo,
            _ => MatchBand.Partial,
        };
        return (band, score, phrase);
    }

    /// <summary>Quanto do título ou alias que contém o termo foi coberto pela consulta.</summary>
    private double PhraseCoverage(Scoreboard board, int entry, int term)
    {
        double best = 0;
        foreach (var index in PhrasesOf(entry))
        {
            var mask = board.PhraseTerms[index];
            if ((mask & (1u << term)) != 0)
            {
                best = Math.Max(best, Math.Min(1.0, (double)BitOperations.PopCount(mask) / phrases[index].TokenCount));
            }
        }

        return best;
    }

    private PhraseInfo? BestPhrase(Scoreboard board, int entry)
    {
        PhraseInfo? best = null;
        (int Terms, double Coverage) bestKey = (0, 0);
        foreach (var index in PhrasesOf(entry))
        {
            var terms = BitOperations.PopCount(board.PhraseTerms[index]);
            var key = (terms, (double)terms / phrases[index].TokenCount);
            if (terms > 0 && key.CompareTo(bestKey) > 0)
            {
                (best, bestKey) = (phrases[index], key);
            }
        }

        return best;
    }

    private IEnumerable<int> PhrasesOf(int entry)
    {
        // As frases de uma receita são contíguas: título e depois aliases.
        for (var i = FirstPhrase(entry); i < phrases.Length && phrases[i].Entry == entry; i++)
        {
            yield return i;
        }
    }

    private int PhraseIndex(int entry, PhraseInfo phrase) => PhrasesOf(entry).First(i => ReferenceEquals(phrases[i], phrase));

    private int FirstPhrase(int entry)
    {
        var (low, high) = (0, phrases.Length);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (phrases[middle].Entry < entry)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>Texto entre aspas precisa aparecer exatamente, sem aproximação. Nulo quando não aparece.</summary>
    private MatchBand? MatchLiterals(Entry entry, IReadOnlyList<string> literals, uint allowed)
    {
        var worst = MatchBand.Exact;
        foreach (var literal in literals)
        {
            MatchBand? band =
                PhrasesOf(entry.Position).Any(i => phrases[i].Folded.Contains(literal, StringComparison.Ordinal)) ? MatchBand.Title
                : entry.FoldedDetails.Contains(literal, StringComparison.Ordinal) ? MatchBand.Details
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
        }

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

        public int CountMatches(int term)
        {
            var count = 0;
            for (var slot = term; slot < matches.Length; slot += termCount)
            {
                count += matches[slot] == TermMatch.None ? 0 : 1;
            }

            return count;
        }

        public bool AnyMatch(int term) => CountMatches(term) > 0;
    }

    // ---------------------------------------------------------------- filtros e preferência

    private sealed record Choice(RecipeVariant Variant, Target Target);

    private sealed class Context
    {
        private readonly HashSet<Target>? targets;
        private readonly HashSet<string> favorites;
        private readonly Dictionary<string, int> recent = new(StringComparer.Ordinal);

        public Context(SearchRequest request, SearchFilters filters, HashSet<Target>? targets)
        {
            Request = request;
            Filters = filters;
            this.targets = targets;
            favorites = new(request.Favorites, StringComparer.Ordinal);
            for (var i = 0; i < request.Recent.Count; i++)
            {
                recent.TryAdd(request.Recent[i], i);
            }
        }

        public SearchRequest Request { get; }

        public SearchFilters Filters { get; }

        /// <summary>Um bit por variante que atende a todos os filtros ao mesmo tempo.</summary>
        public uint AllowedVariants(Recipe recipe)
        {
            if ((Filters.Categories.Count > 0 && !Filters.Categories.Contains(recipe.Category, StringComparer.OrdinalIgnoreCase))
                || (Filters.Effects.Count > 0 && !Filters.Effects.Contains(recipe.Effect))
                || (Filters.FavoritesOnly && !favorites.Contains(recipe.Id))
                || (Filters.PersonalOnly && !recipe.IsPersonal))
            {
                return 0;
            }

            uint mask = 0;
            for (var v = 0; v < Math.Min(recipe.Variants.Count, 32); v++)
            {
                if (IsAllowed(recipe.Variants[v]))
                {
                    mask |= 1u << v;
                }
            }

            return mask;
        }

        /// <summary>Variante que será mostrada: plataforma preferida, depois a linguagem mais próxima da preferida.</summary>
        public Choice? Choose(Recipe recipe)
        {
            var allowed = AllowedVariants(recipe);
            Choice? best = null;
            var bestRank = int.MaxValue;
            for (var v = 0; v < Math.Min(recipe.Variants.Count, 32); v++)
            {
                if ((allowed & (1u << v)) == 0)
                {
                    continue;
                }

                var variant = recipe.Variants[v];
                foreach (var target in variant.Targets)
                {
                    if (targets is not null && !targets.Contains(target))
                    {
                        continue;
                    }

                    var rank = (MatchesPlatform(target) ? 0 : 100) + OutputPreference.Distance(Request.Preference.Output, variant.Output);
                    if (rank < bestRank)
                    {
                        (best, bestRank) = (new(variant, target), rank);
                    }
                }
            }

            return best;
        }

        public int PreferenceRank(RecipeVariant variant, Target target) =>
            (MatchesPlatform(target) ? 0 : 2) + (variant.Output == Request.Preference.Output ? 0 : 1);

        public int Compare(SearchHit a, SearchHit b)
        {
            var order = a.Band.CompareTo(b.Band);
            if (order == 0)
            {
                // Diferenças mínimas de cobertura não devem vencer a preferência declarada.
                order = Math.Round(b.Score * 20).CompareTo(Math.Round(a.Score * 20));
            }

            if (order == 0)
            {
                order = PreferenceRank(a.Variant, a.Target).CompareTo(PreferenceRank(b.Variant, b.Target));
            }

            if (order == 0)
            {
                order = favorites.Contains(b.Recipe.Id).CompareTo(favorites.Contains(a.Recipe.Id));
            }

            if (order == 0)
            {
                order = recent.GetValueOrDefault(a.Recipe.Id, int.MaxValue).CompareTo(recent.GetValueOrDefault(b.Recipe.Id, int.MaxValue));
            }

            return order != 0 ? order : string.CompareOrdinal(a.Recipe.Id, b.Recipe.Id);
        }

        private bool IsAllowed(RecipeVariant variant) =>
            (Filters.Outputs.Count == 0 || Filters.Outputs.Contains(variant.Output))
            && (targets is null || variant.Targets.Any(targets.Contains));

        private bool MatchesPlatform(Target target) =>
            Request.Preference.Platform is not { } platform || target.Info().Platform == platform;
    }
}
