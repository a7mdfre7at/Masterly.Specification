namespace Masterly.Specification;

/// <summary>
/// A complete, reusable query shape: which items to return, what to search for, what related data
/// to load, in what order, and which page. It applies to any <see cref="IQueryable{T}"/>, so the
/// provider performs the work, and to in-memory sequences.
/// </summary>
/// <remarks>
/// Use it fluently, starting from <see cref="Spec.Query{T}"/>, or derive from it and describe the
/// query in the constructor. Every method that adds something takes an optional <c>condition</c>;
/// when it is false the call does nothing, which keeps optional filters on one line.
/// </remarks>
/// <typeparam name="T">The type of the items being queried.</typeparam>
public class QuerySpecification<T>
{
    private static readonly AnySpecification<T> MatchEverything = new();

    /// <summary>
    /// Creates an empty query specification that matches every item.
    /// </summary>
    public QuerySpecification()
        : this(new QueryState<T>())
    {
    }

    internal QuerySpecification(QueryState<T> state)
    {
        State = state;
    }

    internal QueryState<T> State { get; }

    /// <summary>
    /// Gets this specification, so that a derived class can write <c>Query.Where(...)</c> in its constructor.
    /// </summary>
    protected QuerySpecification<T> Query => this;

    /// <summary>
    /// Gets the filter. When no filter was added, every item matches.
    /// </summary>
    public ISpecification<T> Criteria => State.Criteria ?? MatchEverything;

    /// <summary>
    /// Gets the <c>LIKE</c> searches. Searches in the same group are alternatives; every group must match.
    /// </summary>
    public IReadOnlyList<SearchCriterion<T>> Searches => State.Searches;

    /// <summary>
    /// Gets the sort keys in order of precedence.
    /// </summary>
    public IReadOnlyList<SortDescriptor> Orderings => State.Orderings;

    /// <summary>
    /// Gets the related data to load with each item. Providers that do not load related data ignore it.
    /// </summary>
    public IReadOnlyList<IncludeDescriptor> Includes => State.Includes;

    /// <summary>
    /// Gets the number of items to skip, if set.
    /// </summary>
    public int? SkipCount => State.Skip;

    /// <summary>
    /// Gets the maximum number of items to return, if set.
    /// </summary>
    public int? TakeCount => State.Take;

    /// <summary>
    /// Gets the keyset filter set by <see cref="SeekAfter{TKey}"/>, if any.
    /// </summary>
    public Expression<Func<T, bool>>? SeekPredicate => State.Seek;

    /// <summary>
    /// Gets how a tracking provider should treat the results.
    /// </summary>
    public QueryTracking Tracking => State.Tracking;

    /// <summary>
    /// Gets a value indicating whether included collections should be loaded with separate queries.
    /// </summary>
    public bool IsSplitQuery => State.SplitQuery;

    /// <summary>
    /// Gets a value indicating whether the provider's global query filters are bypassed.
    /// </summary>
    public bool IgnoresQueryFilters => State.IgnoreQueryFilters;

    /// <summary>
    /// Gets a value indicating whether navigations configured to load automatically are left out.
    /// </summary>
    public bool IgnoresAutoIncludes => State.IgnoreAutoIncludes;

    /// <summary>
    /// Gets the tags attached to the query, in the order they were added.
    /// </summary>
    public IReadOnlyList<string> Tags => State.Tags;

    /// <summary>
    /// Gets the key under which the results may be cached, or null when caching was not requested.
    /// </summary>
    public string? CacheKey => State.CacheKey;

    /// <summary>
    /// Gets a value indicating whether the results may be cached.
    /// </summary>
    public bool CacheEnabled => State.CacheKey is not null;

    /// <summary>
    /// Gets how long cached results stay valid, if a duration was given.
    /// </summary>
    public TimeSpan? CacheDuration => State.CacheDuration;

    /// <summary>
    /// Gets a bag of named values for custom builder methods and custom evaluation steps.
    /// </summary>
    public IDictionary<string, object?> Items => State.Items ??= [];

    /// <summary>
    /// Gets the function applied to the results after the query has run, if any.
    /// </summary>
    public Func<IEnumerable<T>, IEnumerable<T>>? PostProcessor => State.PostProcessor;

    /// <summary>
    /// Adds a filter. Several filters are combined with AND.
    /// </summary>
    public virtual QuerySpecification<T> Where(ISpecification<T> specification, bool condition = true)
    {
        ArgumentNullException.ThrowIfNull(specification);

        if (condition)
            State.Criteria = State.Criteria is { } existing ? existing.And(specification) : specification;

        return this;
    }

    /// <summary>
    /// Adds a filter. Several filters are combined with AND.
    /// </summary>
    public virtual QuerySpecification<T> Where(Expression<Func<T, bool>> predicate, bool condition = true)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        return Where((ISpecification<T>)new ExpressionSpecification<T>(predicate), condition);
    }

    /// <summary>
    /// Adds a filter. Several filters are combined with AND.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public virtual QuerySpecification<T> Where(Specification<T> specification, bool condition = true) =>
        Where((ISpecification<T>)specification, condition);

    /// <summary>
    /// Adds a <c>LIKE</c> search. The pattern is used as written, so include the wildcards:
    /// <c>"%smith%"</c> for contains, <c>"smith%"</c> for starts with. Searches that share a
    /// <paramref name="group"/> are alternatives (OR); every group must match (AND).
    /// </summary>
    /// <remarks>
    /// To search for text typed by a user, build the pattern with <see cref="LikePattern.Contains"/>
    /// and its siblings, or call <see cref="SearchFor"/>, so that wildcards in the text are matched literally.
    /// In memory, case is folded for all letters, as SQL Server's case-insensitive collations do. SQLite folds
    /// ASCII letters only and PostgreSQL <c>LIKE</c> is case-sensitive, so results can differ between the
    /// in-memory path and such providers.
    /// </remarks>
    public virtual QuerySpecification<T> Search(
        Expression<Func<T, string?>> selector, string pattern, int group = 1, bool condition = true)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentException.ThrowIfNullOrEmpty(pattern);

        if (condition)
            State.Searches.Add(new SearchCriterion<T>(selector, pattern, group));

        return this;
    }

    /// <summary>
    /// Searches several members for a piece of text: an item matches when any of them contains it.
    /// Wildcards in the text are matched literally. A null or blank term adds nothing, so the value
    /// of an optional search box can be passed straight in.
    /// </summary>
    /// <remarks>
    /// In memory, case is folded for all letters, as SQL Server's case-insensitive collations do. SQLite folds
    /// ASCII letters only and PostgreSQL <c>LIKE</c> is case-sensitive, so results can differ between the
    /// in-memory path and such providers.
    /// </remarks>
    public virtual QuerySpecification<T> SearchFor(string? term, params ReadOnlySpan<Expression<Func<T, string?>>> fields)
    {
        if (fields.IsEmpty)
            throw new ArgumentException("Name at least one member to search.", nameof(fields));

        if (string.IsNullOrWhiteSpace(term))
            return this;

        string pattern = LikePattern.Contains(term.Trim());
        int group = State.NextAutomaticSearchGroup();

        foreach (Expression<Func<T, string?>> field in fields)
            State.Searches.Add(new SearchCriterion<T>(field ?? throw new ArgumentNullException(nameof(fields)), pattern, group));

        return this;
    }

    /// <summary>
    /// Sorts ascending by the given key, replacing any earlier ordering.
    /// </summary>
    public virtual QuerySpecification<T> OrderBy<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) =>
        StartOrdering(keySelector, descending: false, condition);

    /// <summary>
    /// Sorts descending by the given key, replacing any earlier ordering.
    /// </summary>
    public virtual QuerySpecification<T> OrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) =>
        StartOrdering(keySelector, descending: true, condition);

    /// <summary>
    /// Adds an ascending sort key that breaks ties left by the earlier keys.
    /// </summary>
    public virtual QuerySpecification<T> ThenBy<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) =>
        ContinueOrdering(keySelector, descending: false, condition);

    /// <summary>
    /// Adds a descending sort key that breaks ties left by the earlier keys.
    /// </summary>
    public virtual QuerySpecification<T> ThenByDescending<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) =>
        ContinueOrdering(keySelector, descending: true, condition);

    /// <summary>
    /// Sorts by member names given as text, for example <c>"Name desc, Address.City"</c>, replacing
    /// any earlier ordering. Names are matched without regard to case.
    /// </summary>
    /// <param name="ordering">Comma-separated member names, each optionally followed by <c>asc</c> or <c>desc</c>.</param>
    /// <param name="allowedFields">
    /// When given, only these names may be sorted by. Pass them whenever the text comes from a caller
    /// you do not control.
    /// </param>
    /// <exception cref="ArgumentException">The text is malformed, names an unknown member, or names one that is not allowed.</exception>
    public virtual QuerySpecification<T> OrderBy(string ordering, params ReadOnlySpan<string> allowedFields)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ordering);

        List<SortOperation<T>> operations = SortTextParser.Parse<T>(ordering, allowedFields);

        State.ClearSorts();
        State.SortChainSkipped = false;

        foreach (SortOperation<T> operation in operations)
            State.AddSort(operation);

        return this;
    }

    /// <summary>
    /// Skips the given number of items.
    /// </summary>
    public virtual QuerySpecification<T> Skip(int count, bool condition = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (condition)
            State.Skip = count;

        return this;
    }

    /// <summary>
    /// Returns at most the given number of items.
    /// </summary>
    public virtual QuerySpecification<T> Take(int count, bool condition = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (condition)
            State.Take = count;

        return this;
    }

    /// <summary>
    /// Selects one page. Page numbers start at 1.
    /// </summary>
    public virtual QuerySpecification<T> Page(int pageNumber, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        State.Skip = (int)Math.Min((pageNumber - 1L) * pageSize, int.MaxValue);
        State.Take = pageSize;
        State.Seek = null;
        return this;
    }

    /// <summary>
    /// Selects a page given as either an <see cref="OffsetPage"/> or a <see cref="KeysetPage"/>,
    /// so that a caller can choose the style of paging. A keyset page needs the query to be
    /// ordered by exactly one key first.
    /// </summary>
    /// <exception cref="ArgumentException">The request is <c>default</c> and holds neither kind of page.</exception>
    public virtual QuerySpecification<T> Page(PageRequest request)
    {
        if (request is KeysetPage)
        {
            State.Skip = null;
            State.Seek = null;
        }

        return request switch
        {
            OffsetPage offset => Page(offset.Number, offset.Size),
            KeysetPage { After: null } first when State.Sorts is not [{ KeyCanBeNull: true }] => Take(first.Size),
            KeysetPage next => Take(next.Size).SeekAfter(next.After),
            // default(PageRequest) holds neither case.
            _ => throw new ArgumentException("The page request is empty; create it from an OffsetPage or a KeysetPage.", nameof(request))
        };
    }

    /// <summary>
    /// Keyset paging: returns only the items that sort after <paramref name="lastKey"/>, the sort key
    /// of the last item of the previous page. Unlike <see cref="Skip"/>, the provider does not have
    /// to read and discard the earlier pages.
    /// </summary>
    /// <remarks>
    /// The query must be ordered by exactly one key, and that key should be unique, otherwise items
    /// that share the last key are skipped. The filter is not part of the criteria, so a total count
    /// still counts every matching item. It cannot be combined with <see cref="SelectMany"/>: evaluating
    /// such a specification throws <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The query is not ordered by exactly one key.</exception>
    public virtual QuerySpecification<T> SeekAfter<TKey>(TKey lastKey)
    {
        if (State.Sorts is not [SortOperation<T> sort])
        {
            throw new InvalidOperationException(
                "SeekAfter needs exactly one sort key. Call OrderBy or OrderByDescending first, with a key that is unique.");
        }

        State.Seek = sort.After(lastKey);
        return this;
    }

    /// <summary>
    /// Loads a navigation with each item. Continue with <c>ThenInclude</c> to load what hangs off it.
    /// </summary>
    public IncludableQuerySpecification<T, TProperty> Include<TProperty>(
        Expression<Func<T, TProperty>> navigation, bool condition = true)
    {
        ArgumentNullException.ThrowIfNull(navigation);

        // When the condition is false the include is still handed back, detached, so that the
        // ThenInclude calls chained to it have somewhere to go and are dropped with it.
        ExpressionInclude include = new(navigation);
        if (condition)
            State.Includes.Add(include);

        return new IncludableQuerySpecification<T, TProperty>(State, include);
    }

    /// <summary>
    /// Loads a navigation given as a dot-separated path, for example <c>"Orders.Items"</c>.
    /// </summary>
    public virtual QuerySpecification<T> Include(string navigationPath, bool condition = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(navigationPath);

        if (condition)
            State.Includes.Add(new StringInclude(navigationPath));

        return this;
    }

    /// <summary>
    /// Asks a tracking provider not to track the results.
    /// </summary>
    public virtual QuerySpecification<T> AsNoTracking(bool condition = true) => Track(QueryTracking.NoTracking, condition);

    /// <summary>
    /// Asks a tracking provider not to track the results, while still returning one instance per entity.
    /// </summary>
    public virtual QuerySpecification<T> AsNoTrackingWithIdentityResolution(bool condition = true) =>
        Track(QueryTracking.NoTrackingWithIdentityResolution, condition);

    /// <summary>
    /// Asks a tracking provider to track the results, even when its default is not to.
    /// </summary>
    public virtual QuerySpecification<T> AsTracking(bool condition = true) => Track(QueryTracking.Tracking, condition);

    /// <summary>
    /// Asks the provider to load included collections with separate queries instead of one large join.
    /// </summary>
    public virtual QuerySpecification<T> AsSplitQuery(bool condition = true)
    {
        State.SplitQuery |= condition;
        return this;
    }

    /// <summary>
    /// Bypasses the provider's global query filters, such as soft-delete or tenant filters.
    /// </summary>
    public virtual QuerySpecification<T> IgnoreQueryFilters(bool condition = true)
    {
        State.IgnoreQueryFilters |= condition;
        return this;
    }

    /// <summary>
    /// Leaves out the navigations that the model loads automatically.
    /// </summary>
    public virtual QuerySpecification<T> IgnoreAutoIncludes(bool condition = true)
    {
        State.IgnoreAutoIncludes |= condition;
        return this;
    }

    /// <summary>
    /// Attaches a tag that the provider writes into the generated command, which makes the query
    /// easy to find in logs. Several tags are kept in the order they were added.
    /// </summary>
    public virtual QuerySpecification<T> TagWith(string tag, bool condition = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);

        if (condition)
            State.Tags.Add(tag);

        return this;
    }

    /// <summary>
    /// Allows the results to be cached under the given key.
    /// </summary>
    public virtual QuerySpecification<T> WithCacheKey(string cacheKey, bool condition = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheKey);

        if (condition)
            State.CacheKey = cacheKey;

        return this;
    }

    /// <summary>
    /// Allows the results to be cached under a key made of a name and the values that distinguish
    /// this query from others of the same kind, joined with dashes.
    /// </summary>
    public virtual QuerySpecification<T> EnableCache(string name, params ReadOnlySpan<object?> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // string.Join over a span of objects only exists from .NET 9, so the arguments are copied once.
        State.CacheKey = arguments.IsEmpty ? name : $"{name}-{string.Join('-', arguments.ToArray())}";
        return this;
    }

    /// <summary>
    /// States how long cached results stay valid.
    /// </summary>
    public virtual QuerySpecification<T> CacheFor(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);

        State.CacheDuration = duration;
        return this;
    }

    /// <summary>
    /// Registers a function that runs over the results in memory after the query has executed.
    /// </summary>
    public virtual QuerySpecification<T> PostProcess(Func<IEnumerable<T>, IEnumerable<T>> processor)
    {
        ArgumentNullException.ThrowIfNull(processor);

        State.PostProcessor = processor;
        return this;
    }

    /// <summary>
    /// Adds a projection, producing a query specification that returns <typeparamref name="TResult"/>.
    /// The projected specification shares this one's filter, ordering and paging, and the chain can continue from it.
    /// </summary>
    public QuerySpecification<T, TResult> Select<TResult>(Expression<Func<T, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        return new QuerySpecification<T, TResult>(State, selector, manySelector: null);
    }

    /// <summary>
    /// Adds a projection that flattens a collection of each item, producing a query specification
    /// that returns <typeparamref name="TResult"/>. Paging then counts the flattened results.
    /// </summary>
    /// <remarks>
    /// Page with <see cref="Skip"/> and <see cref="Take"/> only: evaluating the result with a keyset
    /// position (<see cref="SeekAfter{TKey}"/> or a <see cref="KeysetPage"/>) throws
    /// <see cref="InvalidOperationException"/>, because the position refers to the items before flattening.
    /// </remarks>
    public QuerySpecification<T, TResult> SelectMany<TResult>(Expression<Func<T, IEnumerable<TResult>>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        return new QuerySpecification<T, TResult>(State, selector: null, selector);
    }

    /// <summary>
    /// Combines this specification's filter, ordering and paging with the projection of another one.
    /// Neither input is changed.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="projection"/> has no projection.</exception>
    public QuerySpecification<T, TResult> WithProjectionOf<TResult>(QuerySpecification<T, TResult> projection)
    {
        ArgumentNullException.ThrowIfNull(projection);
        projection.EnsureProjection();

        return new QuerySpecification<T, TResult>(State.Clone(), projection.Selector, projection.ManySelector)
        {
            ResultPostProcessor = projection.ResultPostProcessor
        };
    }

    /// <summary>
    /// Returns an independent copy: changing either specification afterwards does not affect the other.
    /// </summary>
    public virtual QuerySpecification<T> Clone() => new(State.Clone());

    /// <summary>
    /// Applies the whole query to a provider-backed source.
    /// </summary>
    /// <remarks>
    /// This uses <see cref="QueryEvaluator.Default"/>, which knows the standard LINQ operators only:
    /// includes, tracking and the other provider options are left to the provider's own evaluator,
    /// and searches run through <see cref="LikePattern"/>, which providers cannot translate.
    /// </remarks>
    public IQueryable<T> Apply(IQueryable<T> source) => QueryEvaluator.Default.Evaluate(source, this);

    /// <summary>
    /// Applies the whole query to an in-memory sequence.
    /// </summary>
    public IEnumerable<T> Apply(IEnumerable<T> source) => Evaluate(source);

    /// <summary>
    /// Applies only the filter and the searches, which is what a total count needs.
    /// </summary>
    public IQueryable<T> ApplyCriteria(IQueryable<T> source) =>
        QueryEvaluator.Default.Evaluate(source, this, criteriaOnly: true);

    /// <summary>
    /// Applies the whole query to an in-memory sequence: filter, searches, ordering, paging and
    /// post-processing. Options that only mean something to a provider are ignored.
    /// </summary>
    public IEnumerable<T> Evaluate(IEnumerable<T> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        IEnumerable<T> items = Shape(source);
        return State.PostProcessor is { } processor ? processor(items) : items;
    }

    /// <summary>
    /// Returns whether one item passes the filter and the searches. Ordering and paging do not apply to a single item.
    /// </summary>
    public bool IsSatisfiedBy(T item) => Criteria.IsSatisfiedBy(item) && MatchesSearches(item);

    /// <summary>
    /// Returns the filter and the searches as one specification, for use wherever a plain specification is expected.
    /// </summary>
    public ISpecification<T> ToSpecification() =>
        SearchStep.Instance.BuildPredicate(Searches) is { } search
            ? Criteria.And(new ExpressionSpecification<T>(search))
            : Criteria;

    /// <summary>
    /// Runs the query and a count of all matching items, and returns both as one page.
    /// </summary>
    /// <remarks>
    /// This executes two queries synchronously. With an asynchronous provider, use the provider
    /// package's asynchronous counterpart instead.
    /// </remarks>
    public PagedResult<T> ToPagedResult(IQueryable<T> source)
    {
        int total = ApplyCriteria(source).Count();
        List<T> rows = [.. Apply(source)];
        List<T> items = State.PostProcessor is { } processor ? [.. processor(rows)] : rows;

        return CreatePage(items, total, rows.Count);
    }

    /// <summary>
    /// Evaluates the query over an in-memory sequence and returns one page with the total number of matching items.
    /// </summary>
    public PagedResult<T> ToPagedResult(IEnumerable<T> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        List<T> matching = [.. source.Where(IsSatisfiedBy)];
        List<T> rows = [.. Shape(matching)];
        List<T> items = State.PostProcessor is { } processor ? [.. processor(rows)] : rows;

        return CreatePage(items, matching.Count, rows.Count);
    }

    /// <summary>
    /// Describes the query in words, for logs and diagnostics.
    /// </summary>
    public string Describe()
    {
        List<string> parts = [];

        if (State.Criteria is { } criteria)
            parts.Add($"WHERE {ExpressionFormatter.Format(criteria.ToExpression())}");

        if (State.Searches.Count > 0)
        {
            IEnumerable<string> groups = State.Searches
                .GroupBy(static search => search.Group)
                .Select(static group => $"({string.Join(" OR ", group)})");

            parts.Add($"SEARCH {string.Join(" AND ", groups)}");
        }

        if (State.Includes.Count > 0)
            parts.Add($"INCLUDE {string.Join(", ", State.Includes)}");

        if (State.Orderings.Count > 0)
            parts.Add($"ORDER BY {string.Join(", ", State.Orderings)}");

        // The key is read from a captured value, so it is inlined to show the key rather than the field.
        if (State.Seek is { } seek)
            parts.Add($"AFTER {ExpressionFormatter.Format(CapturedValueInliner.Inline(seek))}");

        if (State.Skip is { } skip)
            parts.Add($"SKIP {skip}");

        if (State.Take is { } take)
            parts.Add($"TAKE {take}");

        return parts.Count == 0 ? "ALL" : string.Join(' ', parts);
    }

    /// <inheritdoc />
    public override string ToString() => Describe();

    /// <summary>
    /// Filters, orders and pages an in-memory sequence, without post-processing.
    /// </summary>
    internal IEnumerable<T> Shape(IEnumerable<T> source, bool paginate = true)
    {
        IEnumerable<T> items = source.Where(IsSatisfiedBy);

        for (int i = 0; i < State.Sorts.Count; i++)
            items = State.Sorts[i].Apply(items, isFirst: i == 0);

        if (State.SeekPredicate is { } seek)
            items = items.Where(seek);

        return paginate ? Paginate(items) : items;
    }

    internal IEnumerable<TItem> Paginate<TItem>(IEnumerable<TItem> items)
    {
        if (State.Skip is { } skip)
            items = items.Skip(skip);

        if (State.Take is { } take)
            items = items.Take(take);

        return items;
    }

    internal PagedResult<TItem> CreatePage<TItem>(IReadOnlyList<TItem> items, int total, int rows)
    {
        int pageSize = State.Take ?? Math.Max(items.Count, 1);
        int pageNumber = pageSize == 0 ? 1 : (State.Skip ?? 0) / pageSize + 1;

        // A keyset page has no offset: one that is not full is the last page. Post-processing
        // can drop items from a full page, so the rows read decide.
        if (State.Seek is not null && rows < pageSize)
            pageNumber = Math.Max(pageNumber, (int)Math.Ceiling(total / (double)pageSize));

        return new PagedResult<TItem>(items, total, pageNumber, pageSize);
    }

    private bool MatchesSearches(T item)
    {
        List<SearchCriterion<T>> searches = State.Searches;
        if (searches.Count == 0)
            return true;

        // Every group must have at least one search that matches. Groups are few, so each is
        // checked the first time one of its searches is met, without building a lookup.
        groups: for (int i = 0; i < searches.Count; i++)
        {
            int current = searches[i].Group;

            for (int earlier = 0; earlier < i; earlier++)
            {
                if (searches[earlier].Group == current)
                    continue groups;
            }

            for (int candidate = i; candidate < searches.Count; candidate++)
            {
                if (searches[candidate].Group == current && searches[candidate].IsMatch(item))
                    continue groups;
            }

            return false;
        }

        return true;
    }

    private QuerySpecification<T> StartOrdering<TKey>(Expression<Func<T, TKey>> keySelector, bool descending, bool condition)
    {
        ArgumentNullException.ThrowIfNull(keySelector);

        // A skipped OrderBy leaves the earlier ordering alone, but the ThenBy calls chained to it
        // are skipped with it.
        State.SortChainSkipped = !condition;

        if (condition)
        {
            State.ClearSorts();
            State.AddSort(new SortOperation<T, TKey>(keySelector, descending));
        }

        return this;
    }

    private QuerySpecification<T> ContinueOrdering<TKey>(Expression<Func<T, TKey>> keySelector, bool descending, bool condition)
    {
        ArgumentNullException.ThrowIfNull(keySelector);

        if (condition && !State.SortChainSkipped)
        {
            State.AddSort(new SortOperation<T, TKey>(keySelector, descending));

            // A keyset position was taken from a single sort key and no longer applies.
            State.Seek = null;
        }

        return this;
    }

    private QuerySpecification<T> Track(QueryTracking tracking, bool condition)
    {
        if (condition)
            State.Tracking = tracking;

        return this;
    }
}

/// <summary>
/// A <see cref="QuerySpecification{T}"/> whose results are projected to <typeparamref name="TResult"/>.
/// </summary>
/// <remarks>
/// Create it with <see cref="QuerySpecification{T}.Select"/> or <see cref="QuerySpecification{T}.SelectMany"/>,
/// or derive from it and call <see cref="Select"/> or <see cref="SelectMany"/> in the constructor.
/// </remarks>
/// <typeparam name="T">The type of the items being queried.</typeparam>
/// <typeparam name="TResult">The type each item is projected to.</typeparam>
public class QuerySpecification<T, TResult> : QuerySpecification<T>
{
    private Func<T, TResult>? _compiledSelector;
    private Func<T, IEnumerable<TResult>>? _compiledManySelector;

    /// <summary>
    /// Creates a projected query specification whose projection is set in the derived constructor.
    /// </summary>
    protected QuerySpecification()
    {
    }

    internal QuerySpecification(
        QueryState<T> state,
        Expression<Func<T, TResult>>? selector,
        Expression<Func<T, IEnumerable<TResult>>>? manySelector)
        : base(state)
    {
        Selector = selector;
        ManySelector = manySelector;
    }

    /// <summary>
    /// Gets the projection applied to each item, when the specification was built with <c>Select</c>.
    /// </summary>
    public Expression<Func<T, TResult>>? Selector
    {
        get;
        private set
        {
            field = value;
            _compiledSelector = null;
        }
    }

    /// <summary>
    /// Gets the flattening projection, when the specification was built with <c>SelectMany</c>.
    /// </summary>
    public Expression<Func<T, IEnumerable<TResult>>>? ManySelector
    {
        get;
        private set
        {
            field = value;
            _compiledManySelector = null;
        }
    }

    /// <summary>
    /// Gets the function applied to the projected results after the query has run, if any.
    /// </summary>
    public Func<IEnumerable<TResult>, IEnumerable<TResult>>? ResultPostProcessor { get; internal set; }

    /// <summary>
    /// Sets the projection applied to each item.
    /// </summary>
    /// <exception cref="InvalidOperationException">A flattening projection was already set.</exception>
    public QuerySpecification<T, TResult> Select(Expression<Func<T, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        if (ManySelector is not null)
            throw new InvalidOperationException("The specification already has a SelectMany projection. Use either Select or SelectMany, not both.");

        Selector = selector;
        return this;
    }

    /// <summary>
    /// Sets a projection that flattens a collection of each item.
    /// </summary>
    /// <exception cref="InvalidOperationException">A projection was already set.</exception>
    public QuerySpecification<T, TResult> SelectMany(Expression<Func<T, IEnumerable<TResult>>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        if (Selector is not null)
            throw new InvalidOperationException("The specification already has a Select projection. Use either Select or SelectMany, not both.");

        ManySelector = selector;
        return this;
    }

    /// <summary>
    /// Registers a function that runs over the projected results in memory after the query has executed.
    /// </summary>
    public QuerySpecification<T, TResult> PostProcessResults(Func<IEnumerable<TResult>, IEnumerable<TResult>> processor)
    {
        ArgumentNullException.ThrowIfNull(processor);

        ResultPostProcessor = processor;
        return this;
    }

    /// <summary>
    /// Applies the filter, ordering, paging and projection to a provider-backed source.
    /// </summary>
    public new IQueryable<TResult> Apply(IQueryable<T> source) => QueryEvaluator.Default.Evaluate(source, this);

    /// <summary>
    /// Applies the filter, ordering, paging and projection to an in-memory sequence.
    /// </summary>
    public new IEnumerable<TResult> Apply(IEnumerable<T> source) => Evaluate(source);

    /// <summary>
    /// Applies the whole query, including the projection and post-processing, to an in-memory sequence.
    /// </summary>
    public new IEnumerable<TResult> Evaluate(IEnumerable<T> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        EnsureProjection();

        IEnumerable<TResult> results = Project(source);
        return ResultPostProcessor is { } processor ? processor(results) : results;
    }

    /// <summary>
    /// Runs the projected query and a count of all matching results, and returns both as one page.
    /// </summary>
    /// <remarks>This executes two queries synchronously.</remarks>
    public new PagedResult<TResult> ToPagedResult(IQueryable<T> source)
    {
        IQueryable<T> matching = ApplyCriteria(source);
        int total = ManySelector is { } many ? matching.SelectMany(many).Count() : matching.Count();
        List<TResult> rows = [.. Apply(source)];
        List<TResult> items = ResultPostProcessor is { } processor ? [.. processor(rows)] : rows;

        return CreatePage(items, total, rows.Count);
    }

    /// <summary>
    /// Returns an independent copy, including the projection.
    /// </summary>
    public override QuerySpecification<T, TResult> Clone() =>
        new(State.Clone(), Selector, ManySelector) { ResultPostProcessor = ResultPostProcessor };

    // The methods below repeat the base class's with a narrower return type, so that a chain which
    // continues after Select or SelectMany keeps producing a projected specification.

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> Where(ISpecification<T> specification, bool condition = true) =>
        Projected(base.Where(specification, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> Where(Expression<Func<T, bool>> predicate, bool condition = true) =>
        Projected(base.Where(predicate, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> Where(Specification<T> specification, bool condition = true) =>
        Projected(base.Where(specification, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> Search(Expression<Func<T, string?>> selector, string pattern, int group = 1, bool condition = true) =>
        Projected(base.Search(selector, pattern, group, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> SearchFor(string? term, params ReadOnlySpan<Expression<Func<T, string?>>> fields) =>
        Projected(base.SearchFor(term, fields));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> OrderBy<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) =>
        Projected(base.OrderBy<TKey>(keySelector, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> OrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) =>
        Projected(base.OrderByDescending<TKey>(keySelector, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> ThenBy<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) =>
        Projected(base.ThenBy<TKey>(keySelector, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> ThenByDescending<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) =>
        Projected(base.ThenByDescending<TKey>(keySelector, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> OrderBy(string ordering, params ReadOnlySpan<string> allowedFields) =>
        Projected(base.OrderBy(ordering, allowedFields));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> Skip(int count, bool condition = true) =>
        Projected(base.Skip(count, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> Take(int count, bool condition = true) =>
        Projected(base.Take(count, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> Page(int pageNumber, int pageSize) =>
        Projected(base.Page(pageNumber, pageSize));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> Page(PageRequest request) =>
        Projected(base.Page(request));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> SeekAfter<TKey>(TKey lastKey) =>
        Projected(base.SeekAfter<TKey>(lastKey));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> Include(string navigationPath, bool condition = true) =>
        Projected(base.Include(navigationPath, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> AsNoTracking(bool condition = true) =>
        Projected(base.AsNoTracking(condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> AsNoTrackingWithIdentityResolution(bool condition = true) =>
        Projected(base.AsNoTrackingWithIdentityResolution(condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> AsTracking(bool condition = true) =>
        Projected(base.AsTracking(condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> AsSplitQuery(bool condition = true) =>
        Projected(base.AsSplitQuery(condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> IgnoreQueryFilters(bool condition = true) =>
        Projected(base.IgnoreQueryFilters(condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> IgnoreAutoIncludes(bool condition = true) =>
        Projected(base.IgnoreAutoIncludes(condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> TagWith(string tag, bool condition = true) =>
        Projected(base.TagWith(tag, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> WithCacheKey(string cacheKey, bool condition = true) =>
        Projected(base.WithCacheKey(cacheKey, condition));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> EnableCache(string name, params ReadOnlySpan<object?> arguments) =>
        Projected(base.EnableCache(name, arguments));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> CacheFor(TimeSpan duration) =>
        Projected(base.CacheFor(duration));

    /// <inheritdoc />
    public override QuerySpecification<T, TResult> PostProcess(Func<IEnumerable<T>, IEnumerable<T>> processor) =>
        Projected(base.PostProcess(processor));

    private QuerySpecification<T, TResult> Projected(QuerySpecification<T> _) => this;

    internal void EnsureProjection()
    {
        if (Selector is null && ManySelector is null)
            throw new InvalidOperationException($"The specification has no projection to {typeof(TResult).Name}. Call Select or SelectMany.");

        // Checked here rather than when the specification is built, because the unprojected view
        // shares the state and can still call SeekAfter after SelectMany.
        if (ManySelector is not null && State.Seek is not null)
        {
            throw new InvalidOperationException(
                "A keyset position (SeekAfter or a KeysetPage) cannot be combined with SelectMany: the position refers to the items before flattening, while paging counts the flattened results. Use Skip and Take, or an OffsetPage, instead.");
        }
    }

    private IEnumerable<TResult> Project(IEnumerable<T> source)
    {
        if (ManySelector is { } many)
        {
            // Flattening comes before paging, so that a page holds that many results rather than
            // the results of that many parents.
            Func<T, IEnumerable<TResult>> flatten = _compiledManySelector ??= many.Compile();
            return Paginate(Shape(source, paginate: false).SelectMany(flatten));
        }

        Func<T, TResult> project = _compiledSelector ??= Selector!.Compile();
        return Shape(source).Select(project);
    }
}
