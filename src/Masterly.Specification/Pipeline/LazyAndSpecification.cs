namespace Masterly.Specification;

internal class LazyAndSpecification<T>(ISpecification<T> first, Func<ISpecification<T>> secondFactory) : Specification<T>
{
    internal ISpecification<T> First => first;

    internal Func<ISpecification<T>> SecondFactory => secondFactory;

    public override bool IsSatisfiedBy(T obj)
    {
        return LazyChain.IsSatisfiedBy(this, obj);
    }

    public override Expression<Func<T, bool>> ToExpression()
    {
        return LazyChain.ToExpression(this);
    }
}
