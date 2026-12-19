namespace Masterly.Specification;

/// <summary>
/// How many memoized evaluations are running on the current thread, across every
/// <see cref="MemoizedSpecification{T}"/> whatever its type argument.
/// </summary>
internal static class MemoizationScope
{
    [ThreadStatic]
    private static int t_depth;

    [ThreadStatic]
    private static int? t_cut;

    /// <summary>Whether the current thread is already computing a memoized result.</summary>
    public static bool IsActive => t_depth > 0;

    /// <summary>How many memoized evaluations are running on the current thread.</summary>
    public static int Depth => t_depth;

    /// <summary>
    /// Records that an evaluation left out a criterion because it asked again an evaluation started at
    /// <paramref name="depth"/>, so a memoized evaluation running since before then depends on its caller.
    /// </summary>
    public static void Cut(int depth)
    {
        if (!(t_cut <= depth))
            t_cut = depth;
    }

    /// <summary>
    /// Runs <paramref name="compute"/> as a memoized evaluation of the current thread.
    /// <paramref name="contextual"/> tells whether the result depends on an evaluation started before it,
    /// in which case it must not be cached.
    /// </summary>
    public static bool Run(Func<bool> compute, out bool contextual)
    {
        int? outer = t_cut;
        t_cut = null;
        t_depth++;
        try
        {
            bool result = compute();
            contextual = t_cut < t_depth;
            return result;
        }
        finally
        {
            t_depth--;
            if (outer < t_cut || t_cut is null)
                t_cut = outer;
        }
    }
}
