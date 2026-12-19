using System.Reflection;

namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// Applies the searches of a query specification as SQL <c>LIKE</c>.
/// </summary>
/// <remarks>
/// Every search states its escape character explicitly, so a pattern built with
/// <see cref="LikePattern.Escape"/> means the same on every database.
/// </remarks>
public sealed class LikeSearchStep : SearchStep
{
    private static readonly MethodInfo Like = typeof(DbFunctionsExtensions).GetMethod(
        nameof(DbFunctionsExtensions.Like), [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;

    private static readonly Expression Functions = Expression.Constant(EF.Functions);

    private static readonly Expression Escape = Expression.Constant(LikePattern.EscapeCharacter.ToString());

    private LikeSearchStep()
    {
    }

    /// <summary>
    /// Gets the shared instance.
    /// </summary>
    public static new LikeSearchStep Instance { get; } = new();

    /// <inheritdoc />
    protected override Expression CreateLike(Expression text, Expression pattern) =>
        Expression.Call(Like, Functions, text, pattern, Escape);
}
