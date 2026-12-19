using System.Diagnostics.CodeAnalysis;

namespace Masterly.Specification;

/// <summary>
/// Rewrites the span-based calls that C# 14 and later emit for collection methods back into their
/// <see cref="Enumerable"/> form.
/// </summary>
/// <remarks>
/// From C# 14, <c>ids.Contains(x)</c> on an array inside a lambda binds to
/// <c>MemoryExtensions.Contains(ReadOnlySpan&lt;T&gt;, T)</c> over an implicit span conversion.
/// A tree shaped like that cannot be interpreted (a span cannot be boxed) and older query
/// providers do not translate it. The <see cref="Enumerable"/> form means the same, except that a null
/// array or string converts to an empty span where the <see cref="Enumerable"/> methods throw.
/// <see cref="Normalize{T}(Expression{Func{T, bool}})"/> emits the plain call, which is what a query
/// provider is given; <see cref="NormalizeNullSafe{T}"/> also treats a null array or string that is not a
/// literal as empty (<c>Contains</c> is guarded by a null check and <c>SequenceEqual</c> compares a null
/// operand as an empty sequence), which is what in-memory evaluation compiles or interprets.
/// </remarks>
internal sealed class SpanCallNormalizer : ExpressionVisitor
{
    private static readonly SpanCallNormalizer Instance = new(false);
    private static readonly SpanCallNormalizer NullSafeInstance = new(true);

    private readonly bool _nullSafe;

    private SpanCallNormalizer(bool nullSafe)
    {
        _nullSafe = nullSafe;
    }

    /// <summary>
    /// Returns <paramref name="expression"/> with span-based collection calls rewritten, or the same
    /// instance when it contains none.
    /// </summary>
    internal static Expression<Func<T, bool>> Normalize<T>(Expression<Func<T, bool>> expression) =>
        (Expression<Func<T, bool>>)Instance.Visit(expression);

    /// <inheritdoc cref="Normalize{T}(Expression{Func{T, bool}})" />
    internal static LambdaExpression Normalize(LambdaExpression expression) => (LambdaExpression)Instance.Visit(expression);

    /// <summary>
    /// Returns <paramref name="expression"/> with span-based collection calls rewritten and every
    /// <see cref="Enumerable"/> <c>Contains</c> or <c>SequenceEqual</c> over an array or string that may be
    /// null made to treat null as empty, for in-memory evaluation only.
    /// </summary>
    internal static Expression<Func<T, bool>> NormalizeNullSafe<T>(Expression<Func<T, bool>> expression) =>
        (Expression<Func<T, bool>>)NullSafeInstance.Visit(expression);

    // A long chain is walked on StackGuard's large-stack thread once the caller's stack runs low.
    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node) =>
        StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(Visit, node);

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        MethodCallExpression call = ToEnumerable(node) ?? (MethodCallExpression)base.VisitMethodCall(node);
        return _nullSafe && call.Method.DeclaringType == typeof(Enumerable) ? NullSafe(call) : call;
    }

    private MethodCallExpression? ToEnumerable(MethodCallExpression node)
    {
        if (node.Method.DeclaringType == typeof(MemoryExtensions)
            && node.Method.IsGenericMethod
            && node.Method.GetGenericArguments() is [Type element]
            && node.Arguments is [Expression first, Expression second, ..] && node.Arguments.Count <= 3
            && SpanSource(first, element) is { } source)
        {
            // The third argument, when present, is an IEqualityComparer<T> (null meaning the default),
            // which the Enumerable overloads accept as it is. A literal null is dropped, because query
            // providers translate only the overloads without a comparer.
            Expression[] comparer = node.Arguments.Count == 3 && node.Arguments[2] is not ConstantExpression { Value: null }
                ? [Visit(node.Arguments[2])]
                : [];

            switch (node.Method.Name)
            {
                case nameof(MemoryExtensions.Contains) when second.Type == element:
                    return Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [element], [source, Visit(second), .. comparer]);

                case nameof(MemoryExtensions.SequenceEqual) when SpanSource(second, element) is { } other:
                    return Expression.Call(typeof(Enumerable), nameof(Enumerable.SequenceEqual), [element], [source, other, .. comparer]);
            }
        }

        return null;
    }

    private static Expression NullSafe(MethodCallExpression call) => call.Method.Name switch
    {
        nameof(Enumerable.Contains) when MayBeNull(call.Arguments[0]) =>
            Expression.AndAlso(Expression.NotEqual(call.Arguments[0], Expression.Constant(null, call.Arguments[0].Type)), call),
        nameof(Enumerable.SequenceEqual) =>
            call.Update(null, [.. call.Arguments.Take(2).Select(a => OrEmpty(a, call.Method.GetGenericArguments()[0])), .. call.Arguments.Skip(2)]),
        _ => call
    };

    // Returns the array or collection behind an implicit conversion to a span, or null when the
    // argument is a real span that has no enumerable equivalent.
    private Expression? SpanSource(Expression argument, Type element)
    {
        if (argument is MethodCallExpression { Method.Name: "op_Implicit", Arguments: [Expression operand] } conversion
            && IsSpan(conversion.Type)
            && typeof(IEnumerable<>).MakeGenericType(element).IsAssignableFrom(operand.Type))
        {
            return Visit(operand);
        }

        return null;
    }

    // A null array or string converts to an empty span, where the Enumerable methods throw. An array
    // literal and a non-null constant are left as they are, and so is any other sequence, whose
    // Enumerable call is what the lambda was written with.
    private static bool MayBeNull(Expression source) =>
        source is UnaryExpression { NodeType: ExpressionType.Convert } conversion
            ? MayBeNull(conversion.Operand)
            : (source.Type.IsArray || source.Type == typeof(string))
                && source is not (NewArrayExpression or ConstantExpression { Value: not null });

    private static Expression OrEmpty(Expression source, Type element) =>
        MayBeNull(source)
            ? Expression.Coalesce(source, Expression.Constant(Array.CreateInstance(element, 0), typeof(IEnumerable<>).MakeGenericType(element)))
            : source;

    /// <summary>
    /// Returns whether <paramref name="expression"/> still produces a span or another ref struct, which
    /// the expression interpreter cannot hold, so the expression must be compiled to IL instead.
    /// </summary>
    internal static bool ProducesRefStruct(Expression expression)
    {
        RefStructFinder finder = new();
        finder.Visit(expression);
        return finder.Found;
    }

    private static bool IsSpan(Type type) =>
        type.IsGenericType
        && (type.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>) || type.GetGenericTypeDefinition() == typeof(Span<>));

    private sealed class RefStructFinder : ExpressionVisitor
    {
        internal bool Found { get; private set; }

        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node)
        {
            Found |= node is not null && node.Type.IsByRefLike;
            return Found ? node : StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(base.Visit, node);
        }
    }
}
