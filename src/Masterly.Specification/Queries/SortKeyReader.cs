using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Reads a sort key as SQL evaluates it, to order and seek in memory as the database does, and to tell whether the
/// database can find it null.
/// </summary>
/// <remarks>
/// Every node is null when something it reads something of is null: the owner of a member, the object of a call, the
/// operand of a cast to a value type, and the arguments of a string method or a comparison method. Those values are
/// held in variables (<see cref="SortKeyLink"/>), so each is read once. The nodes SQL gives a value to anyway have a
/// rule of their own, which EF Core 10 and later follow:
/// <list type="bullet">
/// <item><c>??</c>, <c>GetValueOrDefault</c>, <c>HasValue</c>, <c>==</c>, <c>!=</c> and <c>Equals</c> take null as a
/// value, as C# does; a string concatenation reads null as empty, and <c>ToString</c> of a value type gives empty.</item>
/// <item>An ordering comparison and a bool method are false when a value is null. A bool value read through a missing
/// link is null, and <c>!</c>, <c>&amp;&amp;</c>, <c>||</c>, <c>&amp;</c> and <c>|</c> follow three-valued logic.</item>
/// <item>A conditional whose test is not true takes its else branch. As a test, a negated ordering comparison is
/// unknown when a value is null, because EF Core sends it as <c>NOT (a &gt; b)</c>.</item>
/// <item>A sequence that is null has no rows: <c>Count</c> and <c>Sum</c> are 0, <c>Any</c> and <c>Contains</c>
/// false, <c>All</c> true, an <c>...OrDefault</c> element is the default, and <c>Max</c>, <c>Min</c>,
/// <c>Average</c>, <c>First</c>, <c>Last</c>, <c>Single</c> and <c>ElementAt</c> are null. Inside a nested lambda,
/// values are read by the same rules, and an aggregate skips the elements that are null, as SQL does. The
/// <c>Count</c> of a primitive collection is null instead, as <c>json_array_length</c> of NULL is.</item>
/// </list>
/// Whether the database can find a value null follows the nullable annotations of what it reads and what the tests
/// on its way prove present.
/// </remarks>
internal sealed class SortKeyReader : ExpressionVisitor
{
    private static readonly MethodInfo ObjectEquals = typeof(object).GetMethod(nameof(Equals), [typeof(object), typeof(object)])!;

    private static readonly string[] NoValueOverNoRows = [nameof(Enumerable.Max), nameof(Enumerable.Min), nameof(Enumerable.Average)];

    private static readonly string[] Elements =
        [nameof(Enumerable.First), nameof(Enumerable.Last), nameof(Enumerable.Single), nameof(Enumerable.ElementAt)];

    // The operators that give no rows for no rows, so that an aggregate over them still proves the rows present.
    private static readonly string[] RowsKept =
    [
        nameof(Enumerable.Where), nameof(Enumerable.Select), nameof(Enumerable.OrderBy), nameof(Enumerable.OrderByDescending),
        nameof(Enumerable.ThenBy), nameof(Enumerable.ThenByDescending), nameof(Enumerable.Skip), nameof(Enumerable.Take),
        nameof(Enumerable.Distinct), nameof(Enumerable.AsEnumerable), nameof(Queryable.AsQueryable)
    ];

    private readonly Dictionary<ParameterExpression, SortKeyValue> _elements = [];
    private readonly Dictionary<ParameterExpression, ParameterExpression> _lifted = [];
    private readonly List<Expression> _present = [];
    private List<SortKeyLink> _links = [];

    private SortKeyReader()
    {
    }

    public static SortKeyValue Read(Expression key) => new SortKeyReader().Of(key);

    internal static bool NullabilityIsSupported =>
        !AppContext.TryGetSwitch("System.Reflection.NullabilityInfoContext.IsSupported", out bool supported) || supported;

    internal static Type Lift(Type type) => CanHoldNull(type) ? type : typeof(Nullable<>).MakeGenericType(type);

    // A node the visitor has no rule for is read with its children, and is null when one of them is missing.
    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node)
    {
        if (node is null)
            return null;

        SortKeyValue value = Of(node);
        _links.AddRange(value.Links);
        return value.Result;
    }

    private SortKeyValue Of(Expression node) =>
        StackGuard.HasSufficientStack() ? ReadNode(node) : StackGuard.RunOnEmptyStack(Of, node);

    private SortKeyValue ReadNode(Expression node) => node switch
    {
        LambdaExpression or UnaryExpression { NodeType: ExpressionType.Quote } => Plain(Raw(node)),
        _ when node.Type.IsByRefLike => Plain(Raw(node)),
        ParameterExpression parameter => _elements.GetValueOrDefault(parameter) ?? Plain(parameter),
        ConstantExpression constant => Value(constant, [], constant, constant.Value is null),
        MemberExpression member => Member(member),
        UnaryExpression { NodeType: ExpressionType.Not } not when not.Operand.Type == typeof(bool) || not.Operand.Type == typeof(bool?) =>
            Negated(not, Of(not.Operand), not.Update),
        UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert => Converted(convert),
        UnaryExpression { NodeType: ExpressionType.ArrayLength } length => Through(length, Of(length.Operand), length.Update, false),
        BinaryExpression binary => Binary(binary),
        ConditionalExpression conditional => Conditional(conditional),
        MethodCallExpression call => Call(call),
        _ => Default(node)
    };

    private SortKeyValue Default(Expression node)
    {
        List<SortKeyLink> outer = _links;
        _links = [];
        Expression result = base.Visit(node);
        SortKeyValue value = Value(node, _links, result, CanHoldNull(node.Type) && node is not NewArrayExpression);
        _links = outer;
        return value;
    }

    private SortKeyValue Plain(Expression node) => Value(node, [], node, false);

    // A node read as C# reads it, as a nested lambda that is not a LINQ operator's is: an element that was made
    // nullable is given back as its own type there.
    private Expression Raw(Expression node) =>
        _lifted.Aggregate(node, (raw, lifted) => ExpressionParameterReplacer.Replace(raw, lifted.Key, Expression.Convert(lifted.Value, lifted.Key.Type)));

    // A bool value that is true, or false, is not null: what it reads is present.
    private SortKeyValue Value(Expression source, IReadOnlyList<SortKeyLink> links, Expression result, bool canBeNull)
    {
        SortKeyValue value = new(source, links, result) { CanBeNull = (canBeNull || links.Any(link => link.CanBeNull)) && !Proven(source) };
        return source.Type == typeof(bool) || source.Type == typeof(bool?) ? value with { WhenTrue = value.Present, WhenFalse = value.Present } : value;
    }

    private bool Proven(Expression node) => _present.Any(present => ExpressionEqualityComparer.AreEqual(present, node, false));

    // Reads a node under what the tests on its way prove present.
    private SortKeyValue Given(IReadOnlyList<Expression> present, Expression node)
    {
        _present.AddRange(present);
        SortKeyValue value = Of(node);
        _present.RemoveRange(_present.Count - present.Count, present.Count);
        return value;
    }

    // Reads something of a value: null when it is.
    private SortKeyValue Through(Expression node, SortKeyValue owner, Func<Expression, Expression> read, bool canBeNull)
    {
        List<SortKeyLink> links = [];
        Expression instance = Take(links, owner, true);
        return Value(node, links, read(instance), canBeNull);
    }

    // The result of a value, with its links added to the links of what reads it, and the value itself among them
    // when it can be null and is read something of.
    private static Expression Take(List<SortKeyLink> links, SortKeyValue value, bool linked)
    {
        links.AddRange(value.Links);
        if (!linked || !CanHoldNull(value.Result.Type) || Captured(value.Result) || value.Result is ParameterExpression && !value.CanBeNull)
            return value.Result;

        SortKeyLink link = new(value.Source, value.Result, value.CanBeNull);
        links.Add(link);
        return link.Variable;
    }

    // A value computed as a type that holds null, for a node whose type does not.
    private SortKeyValue Nullable(Expression node, Expression result, bool canBeNull)
    {
        if (result.Type == node.Type)
            return Value(node, [], result, canBeNull);

        SortKeyLink link = new(node, result, canBeNull && !Proven(node));
        return Value(node, [link], Expression.Property(link.Variable, nameof(Nullable<>.Value)), false);
    }

    private SortKeyValue Member(MemberExpression node)
    {
        if (node.Expression is null || Captured(node.Expression))
            return Plain(node);

        SortKeyValue owner = Of(node.Expression);
        if (node.Member.Name == nameof(Nullable<>.HasValue) && System.Nullable.GetUnderlyingType(node.Expression.Type) is not null)
            return Value(node, [], Present(owner.OrNull()), false) with { WhenTrue = owner.Present };

        // The Count of a collection of rows is 0 when it is missing.
        if (node.Member.Name == nameof(ICollection.Count) && IsRows(node.Expression.Type))
            return Value(node, [], Through(node, owner, node.Update, false).OrElse(Expression.Default(node.Type)), false) with { WhenRows = owner.Present };

        return Through(node, owner, node.Update, CanHoldNull(node.Type) && !DeclaredNotNull(node.Member));
    }

    private SortKeyValue Converted(UnaryExpression node)
    {
        SortKeyValue operand = Of(node.Operand);
        if (CanHoldNull(node.Operand.Type) && !CanHoldNull(node.Type))
            return Through(node, operand, node.Update, false);

        return Value(node, operand.Links, node.Update(operand.Result), operand.CanBeNull && CanHoldNull(node.Type)) with
        {
            WhenTrue = operand.WhenTrue, WhenFalse = operand.WhenFalse, Test = operand.Test, NegatedTest = operand.NegatedTest
        };
    }

    private SortKeyValue Negated(Expression node, SortKeyValue operand, Func<Expression, Expression> negate) =>
        Value(node, operand.Links, negate(operand.Result), operand.CanBeNull) with
        {
            WhenTrue = operand.WhenFalse, WhenFalse = operand.WhenTrue, Test = operand.NegatedTest, NegatedTest = operand.Test
        };

    private SortKeyValue Binary(BinaryExpression node)
    {
        switch (node.NodeType)
        {
            case ExpressionType.Coalesce:
                return Coalesced(node, Of(node.Left), node.Right, node.Conversion);
            case ExpressionType.ArrayIndex:
            {
                List<SortKeyLink> links = [];
                Expression array = Take(links, Of(node.Left), true);
                return Value(node, links, node.Update(array, null, Take(links, Of(node.Right), false)), CanHoldNull(node.Type));
            }
            case ExpressionType.Equal or ExpressionType.NotEqual when node.Type == typeof(bool):
                return Equality(node, node.NodeType == ExpressionType.Equal, Of(node.Left), Of(node.Right));
            case ExpressionType.LessThan or ExpressionType.LessThanOrEqual or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                when node.Type == typeof(bool):
                return Ordering(node);
            case ExpressionType.AndAlso or ExpressionType.OrElse or ExpressionType.And or ExpressionType.Or
                when node.Method is null && (node.Type == typeof(bool) || node.Type == typeof(bool?)):
                return Logic(node);
            case ExpressionType.Add when node.Type == typeof(string):
                return Value(node, [], node.Update(Of(node.Left).OrNull(), null, Of(node.Right).OrNull()), false);
            default:
                return Default(node);
        }
    }

    // a ?? b: b when a is null, whether a link of it is missing or it is.
    private SortKeyValue Coalesced(Expression node, SortKeyValue left, Expression rightNode, LambdaExpression? conversion)
    {
        Expression first = conversion is null
            ? left.OrNull()
            : Through(node, left, value => ExpressionParameterReplacer.Replace(
                conversion.Body, conversion.Parameters[0], value.Type == conversion.Parameters[0].Type ? value : Expression.Convert(value, conversion.Parameters[0].Type)), true).OrNull();
        SortKeyValue right = Of(rightNode);
        bool canBeNull = left.CanBeNull && right.CanBeNull;

        SortKeyValue value = right.Links.Count == 0
            ? Value(node, [], Expression.Coalesce(first, right.Result), canBeNull)
            : Nullable(node, Expression.Coalesce(first, Lifted(right.OrNull())), canBeNull);
        return left.CanBeNull ? value : value with { Test = left.Test, NegatedTest = left.NegatedTest };
    }

    private SortKeyValue Equality(Expression node, bool equal, SortKeyValue left, SortKeyValue right)
    {
        // x == true is x, and x == false is !x, when x is true or false; as a test, EF Core reads them so either way.
        (SortKeyValue tested, bool? literal) = BoolLiteral(right.Source) is bool value ? (left, value) : (right, BoolLiteral(left.Source));
        if (literal is bool constant && !tested.CanBeNull)
            return constant == equal ? tested with { Source = node } : Negated(node, tested, Expression.Not);

        Expression result;
        if (node is BinaryExpression comparison)
        {
            Expression first = left.OrNull();
            Expression second = right.OrNull();
            result = left.Links.Count + right.Links.Count == 0
                ? comparison.Update(left.Result, comparison.Conversion, right.Result)
                : Expression.MakeBinary(comparison.NodeType, Lifted(first, second), Lifted(second, first), false, comparison.Method);
        }
        else
            result = Expression.Call(ObjectEquals, Expression.Convert(left.OrNull(), typeof(object)), Expression.Convert(right.OrNull(), typeof(object)));

        List<Expression> same = [.. right.CanBeNull ? [] : left.Present, .. left.CanBeNull ? [] : right.Present, .. Rows(node, left, right, equal)];
        List<Expression> different = [.. IsNull(right.Source) ? left.Present : [], .. IsNull(left.Source) ? right.Present : [], .. Rows(node, left, right, !equal)];
        return Value(node, [], result, false) with { WhenTrue = equal ? same : different, WhenFalse = equal ? different : same };
    }

    // An ordering comparison is false when a value is null; as a test, its negation is unknown then.
    private SortKeyValue Ordering(BinaryExpression node)
    {
        SortKeyValue left = Of(node.Left);
        SortKeyValue right = Of(node.Right);
        List<SortKeyLink> links = [];
        Expression compared = node.Update(Take(links, left, true), node.Conversion, Take(links, right, true));
        IReadOnlyList<Expression> present = [.. left.Present, .. right.Present];

        return Value(node, [], Value(node, links, compared, false).OrElse(Expression.Constant(false)), false) with
        {
            WhenTrue = [.. present, .. Rows(node, left, right, true)],
            WhenFalse = Rows(node, left, right, false),
            NegatedTest = Value(node, links, Expression.Not(compared), false) with { WhenTrue = present }
        };
    }

    // A count or a sum compared with a constant proves its rows present when it would compare otherwise over no rows.
    private static IReadOnlyList<Expression> Rows(Expression node, SortKeyValue left, SortKeyValue right, bool outcome)
    {
        if (node is not BinaryExpression comparison)
            return [];

        (SortKeyValue aggregate, Expression overNoRows) = left.WhenRows.Count > 0 && comparison.Right is ConstantExpression
            ? (left, comparison.Update(Expression.Default(comparison.Left.Type), comparison.Conversion, comparison.Right))
            : (right, comparison.Update(comparison.Left, comparison.Conversion, Expression.Default(comparison.Right.Type)));
        if (aggregate.WhenRows.Count == 0 || (aggregate == left ? comparison.Right : comparison.Left) is not ConstantExpression)
            return [];

        return Expression.Lambda<Func<bool>>(overNoRows).Compile(true)() == outcome ? [] : aggregate.WhenRows;
    }

    private SortKeyValue Logic(BinaryExpression node)
    {
        bool and = node.NodeType is ExpressionType.AndAlso or ExpressionType.And;
        SortKeyValue left = Of(node.Left);
        SortKeyValue right = Given(and ? left.WhenTrue : left.WhenFalse, node.Right);
        bool canBeNull = left.CanBeNull || right.CanBeNull;

        SortKeyValue value = left.Links.Count + right.Links.Count == 0
            ? Value(node, [], node.Update(left.Result, null, right.Result), canBeNull)
            : Nullable(node, Expression.MakeBinary(node.NodeType, Lifted(left.OrNull()), Lifted(right.OrNull())), canBeNull);
        return value with { WhenTrue = and ? [.. left.WhenTrue, .. right.WhenTrue] : [], WhenFalse = and ? [] : [.. left.WhenFalse, .. right.WhenFalse] };
    }

    private SortKeyValue Conditional(ConditionalExpression node)
    {
        SortKeyValue read = Of(node.Test);
        SortKeyValue test = read.Test ?? read;
        Expression condition = test.OrElse(Expression.Constant(false));
        SortKeyValue ifTrue = Given(test.WhenTrue, node.IfTrue);
        SortKeyValue ifFalse = Given(test.CanBeNull ? [] : test.WhenFalse, node.IfFalse);
        bool canBeNull = ifTrue.CanBeNull || ifFalse.CanBeNull;

        if (ifTrue.Links.Count + ifFalse.Links.Count == 0)
            return Value(node, [], node.Update(condition, ifTrue.Result, ifFalse.Result), canBeNull);

        Type type = Lift(node.Type);
        return Nullable(node, Expression.Condition(condition, Lifted(ifTrue.OrNull()), Lifted(ifFalse.OrNull()), type), canBeNull);
    }

    private SortKeyValue Call(MethodCallExpression node)
    {
        MethodInfo method = node.Method;
        if (IsLinq(node) && node.Arguments.Count > 0 && IsSequence(method.GetParameters()[0].ParameterType) && node.Arguments[0].Type != typeof(string))
            return Linq(node) is { } read && read.Result.Type == node.Type ? read : Plain(Raw(node));

        if (method.Name == nameof(Equals) && node.Type == typeof(bool)
            && (node is { Object: not null, Arguments.Count: 1 } || method.DeclaringType == typeof(object) && node.Arguments.Count == 2))
            return Equality(node, true, Of(node.Object ?? node.Arguments[0]), Of(node.Arguments[^1]));

        if (node.Object is { } nullable && System.Nullable.GetUnderlyingType(nullable.Type) is not null
            && method.Name == nameof(Nullable<>.GetValueOrDefault))
            return Coalesced(node, Of(nullable), node.Arguments.Count == 0 ? Expression.Default(node.Type) : node.Arguments[0], null);

        if (node is { Object.Type.IsValueType: true, Method.Name: nameof(ToString), Arguments.Count: 0 })
            return Value(node, [], Through(node, Of(node.Object), instance => node.Update(instance, []), false).OrElse(Expression.Constant("")), false);

        // A string method, and a comparison, are null in SQL when an argument is; a static method of string takes null
        // as C# does, and so does Contains, for an item that can be null.
        bool linked = method.DeclaringType == typeof(string) || method.Name is nameof(string.Compare) or nameof(string.CompareTo);
        bool takesNull = method.DeclaringType == typeof(string) && method.IsStatic && method.Name != nameof(string.Compare)
            || method.Name == nameof(Enumerable.Contains) && method.DeclaringType != typeof(string);
        List<SortKeyLink> links = [];
        Expression? instance = node.Object is null ? null : Take(links, Of(node.Object), true);
        ParameterInfo[] parameters = method.GetParameters();
        Expression[] arguments = new Expression[node.Arguments.Count];
        for (int i = 0; i < arguments.Length; i++)
        {
            SortKeyValue argument = Of(node.Arguments[i]);
            Type type = parameters[i].ParameterType;
            arguments[i] = takesNull && CanHoldNull(type) ? argument.OrNull() : Take(links, argument, linked && CanHoldNull(type));
        }

        SortKeyValue called = Value(node, links, node.Update(instance, arguments), CanHoldNull(node.Type) && !DeclaredNotNull(method.ReturnParameter));
        if (node.Type != typeof(bool))
            return called;

        // A bool method is false when something it reads is missing; an instance method that is true proves it present.
        return Value(node, [], called.OrElse(Expression.Constant(false)), false) with
        {
            WhenTrue = node.Object is null ? [] : [.. called.Links.Select(link => link.Source)]
        };
    }

    // A LINQ operator over a sequence, or null when the elements it would be given are not of a type it takes.
    private SortKeyValue? Linq(MethodCallExpression node)
    {
        MethodInfo method = node.Method;
        string name = method.Name;
        ParameterInfo[] parameters = method.GetParameters();

        // The Count of a primitive collection, as json_array_length, is NULL when the collection is.
        if (name == nameof(Enumerable.Count) && node.Arguments is [MemberExpression collection] && IsValues(collection.Type))
            return Through(node, Of(collection), values => node.Update(null, [values]), false);

        SortKeyValue? source = Sequence(node.Arguments[0], parameters[0].ParameterType);
        if (source is null)
            return null;

        Type element = ElementType(node.Arguments[0].Type) ?? typeof(object);
        bool lifted = (ElementType(source.Result.Type) ?? typeof(object)) != element;
        bool noValue = NoValueOverNoRows.Contains(name) || Elements.Contains(name);

        // The elements of Max, Min, Average, First and the like are taken as nullable, so that no rows give null.
        if (noValue && !lifted && node.Arguments.Count == 1 && !CanHoldNull(element))
            (source, lifted) = (source with { Result = Selected(source.Result, element, Lift(element), item => Expression.Convert(item, Lift(element))) }, true);

        // DefaultIfEmpty gives the default for no rows, and SQL takes a null element as the default too.
        if (name == nameof(Enumerable.DefaultIfEmpty) && lifted)
            (source, lifted) = (source with { Result = Selected(source.Result, Lift(element), element, item => Expression.Coalesce(item, Expression.Default(element))) }, false);

        MethodInfo definition = method.IsGenericMethod ? method.GetGenericMethodDefinition() : method;
        Type[] defined = [.. definition.GetParameters().Select(parameter => parameter.ParameterType)];
        Dictionary<Type, Type> types = method.IsGenericMethod
            ? definition.GetGenericArguments().Zip(method.GetGenericArguments()).ToDictionary(pair => pair.First, pair => pair.Second)
            : [];
        if (lifted && ElementType(defined[0]) is { IsGenericParameter: true } sourceType)
            types[sourceType] = Lift(element);

        List<SortKeyLink> links = [];
        Expression[] arguments = [source.Result, .. new Expression[node.Arguments.Count - 1]];
        bool selectedCanBeNull = false;
        for (int i = 1; i < arguments.Length; i++)
        {
            Expression argument = node.Arguments[i];
            if (argument is UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression quoted })
                arguments[i] = Lambda(quoted, defined[i], types, definition, noValue, name, source.ElementsCanBeNull, out selectedCanBeNull) is { } lambda ? Expression.Quote(lambda) : null!;
            else if (argument is LambdaExpression selector)
                arguments[i] = Lambda(selector, defined[i], types, definition, noValue, name, source.ElementsCanBeNull, out selectedCanBeNull)!;
            else if (IsSequence(defined[i]) && Sequence(argument, parameters[i].ParameterType) is { } sequence && ElementType(sequence.Result.Type) == ElementType(argument.Type))
                arguments[i] = sequence.Result;
            else if (!IsSequence(defined[i]))
            {
                SortKeyValue value = Of(argument);
                Expression item = CanHoldNull(argument.Type) ? value.OrNull() : Take(links, value, false);
                arguments[i] = types.TryGetValue(defined[i], out Type? type) && type != item.Type ? Expression.Convert(item, type) : item;
            }

            if (arguments[i] is null)
                return null;
        }

        if (Resolve(definition, noValue && Elements.Contains(name) ? name + "OrDefault" : name, types, arguments) is not { } resolved)
            return null;

        Expression call = Expression.Call(resolved, arguments);
        SortKeyValue read;
        if (call.Type == node.Type || IsSequence(node.Type))
            read = Value(node, links, call, CanHoldNull(node.Type) && !IsSequence(node.Type)) with { ElementsCanBeNull = name is nameof(Enumerable.Select) or nameof(Enumerable.SelectMany) ? selectedCanBeNull : source.ElementsCanBeNull };
        else if (noValue)
        {
            // Max, Min and Average are null over no rows, or over elements that are all null, unless the tests prove rows.
            bool canBeNull = !NoValueOverNoRows.Contains(name) || (node.Arguments.Count > 1 ? selectedCanBeNull : source.ElementsCanBeNull)
                || !source.WhenRows.All(Proven);
            read = Nullable(node, Value(node, links, call, true).OrNull(), canBeNull);
        }
        else
            read = Value(node, links, Expression.Coalesce(call, Expression.Default(node.Type)), false);

        if (node.Type == typeof(bool))
            read = Value(node, [], read.OrElse(Expression.Constant(false)), false);

        return name switch
        {
            nameof(Enumerable.Count) or nameof(Enumerable.LongCount) or nameof(Enumerable.Sum) => read with { WhenRows = source.WhenRows },
            nameof(Enumerable.Any) or nameof(Enumerable.Contains) => read with { WhenTrue = source.WhenRows },
            nameof(Enumerable.All) => read with { WhenFalse = source.WhenRows },
            _ when RowsKept.Contains(name) => read with { WhenRows = source.WhenRows },
            _ => read
        };
    }

    // A sequence a LINQ operator reads: no rows when it is null.
    private SortKeyValue? Sequence(Expression node, Type parameter)
    {
        if ((node is MethodCallExpression call && IsLinq(call) ? Linq(call) : Of(node)) is not { } value)
            return null;

        // A sequence an operator gives is not null, and neither is a captured one or an array that the key builds.
        if (!CanHoldNull(node.Type) || Captured(node) || node is NewArrayExpression || node is MethodCallExpression && value.Links.Count == 0 && !value.CanBeNull)
            return value.WhenRows.Count > 0 ? value : value with { WhenRows = value.Present };

        Array none = Array.CreateInstance(ElementType(parameter) ?? typeof(object), 0);
        object empty = parameter.IsInstanceOfType(none) ? none : none.AsQueryable();
        Expression rows = Expression.Coalesce(Expression.Convert(value.OrNull(), parameter), Expression.Constant(empty, parameter));
        return Value(node, [], rows, false) with { WhenRows = value.Present };
    }

    // The parameters of a lambda mean nothing outside it, where an operator that is left as C# reads it still declares them.
    private LambdaExpression? Lambda(LambdaExpression node, Type defined, Dictionary<Type, Type> types, MethodInfo definition, bool lift,
        string name, bool elementsCanBeNull, out bool resultCanBeNull)
    {
        LambdaExpression? read = ReadLambda(node, defined, types, definition, lift, name, elementsCanBeNull, out resultCanBeNull);
        foreach (ParameterExpression parameter in node.Parameters)
        {
            _lifted.Remove(parameter);
            _elements.Remove(parameter);
        }

        return read;
    }

    // The lambda of a LINQ operator, read for its elements: an element that is nullable is so in the lambda, and a
    // result that can be null is made nullable where the operator takes one (an aggregate then skips it, as SQL does).
    private LambdaExpression? ReadLambda(LambdaExpression node, Type defined, Dictionary<Type, Type> types, MethodInfo definition, bool lift,
        string name, bool elementsCanBeNull, out bool resultCanBeNull)
    {
        Type[] signature = (defined.IsSubclassOf(typeof(LambdaExpression)) ? defined.GetGenericArguments()[0] : defined).GetGenericArguments();
        List<ParameterExpression> parameters = [];
        foreach ((ParameterExpression parameter, Type type) in node.Parameters.Zip(signature))
        {
            if (types.TryGetValue(type, out Type? actual) && actual != parameter.Type)
            {
                ParameterExpression nullable = Expression.Parameter(actual, parameter.Name);
                _lifted[parameter] = nullable;
                _elements[parameter] = Nullable(parameter, nullable, true);
                parameters.Add(nullable);
                continue;
            }

            if (elementsCanBeNull && type == signature[0] && !parameter.Type.IsValueType)
                _elements[parameter] = Value(parameter, [], parameter, true);
            parameters.Add(parameter);
        }

        Type result = signature[^1];
        if (IsSequence(result))
        {
            SortKeyValue? sequence = Sequence(node.Body, node.ReturnType);
            resultCanBeNull = false;
            return sequence is not null && ElementType(sequence.Result.Type) == ElementType(node.ReturnType) ? Expression.Lambda(sequence.Result, parameters) : null;
        }

        SortKeyValue body = Of(node.Body);
        resultCanBeNull = body.CanBeNull;
        Expression read;
        if (node.ReturnType == typeof(bool) && result == typeof(bool))
            read = body.OrElse(Expression.Constant(name == nameof(Enumerable.All)));
        else if (body.Links.Count == 0 && !lift || CanHoldNull(node.ReturnType))
            read = body.Links.Count == 0 ? body.Result : body.OrNull();
        else if (!result.IsGenericParameter || Liftable(definition, result))
        {
            read = body.OrNull();
            if (result.IsGenericParameter)
                types[result] = read.Type;
        }
        else
            read = null!;

        return read is null ? null : Expression.Lambda(read, parameters);
    }

    // A generic argument can be made nullable when the operator returns it, or a sequence of it, or does not return it.
    private static bool Liftable(MethodInfo definition, Type argument)
    {
        Type returned = definition.ReturnType;
        return returned == argument || !Mentions(returned, argument)
            || returned.IsGenericType && returned.GetGenericArguments() is [Type only] && only == argument && IsSequence(returned);

        static bool Mentions(Type type, Type argument) => type == argument || type.IsGenericType && type.GetGenericArguments().Any(inner => Mentions(inner, argument));
    }

    // The overload of an operator that takes the arguments as they are now.
    private static MethodInfo? Resolve(MethodInfo definition, string name, Dictionary<Type, Type> types, Expression[] arguments)
    {
        Type[] typeArguments = [.. definition.GetGenericArguments().Select(type => types[type])];
        foreach (MethodInfo candidate in definition.DeclaringType!.GetMethods())
        {
            if (candidate.Name != name || candidate.GetParameters().Length != arguments.Length || candidate.GetGenericArguments().Length != typeArguments.Length)
                continue;

            MethodInfo closed = typeArguments.Length == 0 ? candidate : candidate.MakeGenericMethod(typeArguments);

            if (closed.GetParameters().Zip(arguments).All(pair => pair.First.ParameterType.IsAssignableFrom(pair.Second.Type)))
                return closed;
        }

        return null;
    }

    // Applies a selector to the elements of a sequence, as Select of Enumerable or Queryable.
    private static Expression Selected(Expression sequence, Type from, Type to, Func<ParameterExpression, Expression> select)
    {
        ParameterExpression item = Expression.Parameter(from, "item");
        LambdaExpression selector = Expression.Lambda(select(item), item);
        bool queryable = typeof(IQueryable<>).MakeGenericType(from).IsAssignableFrom(sequence.Type);
        return Expression.Call(queryable ? typeof(Queryable) : typeof(Enumerable), nameof(Enumerable.Select), [from, to],
            sequence, queryable ? Expression.Quote(selector) : selector);
    }

    private static Expression Present(Expression value) => value.Type.IsValueType
        ? Expression.Property(value, nameof(Nullable<>.HasValue))
        : Expression.ReferenceNotEqual(value, Expression.Constant(null, value.Type));

    private static Expression Lifted(Expression value) => value.Type == Lift(value.Type) ? value : Expression.Convert(value, Lift(value.Type));

    // A side of a comparison, as the type of both sides when one of them was made nullable.
    private static Expression Lifted(Expression value, Expression other) => other.Type == value.Type ? value : Lifted(value);

    private static bool CanHoldNull(Type type) => !type.IsValueType || System.Nullable.GetUnderlyingType(type) is not null;

    // A value that does not depend on the row: a captured variable, a static member or a constant.
    private static bool Captured(Expression node)
    {
        while (node is MemberExpression member)
            node = member.Expression!;

        return node is null or ConstantExpression;
    }

    private static bool? BoolLiteral(Expression node) => node is ConstantExpression { Value: bool value } ? value : null;

    private static bool IsNull(Expression node) =>
        (node is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : node) is ConstantExpression { Value: null };

    private static bool IsLinq(MethodCallExpression call) =>
        call.Method.DeclaringType == typeof(Enumerable) || call.Method.DeclaringType == typeof(Queryable);

    private static bool IsSequence(Type type) => type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type);

    private static Type? ElementType(Type type) =>
        type == typeof(string) ? null
        : (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>) ? type : type.GetInterfaces()
            .FirstOrDefault(face => face.IsGenericType && face.GetGenericTypeDefinition() == typeof(IEnumerable<>)))?.GetGenericArguments()[0];

    // A collection of rows, rather than of values such as a primitive collection, which SQL reads as no rows when missing.
    private static bool IsRows(Type type) => IsSequence(type) && !IsValues(type);

    private static bool IsValues(Type type) => ElementType(type) is { } element && (element.IsValueType || element == typeof(string));

    private static bool DeclaredNotNull(MemberInfo member) => NullabilityIsSupported && member switch
    {
        PropertyInfo property => new NullabilityInfoContext().Create(property).ReadState == NullabilityState.NotNull,
        FieldInfo field => new NullabilityInfoContext().Create(field).ReadState == NullabilityState.NotNull,
        _ => false
    };

    private static bool DeclaredNotNull(ParameterInfo returned) =>
        NullabilityIsSupported && new NullabilityInfoContext().Create(returned).ReadState == NullabilityState.NotNull;
}
