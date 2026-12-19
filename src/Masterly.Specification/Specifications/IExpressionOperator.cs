namespace Masterly.Specification;

/// <summary>
/// An operator whose expression is made from the expressions of its operands alone. <see cref="OperatorExpressionBuilder"/>
/// builds those, and asks the operator only how to combine them.
/// </summary>
internal interface IExpressionOperator<T> : ISpecificationOperator<T>
{
    /// <summary>
    /// Whether the expression of the last operand is built before that of the first. It matters only to an operand whose
    /// <see cref="ISpecification{T}.ToExpression"/> has side effects or throws.
    /// </summary>
    bool BuildsLastOperandFirst => false;

    /// <summary>
    /// Combines the operands' expressions, given in the order of <see cref="ISpecificationOperator{T}.Operands"/>. An
    /// associative operator is given two at a time.
    /// </summary>
    /// <param name="operands">The expressions to combine.</param>
    /// <param name="rebindFirst">Whether to rewrite the parameter of the first of two, because it is the smaller one.</param>
    Expression<Func<T, bool>> Combine(ReadOnlySpan<Expression<Func<T, bool>>> operands, bool rebindFirst);
}
