namespace Masterly.Specification;

/// <summary>
/// A specification whose expression is rebuilt from its source specifications on every
/// <see cref="ToExpression"/> call, so it keeps following a source whose expression changes over time,
/// such as <c>OnlyWhen(Func&lt;bool&gt;)</c>.
/// </summary>
internal sealed class RebuiltSpecification<T>(Func<Expression<Func<T, bool>>> build) : Specification<T>
{
    public override Expression<Func<T, bool>> ToExpression()
    {
        return SpanCallNormalizer.Normalize(build());
    }
}
