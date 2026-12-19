namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// What the repositories were registered with. It is registered as an instance, so that a later call can read it back.
/// </summary>
/// <param name="ContextType">The type of the context.</param>
/// <param name="ContextSource">The service a repository gets its context from: the context itself, or its factory.</param>
/// <param name="Evaluator">The evaluator the repositories use.</param>
internal sealed record RepositoryRegistration(Type ContextType, Type ContextSource, QueryEvaluator Evaluator);
