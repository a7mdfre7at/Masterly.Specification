using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Masterly.Specification;

/// <summary>
/// A serializable description of a filter: either a single condition on a field or a group of rules
/// joined by AND or OR. It is the common model behind the text filter language and the JSON format,
/// and converts to and from specifications.
/// </summary>
/// <remarks>
/// A condition sets <see cref="Field"/>, <see cref="Operator"/> and usually <see cref="Value"/>.
/// A group sets <see cref="Rules"/> and optionally <see cref="Logic"/>.
/// <para>
/// Operators: <c>eq ne gt ge lt le contains startswith endswith in between isnull</c>, their symbolic
/// forms (<c>== != &gt; &gt;= &lt; &lt;=</c>) and negated forms (<c>notin notcontains notbetween isnotnull</c>).
/// </para>
/// </remarks>
public sealed class FilterRule
{
    private static readonly JsonSerializerOptions CompactJson = CreateJsonOptions(false);
    private static readonly JsonSerializerOptions IndentedJson = CreateJsonOptions(true);

    /// <summary>
    /// Gets or sets the member path a condition tests, such as <c>Age</c> or <c>Address.City</c>.
    /// </summary>
    public string? Field { get; set; }

    /// <summary>
    /// Gets or sets the operator of a condition. Defaults to equality when omitted.
    /// </summary>
    public string? Operator { get; set; }

    /// <summary>
    /// Gets or sets the value a condition compares against: a scalar, or a list for <c>in</c> and <c>between</c>.
    /// </summary>
    public object? Value { get; set; }

    /// <summary>
    /// Gets or sets how the rules of a group are joined: <c>and</c> (the default) or <c>or</c>.
    /// </summary>
    public string? Logic { get; set; }

    /// <summary>
    /// Gets or sets the rules of a group.
    /// </summary>
    public List<FilterRule>? Rules { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the rule is negated.
    /// </summary>
    public bool Not { get; set; }

    /// <summary>
    /// Gets a value indicating whether this rule is a group of other rules.
    /// </summary>
    [JsonIgnore]
    [MemberNotNullWhen(true, nameof(Rules))]
    public bool IsGroup => Rules is not null;

    /// <summary>
    /// Creates a condition on a field.
    /// </summary>
    public static FilterRule Condition(string field, string? @operator, object? value = null)
    {
        return new FilterRule { Field = field, Operator = @operator, Value = value };
    }

    /// <summary>
    /// Creates a group whose rules must all hold.
    /// </summary>
    public static FilterRule And(params FilterRule[] rules)
    {
        return new FilterRule { Logic = FilterOperators.And, Rules = rules.ToList() };
    }

    /// <summary>
    /// Creates a group of which at least one rule must hold.
    /// </summary>
    public static FilterRule Or(params FilterRule[] rules)
    {
        return new FilterRule { Logic = FilterOperators.Or, Rules = rules.ToList() };
    }

    /// <summary>
    /// Returns a copy of this rule with its negation flipped.
    /// </summary>
    public FilterRule Negate()
    {
        return new FilterRule
        {
            Field = Field,
            Operator = Operator,
            Value = Value,
            Logic = Logic,
            Rules = Rules,
            Not = !Not
        };
    }

    /// <summary>
    /// Parses a filter written in the text filter language, for example
    /// <c>Age &gt;= 18 and (Country == 'JO' or Tags contains 'vip')</c>.
    /// </summary>
    /// <exception cref="SpecificationParseException">The text is not a valid filter.</exception>
    public static FilterRule Parse(string filter)
    {
        return FilterParser.Parse(filter);
    }

    /// <summary>
    /// Reads a rule from JSON, for example
    /// <c>{"logic":"and","rules":[{"field":"Age","operator":"ge","value":18}]}</c>.
    /// </summary>
    /// <exception cref="SpecificationParseException">The JSON is malformed or empty.</exception>
    public static FilterRule FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new SpecificationParseException("The filter JSON is empty.");

        try
        {
            return JsonSerializer.Deserialize<FilterRule>(json, CompactJson)
                ?? throw new SpecificationParseException("The filter JSON is null.");
        }
        catch (JsonException exception)
        {
            throw new SpecificationParseException("The filter JSON is malformed: " + exception.Message, exception);
        }
    }

    /// <summary>
    /// Writes the rule as JSON.
    /// </summary>
    public string ToJson(bool indented = false)
    {
        return JsonSerializer.Serialize(this, indented ? IndentedJson : CompactJson);
    }

    /// <summary>
    /// Builds a specification for <typeparamref name="T"/> from this rule.
    /// </summary>
    /// <exception cref="SpecificationParseException">
    /// The rule names a field that does not exist or is not allowed, uses an unknown operator, or carries
    /// a value that cannot be converted to the field's type.
    /// </exception>
    public ISpecification<T> ToSpecification<T>(SpecificationParseOptions? options = null)
    {
        return new ExpressionSpecification<T>(FilterCompiler.Compile<T>(this, options ?? SpecificationParseOptions.Default));
    }

    /// <summary>
    /// Writes the rule in the text filter language. The result parses back to an equivalent rule.
    /// </summary>
    public override string ToString()
    {
        return FilterTextWriter.Write(this);
    }

    private static JsonSerializerOptions CreateJsonOptions(bool indented)
    {
        return new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
            WriteIndented = indented,
            MaxDepth = FilterParser.MaxDepth * 2
        };
    }
}
