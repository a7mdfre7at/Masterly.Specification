using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 1: the in-memory LIKE matcher against SQLite's own LIKE, over random ASCII input.
/// </summary>
public sealed class BreakItP1LikeFuzzTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LikePattern_Should_Agree_With_Sqlite_Like(bool danglingEscape)
    {
        using SqliteConnection connection = new("DataSource=:memory:");
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT $input LIKE $pattern ESCAPE '" + LikePattern.EscapeCharacter + "'";
        SqliteParameter input = command.Parameters.Add("$input", SqliteType.Text);
        SqliteParameter pattern = command.Parameters.Add("$pattern", SqliteType.Text);

        char[] alphabet = ['a', 'A', 'b', '%', '_', LikePattern.EscapeCharacter, ' '];
        Random random = new(12345);
        List<string> differences = [];

        for (int i = 0; i < 200_000 && differences.Count < 15; i++)
        {
            string text = Make(random, alphabet, random.Next(0, 6));
            string like = Make(random, alphabet, random.Next(1, 6));

            // A pattern that ends in a dangling escape character is reported separately.
            if (EndsWithDanglingEscape(like) != danglingEscape)
                continue;

            input.Value = text;
            pattern.Value = like;

            object? raw;
            try
            {
                raw = command.ExecuteScalar();
            }
            catch (SqliteException exception)
            {
                differences.Add($"text '{text}' pattern '{like}': sqlite error {exception.Message}, memory {LikePattern.IsMatch(text, like)}");
                continue;
            }

            bool sqlite = raw is long value && value != 0;
            bool memory = LikePattern.IsMatch(text, like);

            if (sqlite != memory)
                differences.Add($"text '{text}' pattern '{like}': sqlite {sqlite}, memory {memory}");
        }

        differences.ShouldBeEmpty(string.Join(Environment.NewLine, differences));
    }

    private static bool EndsWithDanglingEscape(string pattern)
    {
        int trailing = 0;
        for (int i = pattern.Length - 1; i >= 0 && pattern[i] == LikePattern.EscapeCharacter; i--)
            trailing++;

        return trailing % 2 == 1;
    }

    private static string Make(Random random, char[] alphabet, int length)
    {
        char[] buffer = new char[length];
        for (int i = 0; i < length; i++)
            buffer[i] = alphabet[random.Next(alphabet.Length)];

        return new string(buffer);
    }
}
