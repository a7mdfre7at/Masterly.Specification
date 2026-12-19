using System.Runtime.CompilerServices;

namespace Masterly.Specification;

/// <summary>
/// A specification that caches evaluation results by object reference. An object it has not seen yet
/// is judged by the inner specification's <see cref="ISpecification{T}.IsSatisfiedBy"/>, so it follows
/// any change in the inner expression. Concurrent first evaluations of one object wait for a single
/// computation, except an evaluation made while another memoized evaluation is running on the same
/// thread: that one computes on its own rather than wait, so memoized specifications that evaluate each
/// other cannot deadlock. A result that depends on an evaluation enclosing it (a scorecard threshold that
/// left out a criterion asking a threshold being evaluated outside it) is returned but not cached.
/// </summary>
internal class MemoizedSpecification<T> : Specification<T>, ISpecificationWrapper<T> where T : class
{
    private readonly ISpecification<T> _inner;
    private readonly ConditionalWeakTable<T, ResultBox> _cache = new();

    public MemoizedSpecification(ISpecification<T> specification)
    {
        _inner = specification;
    }

    ISpecification<T> ISpecificationWrapper<T>.Inner => _inner;

    public override bool IsSatisfiedBy(T obj)
    {
        // The table cannot hold a null key. A null object is passed on to the inner specification as it
        // came (hence the "!") and its result is not cached.
        if (obj is null)
            return _inner.IsSatisfiedBy(obj!);

        return _cache.GetOrCreateValue(obj).GetOrCompute(() => _inner.IsSatisfiedBy(obj));
    }

    public override Expression<Func<T, bool>> ToExpression()
    {
        return _inner.ToExpression();
    }

    private sealed class ResultBox
    {
        private const int Empty = 0;
        private const int False = 1;
        private const int True = 2;

        // One field holds both "computed" and the value, so a reader can never see the flag without
        // the value. Volatile reads and writes order it against the computation.
        private int _state;
        private readonly object _lock = new();

        public bool GetOrCompute(Func<bool> compute)
        {
            int state = Volatile.Read(ref _state);
            if (state != Empty)
                return state == True;

            // Inside another memoized evaluation this thread already holds that memo's lock. Waiting here
            // for one held by another thread could close a cycle (two memoized specifications that
            // evaluate each other, started on two threads), so compute without waiting and publish the
            // result only if no other thread has published one meanwhile.
            if (MemoizationScope.IsActive)
            {
                bool nested = MemoizationScope.Run(compute, out bool contextual);
                if (!contextual)
                    Interlocked.CompareExchange(ref _state, nested ? True : False, Empty);
                return nested;
            }

            lock (_lock)
            {
                state = Volatile.Read(ref _state);
                if (state != Empty)
                    return state == True;

                // A nested evaluation on another thread may have published a result meanwhile; a published
                // result is never replaced.
                bool value = MemoizationScope.Run(compute, out bool contextual);
                if (contextual)
                    return value;

                state = Interlocked.CompareExchange(ref _state, value ? True : False, Empty);
                return state == Empty ? value : state == True;
            }
        }
    }
}
