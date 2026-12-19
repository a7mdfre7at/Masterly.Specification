namespace Masterly.Specification;

/// <summary>
/// Counterfactual explanations: instead of saying why an object fails a specification, say what would
/// have to change for it to pass.
/// </summary>
public static class CounterfactualExtensions
{
    extension<T>(ISpecification<T> specification)
    {
        /// <summary>
        /// Finds the smallest sets of member changes that would make the object satisfy the
        /// specification, such as "Income: 42000 -> 50000" or "HasCoSigner: false -> true".
        /// </summary>
        /// <remarks>
        /// Every alternative is verified against the specification's expression. Values are drawn from
        /// the specification (its constants, the values next to them, the members it compares with
        /// each other, enum values and booleans), so the closest qualifying boundary is found exactly;
        /// <see cref="CounterfactualOptions{T}.Consider{TMember}"/> adds further values.
        /// </remarks>
        public CounterfactualResult HowToSatisfy(T obj, Action<CounterfactualOptions<T>>? configure = null)
        {
            ArgumentNullException.ThrowIfNull(specification);
            ArgumentNullException.ThrowIfNull(obj);

            return new CounterfactualEngine<T>(specification, Configure(configure, 3)).Solve(obj);
        }

        /// <summary>
        /// Finds the smallest sets of member changes that would make the object stop satisfying the
        /// specification: how fragile its current outcome is.
        /// </summary>
        public CounterfactualResult HowToViolate(T obj, Action<CounterfactualOptions<T>>? configure = null)
        {
            ArgumentNullException.ThrowIfNull(specification);
            ArgumentNullException.ThrowIfNull(obj);

            return new CounterfactualEngine<T>(specification.Not(), Configure(configure, 3)).Solve(obj);
        }
    }

    extension<T>(IEnumerable<T> source)
    {
        /// <summary>
        /// Finds the items that fail the specification but would satisfy it after at most
        /// <see cref="CounterfactualOptions{T}.MaxChanges"/> member changes (one by default), together
        /// with those changes. Null items are skipped.
        /// </summary>
        public IEnumerable<NearMiss<T>> NearMisses(ISpecification<T> specification, Action<CounterfactualOptions<T>>? configure = null)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(specification);

            return FindNearMisses(source, new CounterfactualEngine<T>(specification, Configure(configure, 1)));
        }
    }

    extension<T>(Policy<T> policy)
    {
        /// <summary>
        /// Finds the smallest sets of member changes that would make the object meet every rule of
        /// <see cref="RuleSeverity.Error"/> severity.
        /// </summary>
        public CounterfactualResult HowToComply(T obj, Action<CounterfactualOptions<T>>? configure = null)
        {
            ArgumentNullException.ThrowIfNull(policy);

            return policy.ToSpecification().HowToSatisfy(obj, configure);
        }
    }

    private static CounterfactualOptions<T> Configure<T>(Action<CounterfactualOptions<T>>? configure, int maxChanges)
    {
        CounterfactualOptions<T> options = new() { MaxChanges = maxChanges };
        configure?.Invoke(options);
        return options;
    }

    private static IEnumerable<NearMiss<T>> FindNearMisses<T>(IEnumerable<T> source, CounterfactualEngine<T> engine)
    {
        foreach (T item in source)
        {
            if (item is null)
                continue;

            CounterfactualResult result = engine.Solve(item);
            if (!result.IsAlreadyAchieved && result.Alternatives.Count > 0)
                yield return new NearMiss<T>(item, result);
        }
    }
}
