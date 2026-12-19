using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Emit;

namespace Masterly.Specification;

/// <summary>
/// Finds code that can ask a threshold about the object being scored while its expression is evaluated: a call
/// to an <c>IsSatisfiedBy</c> method, to a method handed a specification or a delegate, to a delegate's
/// <c>Invoke</c>, or to a method or constructor outside the framework (a helper can reach the threshold through
/// a static field), a virtual framework method called on the object (T or a type derived from it can override
/// it), the getter of a property as T implements or overrides it, an initializer storing the object in an object
/// outside the framework, or the invocation of a delegate, in each case handed a value that can be an object of
/// type <typeparamref name="T"/> (also of a type derived from it, or the object cast to one) or a sequence of
/// them. Code handed none, such as a specification asked about the current user or a function handed a boxed
/// column, cannot ask about that object, so it is left as written and still translates.
/// </summary>
internal sealed class SpecificationCallFinder<T> : ExpressionVisitor
{
    // Whether each property looked at has a getter that can run code outside the framework.
    private static readonly ConcurrentDictionary<PropertyInfo, bool> Getters = new();

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static f => (OpCode)f.GetValue(null)!).ToDictionary(static c => c.Value);

    private int _depth;

    internal bool Found { get; private set; }

    // Continues a deep walk on StackGuard's large stack once the stack runs low below its first levels.
    public override Expression? Visit(Expression? node)
    {
        if (_depth >= ExpressionFuncExtender.UnguardedDepth && !StackGuard.HasSufficientStack())
            return StackGuard.RunOnEmptyStack(Visit, node);

        _depth++;
        try
        {
            return base.Visit(node);
        }
        finally
        {
            _depth--;
        }
    }

    // A specification of another entity type asked about a value read from the row (a scorecard of companies asked
    // about the person's company) can ask the threshold back, and is never translated either.
    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        Judge(node.Method, node.Object, node.Arguments);
        return base.VisitMethodCall(node);
    }

    // A constructor, and a collection initializer's Add, are calls too.
    protected override Expression VisitNew(NewExpression node)
    {
        if (node.Constructor is not null)
            Judge(node.Constructor, null, node.Arguments);
        return base.VisitNew(node);
    }

    protected override ElementInit VisitElementInit(ElementInit node)
    {
        Judge(node.AddMethod, null, node.Arguments);
        return base.VisitElementInit(node);
    }

    // An object outside the framework given the object in an initializer can ask about it later.
    protected override MemberAssignment VisitMemberAssignment(MemberAssignment node)
    {
        Found |= !IsFramework(node.Member) && HoldsObject(node.Expression);
        return base.VisitMemberAssignment(node);
    }

    // A call can ask the threshold about the object when it is handed it (as instance or argument) and runs code
    // outside the framework: a method declared there, or a virtual one called on the object, which T or a type
    // derived from T can override. A call that asks (IsSatisfiedBy, a method handed a specification or a delegate,
    // or a delegate's own Invoke) can also when it is handed a value read from the row.
    private void Judge(MethodBase method, Expression? instance, IReadOnlyList<Expression> arguments)
    {
        bool asks = method.Name == nameof(ISpecification<T>.IsSatisfiedBy)
            || instance is not null && typeof(Delegate).IsAssignableFrom(instance.Type)
            || arguments.Any(static a => IsSpecification(a.Type) || typeof(Delegate).IsAssignableFrom(a.Type) && a is not LambdaExpression);
        bool runsCode = !IsFramework(method) || method.IsVirtual && !method.IsFinal && IsObject(instance)
            && (!typeof(T).IsSealed || !IsFramework(Dispatched((MethodInfo)method)));
        Found |= (asks || runsCode) && arguments.Prepend(instance).Any(HoldsObject)
            || asks && arguments.Any(ReadsRow);
    }

    private static bool IsSpecification(Type type)
    {
        return type.GetInterfaces().Prepend(type).Any(static t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ISpecification<>));
    }

    // Whether a value is read from a parameter of the expression: the row, or an element of one of its sequences.
    private static bool ReadsRow(Expression value)
    {
        ParameterReader reader = new();
        reader.Visit(value);
        return reader.Found;
    }

    private sealed class ParameterReader : ExpressionVisitor
    {
        private int _depth;

        internal bool Found { get; private set; }

        public override Expression? Visit(Expression? node)
        {
            if (_depth >= ExpressionFuncExtender.UnguardedDepth && !StackGuard.HasSufficientStack())
                return StackGuard.RunOnEmptyStack(Visit, node);

            _depth++;
            try
            {
                return Found ? node : base.Visit(node);
            }
            finally
            {
                _depth--;
            }
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            Found = true;
            return node;
        }
    }

    // A property getter or an operator of T is code outside the framework handed the object too.
    protected override Expression VisitMember(MemberExpression node)
    {
        Found |= node.Member is PropertyInfo property && HoldsObject(node.Expression) && Getters.GetOrAdd(property, RunsCode);
        return base.VisitMember(node);
    }

    protected override Expression VisitUnary(UnaryExpression node)
    {
        Found |= node.Method is not null && !IsFramework(node.Method) && HoldsObject(node.Operand);
        return base.VisitUnary(node);
    }

    protected override Expression VisitBinary(BinaryExpression node)
    {
        Found |= node.Method is not null && !IsFramework(node.Method) && (HoldsObject(node.Left) || HoldsObject(node.Right));
        return base.VisitBinary(node);
    }

    // Whether a property without a setter has a getter that can run code outside the framework: it calls such a
    // method or a virtual one, makes a delegate of one, or has no body here (an abstract one). A property with a
    // setter may be mapped, and a provider reads its column rather than run its getter; a getter that only reads
    // fields, as an auto-property's does, runs no code. Either is left as written and translates.
    private static bool RunsCode(PropertyInfo property)
    {
        MethodInfo getter = Dispatched(property.GetMethod!);

        // An interface's getter has no body; T's implementation of it, also one T inherits, is the code that runs.
        if (property.DeclaringType!.IsInterface && getter.DeclaringType != property.DeclaringType)
        {
            property = getter.DeclaringType!.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .First(p => p.GetMethod is { } candidate && candidate.HasSameMetadataDefinitionAs(getter));
        }

        if (property.CanWrite || IsFramework(getter))
            return false;

        byte[]? il = getter.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
            return true;

        Type[]? typeArguments = getter.DeclaringType!.IsGenericType ? getter.DeclaringType.GetGenericArguments() : null;
        for (int i = 0; i < il.Length;)
        {
            OpCode code = OpCodesByValue[il[i] == 0xFE ? (short)(0xFE00 | il[i + 1]) : il[i]];
            i += code.Size;

            if (code.OperandType == OperandType.InlineSig)
                return true;

            if (code.OperandType == OperandType.InlineMethod
                && getter.Module.ResolveMethod(BitConverter.ToInt32(il, i), typeArguments, null) is { } target
                && (!IsFramework(target) || target.IsVirtual && !target.IsFinal))
                return true;

            i += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                _ => 4
            };
        }

        return false;
    }

    // The method an object of type T runs for a call bound to this one: T's implementation of an interface method,
    // or T's override of a virtual one, also one T inherits from a base class.
    private static MethodInfo Dispatched(MethodInfo method)
    {
        Type declaring = method.DeclaringType!;
        if (typeof(T).IsInterface || !declaring.IsAssignableFrom(typeof(T)))
            return method;

        if (declaring.IsInterface)
        {
            InterfaceMapping map = typeof(T).GetInterfaceMap(declaring);
            return map.TargetMethods[Array.IndexOf(map.InterfaceMethods, method)];
        }

        if (!method.IsVirtual)
            return method;

        MethodInfo definition = method.GetBaseDefinition();
        return typeof(T).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .First(m => m.GetBaseDefinition().HasSameMetadataDefinitionAs(definition));
    }

    // Whether a value can be an object of type T or a sequence of them. A conversion without a method keeps the
    // object or boxes a value: a reference conversion holds it when its own type can, and either when its operand
    // does, so a column boxed for a parameter typed object holds none.
    private static bool HoldsObject(Expression? value)
    {
        return Holds(value, CanHold);
    }

    // Whether a value can be an object of type T itself, not a sequence of them.
    private static bool IsObject(Expression? value)
    {
        return Holds(value, CanBe);
    }

    private static bool Holds(Expression? value, Func<Type, bool> can)
    {
        while (value is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs, Method: null } conversion)
        {
            if (!conversion.Operand.Type.IsValueType && can(conversion.Type))
                return true;
            value = conversion.Operand;
        }

        return value is not null && can(value.Type);
    }

    // A base, an interface or a type derived from T, or a sequence of one.
    private static bool CanHold(Type type)
    {
        return CanBe(type) || type.GetInterfaces().Prepend(type).Any(static t =>
            t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>) && CanBe(t.GetGenericArguments()[0]));
    }

    private static bool CanBe(Type type)
    {
        return type.IsAssignableFrom(typeof(T)) || typeof(T).IsAssignableFrom(type);
    }

    private static bool IsFramework(MemberInfo method)
    {
        string? name = method.Module.Assembly.GetName().Name;
        return name is "mscorlib" or "netstandard" or "System" || name is not null && (name.StartsWith("System.", StringComparison.Ordinal) || name.StartsWith("Microsoft.", StringComparison.Ordinal));
    }

    protected override Expression VisitInvocation(InvocationExpression node)
    {
        Found |= node.Expression is not LambdaExpression && node.Arguments.Any(static a => HoldsObject(a) || ReadsRow(a));
        return base.VisitInvocation(node);
    }
}
