namespace Masterly.Specification;

/// <summary>
/// Everything a query specification has been told. It is a separate object so that the typed views
/// returned by <c>Include</c> and <c>Select</c> can share one state with the specification they came from.
/// </summary>
internal sealed class QueryState<T>
{
    private readonly List<SortOperation<T>> _sorts = [];
    private readonly List<SortDescriptor> _orderings = [];
    private int _nextAutomaticSearchGroup = -1;
    private Func<T, bool>? _seekPredicate;

    public ISpecification<T>? Criteria { get; set; }

    public List<SearchCriterion<T>> Searches { get; } = [];

    public IReadOnlyList<SortOperation<T>> Sorts => _sorts;

    public IReadOnlyList<SortDescriptor> Orderings => _orderings;

    /// <summary>
    /// True after an <c>OrderBy</c> whose condition was false: the <c>ThenBy</c> calls chained to it are dropped too.
    /// </summary>
    public bool SortChainSkipped { get; set; }

    public List<IncludeDescriptor> Includes { get; } = [];

    public int? Skip { get; set; }

    public int? Take { get; set; }

    /// <summary>
    /// The keyset filter: keeps the items sorted after the last one of the previous page.
    /// </summary>
    public Expression<Func<T, bool>>? Seek
    {
        get;
        set
        {
            field = value;
            _seekPredicate = null;
        }
    }

    public Func<T, bool>? SeekPredicate => Seek is null ? null : _seekPredicate ??= _sorts.Aggregate(Seek, (seek, sort) => sort.InMemory(seek)).Compile();

    public QueryTracking Tracking { get; set; }

    public bool SplitQuery { get; set; }

    public bool IgnoreQueryFilters { get; set; }

    public bool IgnoreAutoIncludes { get; set; }

    public List<string> Tags { get; } = [];

    public string? CacheKey { get; set; }

    public TimeSpan? CacheDuration { get; set; }

    public Dictionary<string, object?>? Items { get; set; }

    public Func<IEnumerable<T>, IEnumerable<T>>? PostProcessor { get; set; }

    public void AddSort(SortOperation<T> operation)
    {
        _sorts.Add(operation);
        _orderings.Add(operation.Descriptor);
    }

    public void ClearSorts()
    {
        _sorts.Clear();
        _orderings.Clear();

        // A keyset position only means something for the ordering it was taken from.
        Seek = null;
    }

    /// <summary>
    /// Returns a group number that no caller-chosen group uses, for searches that manage their own group.
    /// </summary>
    public int NextAutomaticSearchGroup() => _nextAutomaticSearchGroup--;

    public QueryState<T> Clone()
    {
        QueryState<T> copy = new()
        {
            Criteria = Criteria,
            SortChainSkipped = SortChainSkipped,
            Skip = Skip,
            Take = Take,
            Tracking = Tracking,
            SplitQuery = SplitQuery,
            IgnoreQueryFilters = IgnoreQueryFilters,
            IgnoreAutoIncludes = IgnoreAutoIncludes,
            CacheKey = CacheKey,
            CacheDuration = CacheDuration,
            Items = Items is null ? null : new Dictionary<string, object?>(Items),
            PostProcessor = PostProcessor,
            _nextAutomaticSearchGroup = _nextAutomaticSearchGroup
        };

        copy.Searches.AddRange(Searches);
        copy.Tags.AddRange(Tags);

        foreach (SortOperation<T> sort in _sorts)
            copy.AddSort(sort);

        // Assigned after the sorts, because adding them does not reset it but clearing would.
        copy.Seek = Seek;

        foreach (IncludeDescriptor include in Includes)
        {
            copy.Includes.Add(include switch
            {
                ExpressionInclude expression => expression.Copy(),
                StringInclude path => path
            });
        }

        return copy;
    }
}
