using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace Masterly.Specification;

/// <summary>
/// Recursive-descent parser for the text filter language.
/// </summary>
/// <remarks>
/// <code>
/// filter    := or
/// or        := and ( ("or" | "||") and )*
/// and       := unary ( ("and" | "&amp;&amp;") unary )*
/// unary     := ("not" | "!") unary | primary
/// primary   := "(" filter ")" | "true" | "false" | condition
/// condition := field comparison value
///            | field ["not"] ("contains" | "startswith" | "endswith") value
///            | field ["not"] "in" "(" value ("," value)* ")"
///            | field ["not"] "between" value "and" value
///            | field "is" ["not"] "null"
///            | field
/// </code>
/// </remarks>
internal sealed class FilterParser
{
    /// <summary>
    /// The deepest nesting of parentheses and negations accepted, which bounds recursion on hostile input.
    /// </summary>
    internal const int MaxDepth = 64;

    private readonly List<Token> _tokens;
    private int _position;
    private int _depth;

    private FilterParser(List<Token> tokens)
    {
        _tokens = tokens;
    }

    internal static FilterRule Parse(string filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
            throw new SpecificationParseException("The filter is empty.");

        FilterParser parser = new(Tokenize(filter));
        FilterRule rule = parser.ParseOr();

        if (parser.Current.Kind != TokenKind.End)
            throw new SpecificationParseException($"Unexpected '{parser.Current.Text}'", parser.Current.Position);

        return rule;
    }

    private Token Current => _tokens[_position];

    private FilterRule ParseOr()
    {
        FilterRule first = ParseAnd();
        if (!IsKeyword("or") && !IsSymbol("||"))
            return first;

        List<FilterRule> rules = [first];
        while (IsKeyword("or") || IsSymbol("||"))
        {
            _position++;
            rules.Add(ParseAnd());
        }

        return new FilterRule { Logic = FilterOperators.Or, Rules = rules };
    }

    private FilterRule ParseAnd()
    {
        FilterRule first = ParseUnary();
        if (!IsKeyword("and") && !IsSymbol("&&"))
            return first;

        List<FilterRule> rules = [first];
        while (IsKeyword("and") || IsSymbol("&&"))
        {
            _position++;
            rules.Add(ParseUnary());
        }

        return new FilterRule { Logic = FilterOperators.And, Rules = rules };
    }

    private FilterRule ParseUnary()
    {
        if (!IsKeyword("not") && !IsSymbol("!"))
            return ParsePrimary();

        Enter();
        _position++;
        FilterRule negated = ParseUnary().Negate();
        _depth--;
        return negated;
    }

    private FilterRule ParsePrimary()
    {
        if (IsSymbol("("))
        {
            Enter();
            _position++;
            FilterRule inner = ParseOr();
            Expect(")");
            _depth--;
            return inner;
        }

        if (IsKeyword("true"))
        {
            _position++;
            return FilterRule.And();
        }

        if (IsKeyword("false"))
        {
            _position++;
            return FilterRule.Or();
        }

        return ParseCondition();
    }

    private FilterRule ParseCondition()
    {
        Token field = Current;
        if (field.Kind != TokenKind.Identifier)
            throw new SpecificationParseException($"Expected a field name but found '{Describe(field)}'", field.Position);

        _position++;

        bool negated = false;
        if (IsKeyword("not"))
        {
            negated = true;
            _position++;
        }

        FilterRule rule;

        if (IsKeyword("is") && !negated)
        {
            _position++;
            if (IsKeyword("not"))
            {
                negated = true;
                _position++;
            }

            if (!IsKeyword("null"))
                throw new SpecificationParseException("Expected 'null' after 'is'", Current.Position);

            _position++;
            rule = FilterRule.Condition(field.Text, FilterOperators.IsNull);
        }
        else if (IsKeyword("in"))
        {
            _position++;
            rule = FilterRule.Condition(field.Text, FilterOperators.In, ParseValueList());
        }
        else if (IsKeyword("between"))
        {
            _position++;
            object? low = ParseValue();
            if (!IsKeyword("and"))
                throw new SpecificationParseException("Expected 'and' between the two bounds", Current.Position);

            _position++;
            List<object?> bounds = [low, ParseValue()];
            rule = FilterRule.Condition(field.Text, FilterOperators.Between, bounds);
        }
        else if (IsKeyword(FilterOperators.Contains) || IsKeyword(FilterOperators.StartsWith) || IsKeyword(FilterOperators.EndsWith))
        {
            string name = Current.Text.ToLowerInvariant();
            _position++;
            rule = FilterRule.Condition(field.Text, name, ParseValue());
        }
        else if (negated)
        {
            throw new SpecificationParseException(
                "Expected 'in', 'between', 'contains', 'startswith' or 'endswith' after 'not'", Current.Position);
        }
        else if (TryReadComparison(out string? comparison))
        {
            rule = FilterRule.Condition(field.Text, comparison, ParseValue());
        }
        else
        {
            // A bare field is a boolean test: "IsActive and Age > 18".
            rule = FilterRule.Condition(field.Text, FilterOperators.Eq, true);
        }

        return negated ? rule.Negate() : rule;
    }

    private bool TryReadComparison([NotNullWhen(true)] out string? comparison)
    {
        Token token = Current;

        comparison = token.Kind switch
        {
            TokenKind.Symbol => token.Text switch
            {
                "==" or "=" => FilterOperators.Eq,
                "!=" or "<>" => FilterOperators.Ne,
                ">" => FilterOperators.Gt,
                ">=" => FilterOperators.Ge,
                "<" => FilterOperators.Lt,
                "<=" => FilterOperators.Le,
                _ => null
            },

            // Written as words, the comparisons are already the canonical operator names.
            TokenKind.Identifier => token.Text.ToLowerInvariant() switch
            {
                string word and ("eq" or "ne" or "gt" or "ge" or "lt" or "le") => word,
                _ => null
            },

            _ => null
        };

        if (comparison is null)
            return false;

        _position++;
        return true;
    }

    private List<object?> ParseValueList()
    {
        Expect("(");
        List<object?> values = [];

        if (!IsSymbol(")"))
        {
            values.Add(ParseValue());
            while (IsSymbol(","))
            {
                _position++;
                values.Add(ParseValue());
            }
        }

        Expect(")");
        return values;
    }

    private object? ParseValue()
    {
        Token token = Current;

        object? value = token.Kind switch
        {
            TokenKind.String => token.Text,
            TokenKind.Number => ParseNumber(token),
            TokenKind.Identifier => ParseWord(token.Text),
            _ => throw new SpecificationParseException($"Expected a value but found '{Describe(token)}'", token.Position)
        };

        _position++;
        return value;
    }

    private static object? ParseWord(string word)
    {
        if (string.Equals(word, "true", StringComparison.OrdinalIgnoreCase))
            return true;
        if (string.Equals(word, "false", StringComparison.OrdinalIgnoreCase))
            return false;
        if (string.Equals(word, "null", StringComparison.OrdinalIgnoreCase))
            return null;

        // A bare word is a string, which lets enum members be written unquoted.
        return word;
    }

    private static object ParseNumber(Token token)
    {
        // Leading zeros, as in a zip code or a phone number, would be lost; quoted, the text is kept.
        string digits = token.Text.TrimStart('-');
        if (digits.Length > 1 && digits[0] == '0' && char.IsDigit(digits[1]))
            throw new SpecificationParseException($"'{token.Text}' has leading zeros; quote it to compare it as text", token.Position);

        if (token.Text.IndexOf('.') < 0 && long.TryParse(token.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long integer))
            return integer;

        if (decimal.TryParse(token.Text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal number))
        {
            double value = double.Parse(token.Text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            return FilterValues.KeepsDoubleValue(number, value) ? number : value;
        }

        throw new SpecificationParseException($"'{token.Text}' is not a valid number", token.Position);
    }

    private void Enter()
    {
        if (++_depth > MaxDepth)
            throw new SpecificationParseException($"The filter is nested more than {MaxDepth} levels deep", Current.Position);
    }

    private void Expect(string symbol)
    {
        if (!IsSymbol(symbol))
            throw new SpecificationParseException($"Expected '{symbol}' but found '{Describe(Current)}'", Current.Position);

        _position++;
    }

    private bool IsSymbol(string symbol)
    {
        return Current.Kind == TokenKind.Symbol && Current.Text == symbol;
    }

    private bool IsKeyword(string keyword)
    {
        return Current.Kind == TokenKind.Identifier && string.Equals(Current.Text, keyword, StringComparison.OrdinalIgnoreCase);
    }

    private static string Describe(Token token)
    {
        return token.Kind == TokenKind.End ? "end of filter" : token.Text;
    }

    private static List<Token> Tokenize(string text)
    {
        List<Token> tokens = [];
        int i = 0;

        while (i < text.Length)
        {
            char c = text[i];

            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '_' or '.'))
                    i++;

                tokens.Add(new Token(TokenKind.Identifier, text[start..i], start));
            }
            else if (char.IsDigit(c) || (c == '-' && i + 1 < text.Length && char.IsDigit(text[i + 1])))
            {
                int start = i++;
                while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.'))
                    i++;

                tokens.Add(new Token(TokenKind.Number, text[start..i], start));
            }
            else if (c is '\'' or '"')
            {
                tokens.Add(ReadString(text, ref i));
            }
            else
            {
                string symbol = ReadSymbol(text.AsSpan(i), i);
                tokens.Add(new Token(TokenKind.Symbol, symbol, i));
                i += symbol.Length;
            }
        }

        tokens.Add(new Token(TokenKind.End, string.Empty, text.Length));
        return tokens;
    }

    private static Token ReadString(string text, ref int i)
    {
        char quote = text[i];
        int start = i++;
        StringBuilder value = new();

        while (i < text.Length)
        {
            char c = text[i];

            if (c == '\\' && i + 1 < text.Length && (text[i + 1] == quote || text[i + 1] == '\\'))
            {
                value.Append(text[i + 1]);
                i += 2;
            }
            else if (c == quote)
            {
                // A doubled quote is an escaped quote, as in SQL.
                if (i + 1 < text.Length && text[i + 1] == quote)
                {
                    value.Append(quote);
                    i += 2;
                    continue;
                }

                i++;
                return new Token(TokenKind.String, value.ToString(), start);
            }
            else
            {
                value.Append(c);
                i++;
            }
        }

        throw new SpecificationParseException("Unterminated string", start);
    }

    /// <summary>
    /// Reads the symbol that starts <paramref name="rest"/>, the unread text beginning at <paramref name="position"/>.
    /// </summary>
    private static string ReadSymbol(ReadOnlySpan<char> rest, int position)
    {
        return rest switch
        {
            ['=', '=', ..] => "==",
            ['!', '=', ..] => "!=",
            ['<', '>', ..] => "<>",
            ['>', '=', ..] => ">=",
            ['<', '=', ..] => "<=",
            ['&', '&', ..] => "&&",
            ['|', '|', ..] => "||",
            ['(', ..] => "(",
            [')', ..] => ")",
            [',', ..] => ",",
            ['=', ..] => "=",
            ['>', ..] => ">",
            ['<', ..] => "<",
            ['!', ..] => "!",
            _ => throw new SpecificationParseException($"Unexpected character '{rest[0]}'", position)
        };
    }

    private enum TokenKind
    {
        Identifier,
        Number,
        String,
        Symbol,
        End
    }

    private readonly record struct Token(TokenKind Kind, string Text, int Position);
}
