namespace Masterly.Specification;

/// <summary>
/// Builds the logical tree of a specification. Library composites are read from the object graph,
/// which preserves names; everything else is decomposed from its expression.
/// </summary>
internal static class SpecificationTreeBuilder
{
    internal static SpecificationNode Build<T>(ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        // Operands of a different kind, a right-nested chain and wrappers are built recursively.
        if (!StackGuard.HasSufficientStack())
            return StackGuard.RunOnEmptyStack(Build, specification);

        SpecificationNode node = BuildCore(specification);

        // A user-defined specification class is a name in its own right.
        if (node.Name is null && !LibrarySpecification.IsDeclaredBy(specification))
            node = Name(node, FriendlyName(specification.GetType()), null, null);

        return node;
    }

    internal static SpecificationNode FromExpression<T>(Expression<Func<T, bool>> expression)
    {
        Expression<Func<T, bool>> inlined = CapturedValueInliner.Inline(expression);
        return Decompose<T>(inlined.Body, inlined.Parameters[0]);
    }

    private static SpecificationNode BuildCore<T>(ISpecification<T> specification)
    {
        // A user-defined subclass that overrides ToExpression() means what that says, whatever it was given to combine.
        bool meansItsOperands = LibrarySpecification.ProvidesExpressionOf(specification);

        return specification switch
        {
            NamedSpecification<T> named => Name(meansItsOperands ? Build(named.Inner) : FromExpression(specification.ToExpression()),
                RepeatsNameOfInner(named) ? null : named.Name, named.Message, named.Code),
            ISpecificationWrapper<T> wrapper when meansItsOperands => Build(wrapper.Inner),
            ISpecificationOperator<T> composite when meansItsOperands => Operator(composite),
            _ => FromExpression(specification.ToExpression())
        };
    }

    // Metadata added to a named subclass with an expression of its own is kept around it, under the same name.
    private static bool RepeatsNameOfInner<T>(NamedSpecification<T> named)
    {
        return named.Inner is NamedSpecification<T> inner && inner.Name == named.Name && !LibrarySpecification.ProvidesExpressionOf(inner);
    }

    private static SpecificationNode Operator<T>(ISpecificationOperator<T> composite)
    {
        IEnumerable<SpecificationNode> children = OperatorExpressionBuilder.Operands(composite).Select(Build);

        return composite.IsAssociative
            ? Junction(composite.Kind, children)
            : new SpecificationNode(composite.Kind, children.ToList(), count: composite.Count);
    }

    // a.And(b).And(c) reads better as one AND with three children than as a left-leaning chain.
    private static SpecificationNode Junction(SpecificationNodeKind kind, IEnumerable<SpecificationNode> children)
    {
        List<SpecificationNode> flattened = [];

        foreach (SpecificationNode child in children)
        {
            if (child.Kind == kind && child is { Name: null, Message: null, Code: null })
                flattened.AddRange(child.Children);
            else
                flattened.Add(child);
        }

        return new SpecificationNode(kind, flattened);
    }

    private static SpecificationNode Name(SpecificationNode node, string? name, string? message, string? code)
    {
        if (name is null && message is null && code is null)
            return node;

        // Naming an already named node keeps both names visible.
        if (node.Name is not null && name is not null)
            return new SpecificationNode(SpecificationNodeKind.Group, [node], name: name, message: message, code: code);

        return node.WithMetadata(name, message, code);
    }

    private static SpecificationNode Decompose<T>(Expression body, ParameterExpression parameter)
    {
        // A junction of a different kind, a negation or a conditional is decomposed recursively.
        if (!StackGuard.HasSufficientStack())
            return StackGuard.RunOnEmptyStack(state => Decompose<T>(state.body, state.parameter), (body, parameter));

        switch (body.NodeType)
        {
            case ExpressionType.AndAlso when ((BinaryExpression)body).Method is null:
                return Junction(SpecificationNodeKind.And, Terms(body).Select(t => Decompose<T>(t, parameter)));

            case ExpressionType.OrElse when ((BinaryExpression)body).Method is null:
                return Junction(SpecificationNodeKind.Or, Terms(body).Select(t => Decompose<T>(t, parameter)));

            // A user-defined operator ! that happens to return bool is a condition, not a negation.
            case ExpressionType.Not when body is UnaryExpression { Method: null } not && not.Operand.Type == typeof(bool):
                return new SpecificationNode(SpecificationNodeKind.Not,
                    [Decompose<T>(((UnaryExpression)body).Operand, parameter)]);

            case ExpressionType.Conditional when body.Type == typeof(bool):
                ConditionalExpression conditional = (ConditionalExpression)body;
                return new SpecificationNode(SpecificationNodeKind.Conditional,
                [
                    Decompose<T>(conditional.Test, parameter),
                    Decompose<T>(conditional.IfTrue, parameter),
                    Decompose<T>(conditional.IfFalse, parameter)
                ]);

            default:
                return new SpecificationNode(
                    SpecificationNodeKind.Condition,
                    null,
                    ExpressionFormatter.Format(body, parameter),
                    Expression.Lambda<Func<T, bool>>(body, parameter));
        }
    }

    private static List<Expression> Terms(Expression junction)
    {
        List<Expression> terms = [];
        ExpressionSimplifier.Flatten(junction, junction.NodeType, terms);
        return terms;
    }

    private static string FriendlyName(Type type)
    {
        string name = type.Name;
        int arity = name.IndexOf('`');
        return arity < 0 ? name : name[..arity];
    }
}
