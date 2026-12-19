namespace Masterly.Specification;

/// <summary>
/// SQL <c>LIKE</c> matching for in-memory evaluation, and helpers for building patterns safely.
/// </summary>
/// <remarks>
/// <c>%</c> matches any run of characters, <c>_</c> matches exactly one, and
/// <see cref="EscapeCharacter"/> makes the character after it literal.
/// </remarks>
public static class LikePattern
{
    /// <summary>
    /// The character that makes the wildcard after it literal.
    /// </summary>
    public const char EscapeCharacter = '\\';

    /// <summary>
    /// Returns whether <paramref name="input"/> matches <paramref name="pattern"/>, ignoring case.
    /// A null input never matches.
    /// </summary>
    /// <remarks>
    /// Case is folded for all letters, as SQL Server's case-insensitive collations do. SQLite folds ASCII
    /// letters only and PostgreSQL <c>LIKE</c> is case-sensitive, so results can differ between this
    /// in-memory matcher and such providers.
    /// </remarks>
    public static bool IsMatch(string? input, string pattern) => IsMatch(input, pattern, ignoreCase: true);

    /// <summary>
    /// Returns whether <paramref name="input"/> matches <paramref name="pattern"/>.
    /// A null input never matches.
    /// </summary>
    public static bool IsMatch(string? input, string pattern, bool ignoreCase)
    {
        ArgumentNullException.ThrowIfNull(pattern);

        return input is not null && Matches(input, pattern, ignoreCase);
    }

    /// <summary>
    /// Escapes <c>%</c>, <c>_</c>, <c>[</c> and the escape character so that text supplied by a user is matched literally.
    /// <c>[</c> is escaped because SQL Server treats it as the start of a character class; a database that
    /// rejects an escape character before anything other than a wildcard will reject these patterns.
    /// </summary>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int special = CountSpecial(text);
        if (special == 0)
            return text;

        return string.Create(text.Length + special, text, static (buffer, source) =>
        {
            int position = 0;

            foreach (char character in source)
            {
                if (character is '%' or '_' or '[' or EscapeCharacter)
                    buffer[position++] = EscapeCharacter;

                buffer[position++] = character;
            }
        });
    }

    /// <summary>
    /// Builds a pattern that matches values containing <paramref name="term"/> literally.
    /// </summary>
    public static string Contains(string term) => $"%{Escape(term)}%";

    /// <summary>
    /// Builds a pattern that matches values starting with <paramref name="term"/> literally.
    /// </summary>
    public static string StartsWith(string term) => $"{Escape(term)}%";

    /// <summary>
    /// Builds a pattern that matches values ending with <paramref name="term"/> literally.
    /// </summary>
    public static string EndsWith(string term) => $"%{Escape(term)}";

    private static int CountSpecial(string text)
    {
        int count = 0;

        foreach (char character in text)
        {
            if (character is '%' or '_' or '[' or EscapeCharacter)
                count++;
        }

        return count;
    }

    // Greedy match with a single backtrack point: when a later character fails, the most recent
    // '%' swallows one more character of the text and matching resumes after it.
    private static bool Matches(ReadOnlySpan<char> text, ReadOnlySpan<char> pattern, bool ignoreCase)
    {
        int textIndex = 0;
        int patternIndex = 0;
        int resumePattern = -1;
        int resumeText = 0;

        while (textIndex < text.Length)
        {
            if (patternIndex < pattern.Length)
            {
                char token = pattern[patternIndex];

                if (token == '%')
                {
                    resumePattern = ++patternIndex;
                    resumeText = textIndex;
                    continue;
                }

                // A pattern ending in a lone escape character never matches, as in SQL.
                if (token == EscapeCharacter && patternIndex + 1 == pattern.Length)
                    return false;

                bool escaped = token == EscapeCharacter;
                if (escaped)
                    token = pattern[patternIndex + 1];

                if ((!escaped && token == '_') || SameCharacter(text[textIndex], token, ignoreCase))
                {
                    textIndex++;
                    patternIndex += escaped ? 2 : 1;
                    continue;
                }
            }

            if (resumePattern < 0)
                return false;

            patternIndex = resumePattern;
            textIndex = ++resumeText;
        }

        return pattern[patternIndex..].TrimStart('%').IsEmpty;
    }

    private static bool SameCharacter(char left, char right, bool ignoreCase) =>
        left == right || (ignoreCase && char.ToUpperInvariant(left) == char.ToUpperInvariant(right));
}
