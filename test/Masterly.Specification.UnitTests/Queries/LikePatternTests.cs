using Shouldly;

namespace Masterly.Specification.UnitTests;

public class LikePatternTests
{
    [Theory]
    [InlineData("hello", "hello", true)]
    [InlineData("hello", "HELLO", true)]
    [InlineData("hello", "h%", true)]
    [InlineData("hello", "%o", true)]
    [InlineData("hello", "%ell%", true)]
    [InlineData("hello", "h_llo", true)]
    [InlineData("hello", "h__lo", true)]
    [InlineData("hello", "%", true)]
    [InlineData("", "%", true)]
    [InlineData("", "", true)]
    [InlineData("hello", "h%l%o", true)]
    [InlineData("hello", "%%hello%%", true)]
    [InlineData("abcabd", "%abd", true)]
    [InlineData("aaab", "%a_b", true)]
    [InlineData("hello", "hell", false)]
    [InlineData("hello", "ello", false)]
    [InlineData("hello", "h_lo", false)]
    [InlineData("hello", "_", false)]
    [InlineData("", "_", false)]
    [InlineData("hello", "", false)]
    [InlineData("hello", "%x%", false)]
    public void IsMatch_Should_Follow_Sql_Like(string input, string pattern, bool expected)
    {
        LikePattern.IsMatch(input, pattern).ShouldBe(expected);
    }

    [Theory]
    [InlineData("100%", @"100\%", true)]
    [InlineData("1000", @"100\%", false)]
    [InlineData("a_b", @"a\_b", true)]
    [InlineData("axb", @"a\_b", false)]
    [InlineData(@"a\b", @"a\\b", true)]
    [InlineData("50% off", @"%\% off", true)]
    [InlineData(@"trailing\", @"trailing\", false)]
    public void IsMatch_Should_Treat_An_Escaped_Wildcard_As_Text(string input, string pattern, bool expected)
    {
        LikePattern.IsMatch(input, pattern).ShouldBe(expected);
    }

    [Fact]
    public void IsMatch_Should_Never_Match_Null_And_Can_Be_Case_Sensitive()
    {
        LikePattern.IsMatch(null, "%").ShouldBeFalse();
        LikePattern.IsMatch("Hello", "hello", ignoreCase: false).ShouldBeFalse();
        LikePattern.IsMatch("Hello", "H%o", ignoreCase: false).ShouldBeTrue();
        Should.Throw<ArgumentNullException>(() => LikePattern.IsMatch("x", null!));
    }

    [Fact]
    public void Escape_Should_Make_Every_Wildcard_Literal()
    {
        LikePattern.Escape("plain").ShouldBeSameAs("plain");
        LikePattern.Escape(@"50%_\").ShouldBe(@"50\%\_\\");
        LikePattern.Contains("a%b").ShouldBe(@"%a\%b%");
        LikePattern.StartsWith("a_b").ShouldBe(@"a\_b%");
        LikePattern.EndsWith("x").ShouldBe("%x");
    }

    [Theory]
    [InlineData("100%")]
    [InlineData("_under_score_")]
    [InlineData(@"back\slash")]
    [InlineData("[a-z]")]
    [InlineData("plain text")]
    public void A_Pattern_Built_From_Text_Should_Match_That_Text_And_Nothing_Looser(string text)
    {
        LikePattern.IsMatch($"before {text} after", LikePattern.Contains(text)).ShouldBeTrue();
        LikePattern.IsMatch(text, LikePattern.StartsWith(text)).ShouldBeTrue();
        LikePattern.IsMatch(text, LikePattern.EndsWith(text)).ShouldBeTrue();
        LikePattern.IsMatch(text.Replace('%', 'x').Replace('_', 'x').Replace('\\', 'x') + "!", LikePattern.Escape(text)).ShouldBeFalse();
    }
}
