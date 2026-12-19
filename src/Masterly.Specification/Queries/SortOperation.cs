using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// One sort key of a query specification, able to apply itself to a query or an in-memory sequence.
/// The key type is erased here so that keys of different types can share one list.
/// </summary>
internal abstract class SortOperation<T>(LambdaExpression keySelector, bool descending)
{
    public SortDescriptor Descriptor { get; } = new(keySelector, descending);

    public bool Descending => Descriptor.Descending;

    public abstract IOrderedQueryable<T> Apply(IQueryable<T> source, bool isFirst);

    public abstract IOrderedEnumerable<T> Apply(IEnumerable<T> source, bool isFirst);

    /// <summary>
    /// Gets a value indicating whether the sort key can be null, so that null is a position to seek after.
    /// </summary>
    public abstract bool KeyCanBeNull { get; }

    /// <summary>
    /// Builds the predicate that keeps only the items sorted after <paramref name="key"/>.
    /// </summary>
    public abstract Expression<Func<T, bool>> After(object? key);

    /// <summary>
    /// Rewrites a predicate built by <see cref="After"/> for evaluation in memory, where a key read through a
    /// missing link is null, as it is in SQL, instead of throwing. Any other predicate is returned as it is.
    /// </summary>
    public abstract Expression<Func<T, bool>> InMemory(Expression<Func<T, bool>> seek);

    /// <summary>
    /// Creates the operation for a key selector whose key type is only known at run time.
    /// </summary>
    public static SortOperation<T> Create(LambdaExpression keySelector, bool descending)
    {
        Type type = typeof(SortOperation<,>).MakeGenericType(typeof(T), keySelector.ReturnType);
        return (SortOperation<T>)Activator.CreateInstance(type, keySelector, descending)!;
    }
}

/// <inheritdoc />
internal sealed class SortOperation<T, TKey>(Expression<Func<T, TKey>> keySelector, bool descending)
    : SortOperation<T>(keySelector, descending)
{
    private static readonly MethodInfo StringCompare =
        typeof(string).GetMethod(nameof(string.Compare), [typeof(string), typeof(string)])!;

    // The key as SQL evaluates it (see SortKeyReader), and, for a value-type key that SQL can find null, such as one
    // read through an optional navigation, the operation that orders and seeks it as the nullable key it is there.
    private readonly (SortKeyValue Key, SortOperation<T>? Lifted) read = Read(keySelector, descending);

    private SortKeyValue Key => read.Key;

    private SortOperation<T>? Lifted => read.Lifted;

    private Func<T, TKey> Compiled => field ??= Expression.Lambda<Func<T, TKey>>(MemoryKey, keySelector.Parameters).Compile();

    // In memory, the key is what SQL gives, null where a link it reads is missing. A key that cannot hold null is read
    // as C# reads it where SQL would give null after all, which is where a declared non-nullable property holds null.
    private Expression MemoryKey => field ??= Key.Links.Count == 0
        ? Key.Result
        : default(TKey) is null ? Key.OrNull() : Expression.Coalesce(Key.OrNull(), keySelector.Body);

    // A key read through properties that are all declared non-nullable holds no null; one nullable
    // link, such as an optional navigation, makes the key null when it is missing. An application can
    // turn NullabilityInfoContext off (NullabilityInfoContextSupport), and the key then counts as nullable.
    public override bool KeyCanBeNull => Lifted is not null || default(TKey) is null
        && !(SortKeyReader.NullabilityIsSupported && IsDeclaredNotNull(keySelector.Body));

    private static (SortKeyValue, SortOperation<T>?) Read(Expression<Func<T, TKey>> keySelector, bool descending)
    {
        SortKeyValue key = SortKeyReader.Read(SpanCallNormalizer.Normalize(keySelector).Body);
        return (key, default(TKey) is not null && key.CanBeNull
            ? Create(Expression.Lambda(Expression.Convert(keySelector.Body, typeof(Nullable<>).MakeGenericType(typeof(TKey))), keySelector.Parameters), descending)
            : null);
    }

    private static bool IsDeclaredNotNull(Expression expression) =>
        expression is MemberExpression { Member: PropertyInfo property, Expression: { } owner }
            && new NullabilityInfoContext().Create(property).ReadState == NullabilityState.NotNull
            && (owner is ParameterExpression || IsDeclaredNotNull(owner));
    public override IOrderedQueryable<T> Apply(IQueryable<T> source, bool isFirst)
    {
        if (Lifted is not null)
            return Lifted.Apply(source, isFirst);

        // Providers disagree on where null sorts (PostgreSQL puts it last ascending), so a key that
        // can be null is ordered by "has a value" first: null comes first ascending and last
        // descending on every provider, as in memory and as After assumes.
        if (KeyCanBeNull)
        {
            Expression hasKey = Expression.NotEqual(keySelector.Body, Expression.Constant(null, typeof(TKey)));
            source = Order(source, Expression.Lambda<Func<T, bool>>(hasKey, keySelector.Parameters), isFirst, Descending);
            isFirst = false;
        }

        return Order(source, keySelector, isFirst, Descending);
    }

    private static IOrderedQueryable<T> Order<TSortKey>(
        IQueryable<T> source, Expression<Func<T, TSortKey>> key, bool isFirst, bool descending) => (isFirst, descending) switch
    {
        (true, false) => source.OrderBy(key),
        (true, true) => source.OrderByDescending(key),
        (false, false) => ((IOrderedQueryable<T>)source).ThenBy(key),
        (false, true) => ((IOrderedQueryable<T>)source).ThenByDescending(key)
    };

    public override IOrderedEnumerable<T> Apply(IEnumerable<T> source, bool isFirst)
    {
        if (Lifted is not null)
            return Lifted.Apply(source, isFirst);

        return (isFirst, Descending) switch
        {
            (true, false) => source.OrderBy(Compiled),
            (true, true) => source.OrderByDescending(Compiled),
            (false, false) => ((IOrderedEnumerable<T>)source).ThenBy(Compiled),
            (false, true) => ((IOrderedEnumerable<T>)source).ThenByDescending(Compiled)
        };
    }

    public override Expression<Func<T, bool>> InMemory(Expression<Func<T, bool>> seek) =>
        Lifted?.InMemory(seek) ?? (Expression<Func<T, bool>>)new Replacer(keySelector.Body, MemoryKey).Visit(seek)!;

    public override Expression<Func<T, bool>> After(object? key)
    {
        if (Lifted is not null)
            return Lifted.After(key);

        // The key is read through a member access rather than embedded as a literal, so that a
        // query provider sends it as a parameter and can reuse the plan for the next page.
        TKey value = ConvertKey(key);
        Expression last = CapturedValue<TKey>.Read(value);
        Expression comparison = Compare(keySelector.Body, last);

        // Null sorts before every other key (Apply orders it so explicitly), but SQL never finds a comparison
        // with null true: after null comes every other key, and descending, null comes after any key.
        if (default(TKey) is null && (value is null) != Descending)
        {
            Expression nullKey = Expression.Constant(null, typeof(TKey));
            comparison = Descending
                ? Expression.OrElse(Expression.Equal(keySelector.Body, nullKey), comparison)
                : Expression.NotEqual(keySelector.Body, nullKey);
        }

        return Expression.Lambda<Func<T, bool>>(comparison, keySelector.Parameters);
    }

    private static TKey ConvertKey(object? key)
    {
        if (key is TKey typed)
            return typed;

        if (key is null && default(TKey) is null)
            return default!;

        try
        {
            Type target = Nullable.GetUnderlyingType(typeof(TKey)) ?? typeof(TKey);
            return (TKey)Convert.ChangeType(key, target, System.Globalization.CultureInfo.InvariantCulture)!;
        }
        catch (Exception exception) when (exception is InvalidCastException or FormatException or OverflowException or ArgumentNullException)
        {
            throw new ArgumentException(
                $"The key to seek after must be a {typeof(TKey).Name}, because that is the type of the sort key.", nameof(key), exception);
        }
    }

    private Expression Compare(Expression current, Expression last)
    {
        Expression zero = Expression.Constant(0);

        // Strings have no ordering operators; providers translate string.Compare instead.
        if (typeof(TKey) == typeof(string))
            return Ordered(Expression.Call(StringCompare, current, last), zero);

        Type underlying = Nullable.GetUnderlyingType(typeof(TKey)) ?? typeof(TKey);
        if (underlying.IsEnum)
        {
            Type numeric = typeof(TKey) == underlying
                ? Enum.GetUnderlyingType(underlying)
                : typeof(Nullable<>).MakeGenericType(Enum.GetUnderlyingType(underlying));

            return Ordered(Expression.Convert(current, numeric), Expression.Convert(last, numeric));
        }

        try
        {
            return Ordered(current, last);
        }
        catch (InvalidOperationException) when (typeof(IComparable<TKey>).IsAssignableFrom(typeof(TKey)))
        {
            // No ordering operator on the key type: fall back to CompareTo, which evaluates in
            // memory and is translated by the providers that support it.
            MethodInfo compareTo = typeof(IComparable<TKey>).GetMethod(nameof(IComparable<TKey>.CompareTo))!;
            return Ordered(Expression.Call(current, compareTo, last), zero);
        }
        catch (InvalidOperationException) when (typeof(TKey) != underlying
            && typeof(IComparable<>).MakeGenericType(underlying).IsAssignableFrom(underlying))
        {
            // The same for a nullable key such as bool?, whose values are compared when both are present: no
            // comparison with null is true, as in SQL.
            MethodInfo compareTo = typeof(IComparable<>).MakeGenericType(underlying).GetMethod(nameof(IComparable<TKey>.CompareTo))!;
            Expression nullKey = Expression.Constant(null, typeof(TKey));
            return Expression.AndAlso(
                Expression.AndAlso(Expression.NotEqual(current, nullKey), Expression.NotEqual(last, nullKey)),
                Ordered(Expression.Call(Expression.Property(current, nameof(Nullable<>.Value)), compareTo, Expression.Property(last, nameof(Nullable<>.Value))), zero));
        }
    }

    private BinaryExpression Ordered(Expression left, Expression right) =>
        Descending ? Expression.LessThan(left, right) : Expression.GreaterThan(left, right);

    // Replaces one node of a predicate, found by reference, with another.
    private sealed class Replacer(Expression from, Expression to) : ExpressionVisitor
    {
        public override Expression? Visit(Expression? node) => ReferenceEquals(node, from) ? to : base.Visit(node);
    }
}
