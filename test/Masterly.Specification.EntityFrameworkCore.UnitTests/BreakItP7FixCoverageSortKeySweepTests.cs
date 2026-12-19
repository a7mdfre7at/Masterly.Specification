using System.Linq.Expressions;

// Some keys compare a lifted value with null on purpose: SQL reads it as null when the navigation is missing.
#pragma warning disable CS0472

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it p7 fixes (BI-7.9 to BI-7.19): a differential sweep of sort keys read through optional navigations. Each key is
/// ordered ascending and descending, and paged after every key value the database reports (and null), on SQLite and in
/// memory over the same loaded rows; the two must agree, and the order must be EF Core's own. Books 1, 5 and 7 have no
/// author; books 1 and 3 have no Bonus; Bob (book 2) has no Bonus, Nick, Publisher, Tags or Awards.
/// </summary>
/// <remarks>
/// Left out, with the reason:
/// <list type="bullet">
/// <item>Keys EF Core cannot translate: <c>^</c> on bool, <c>(b.Author ?? b.Editor).Rank</c> and other navigations
/// chosen by <c>??</c>, <c>Append</c>, <c>GetValueOrDefault</c> of an enum, <c>string.Format</c> and <c>string.Join</c>,
/// <c>Take</c> of a column, and <c>DefaultIfEmpty(value)</c>.</item>
/// <item>String keys whose values differ only in case between rows (<c>b.Author!.Name + b.Title</c>, <c>b.Author!.Nick ??
/// b.Title</c>): memory compares strings with the current culture and SQLite compares them as binary, whatever reads
/// them.</item>
/// <item>EF Core 8 gives NULL for an ordering comparison of a null value, <c>&amp;</c> and <c>|</c>, and <c>ToString</c>
/// of a missing value, also in a test or a nested lambda, where memory follows EF Core 10 and later; those keys are swept
/// on EF Core 10 and 11 only (BI-7.16).</item>
/// <item>A sequence of values read through a missing navigation that is grouped or made into a list before it is counted
/// (<c>GroupBy</c>, <c>ToList().Count</c> of a <c>Select</c>): EF Core cannot translate them.</item>
/// <item><c>ElementAt</c> of a subquery: EF Core reads it as never null in the keyset filter, so the database page after a
/// value leaves out the rows whose subquery is empty although its order puts them there (<c>ElementAtOrDefault</c> is
/// swept).</item>
/// <item>An index past the end of a list (<c>b.Author!.Tags[0]</c> over no tags) and <c>Single()</c> over more than one
/// element: C# throws where SQL gives NULL or the first row; neither is about a missing link.</item>
/// </list>
/// </remarks>
public sealed class BreakItP7FixCoverageSortKeySweepTests : IDisposable
{
    private readonly P7Library _library = new();

    private static bool Ef10 => Environment.Version.Major >= 10;

    private void Probe10<TKey>(Expression<Func<P7Library.Book, TKey>> key) { if (Ef10) _library.Probe(key); }

    public void Dispose() => _library.Dispose();

    [Fact]
    public void Values_Through_A_Missing_Navigation_Should_Agree()
    {
        _library.Probe(b => b.Author!.Rank);
        _library.Probe(b => b.Author!.Publisher!.Rank);
        _library.Probe(b => b.Author!.Publisher!.Level);
        _library.Probe(b => b.Author!.Bonus.GetValueOrDefault());
        _library.Probe(b => b.Author!.Bonus.GetValueOrDefault(7));
        _library.Probe(b => b.Author!.Bonus.GetValueOrDefault(b.Author!.Rank));
        _library.Probe(b => b.Author!.Bonus.GetValueOrDefault() + b.Author!.Rank);
        _library.Probe(b => b.Bonus.GetValueOrDefault(), expectAsIs: true);
        _library.Probe(b => b.Author!.Bonus!.Value);
        _library.Probe(b => b.Author!.Publisher!.Level!.Value);
        _library.Probe(b => (int)b.Author!.Bonus!);
        _library.Probe(b => (int)b.Bonus!);
        _library.Probe(b => (long)b.Author!.Bonus!);
        _library.Probe(b => (int)b.Author!.Bonus! + 1);
        _library.Probe(b => (int)b.Author!.Publisher!.Level!);
        _library.Probe(b => (double)b.Author!.Rank);
        _library.Probe(b => (int)b.Author!.Score);
        _library.Probe(b => (int?)b.Author!.Rank);
        _library.Probe(b => b.Author!.Rank + b.Price);
        _library.Probe(b => b.Bonus + b.Author!.Rank);
        _library.Probe(b => -b.Author!.Rank);
        _library.Probe(b => b.Author!.Rank & 2);
        _library.Probe(b => b.Author!.Rank * 0);
        _library.Probe(b => Math.Abs(b.Author!.Rank));
        _library.Probe(b => Math.Max(b.Author!.Rank, b.Price));
        _library.Probe(b => b.Author!.Joined);
        _library.Probe(b => b.Author!.Joined.Year);
        _library.Probe(b => b.Editor!.Rank - b.Author!.Rank);
        _library.Probe(b => b.Title.Trim().Length, expectAsIs: true);
        _library.Finish(nameof(Values_Through_A_Missing_Navigation_Should_Agree));
    }

    [Fact]
    public void Strings_Through_A_Missing_Navigation_Should_Agree()
    {
        _library.Probe(b => b.Author!.Name);
        _library.Probe(b => b.Title + b.Author!.Name);
        _library.Probe(b => b.Title + b.Author!.Name + b.Author!.Nick);
        _library.Probe(b => string.Concat(b.Title, b.Author!.Name));
        _library.Probe(b => string.Concat(b.Title, b.Author!.Name, b.Author!.Nick));
        _library.Probe(b => b.Title + b.Author!.Rank);
        _library.Probe(b => b.Title + b.Bonus);
        _library.Probe(b => (b.Title + b.Author!.Name).Length);
        _library.Probe(b => (b.Author!.Nick + "").Length);
        _library.Probe(b => b.Author!.Name.Length);
        _library.Probe(b => b.Author!.Nick!.Length);
        _library.Probe(b => b.Author!.Name.Substring(1));
        _library.Probe(b => b.Author!.Name.Replace("n", "m"));
        _library.Probe(b => b.Author!.Name.Replace("n", b.Author!.Nick));
        _library.Probe(b => b.Title.Replace("b", b.Author!.Name));
        _library.Probe(b => b.Title.IndexOf(b.Author!.Name));
        _library.Probe(b => b.Author!.Name.CompareTo("B"));
        _library.Probe(b => string.Compare(b.Author!.Name, "B"));
        _library.Probe(b => b.Author!.Name.CompareTo("B") + 1);
        _library.Probe(b => b.Author!.Rank.CompareTo(3));
        _library.Probe(b => b.Author!.Name.FirstOrDefault());
        _library.Probe(b => b.Author!.Nick ?? b.Author!.Name);
        _library.Probe(b => (b.Author!.Nick ?? b.Author!.Name).Length);
        _library.Probe(b => b.Author!.Joined.Date);
        _library.Probe(b => b.Author!.Joined.AddDays(b.Author!.Rank));

        if (Ef10)
        {
            _library.Probe(b => b.Author!.Rank.ToString());
            _library.Probe(b => b.Author!.Bonus.ToString());
            _library.Probe(b => b.Bonus.ToString());
            _library.Probe(b => b.Author!.Active.ToString());
            _library.Probe(b => b.Author!.Level.ToString());
            _library.Probe(b => b.Author!.Publisher!.Level.ToString());
            _library.Probe(b => (b.Author!.Rank > 5).ToString());
        }

        _library.Finish(nameof(Strings_Through_A_Missing_Navigation_Should_Agree));
    }

    [Fact]
    public void Bool_Keys_Through_A_Missing_Navigation_Should_Agree()
    {
        _library.Probe(b => b.Author!.Active);
        _library.Probe(b => !b.Author!.Active);
        _library.Probe(b => b.Author!.Bonus.HasValue);
        _library.Probe(b => !b.Author!.Bonus.HasValue);
        _library.Probe(b => !b.Bonus.HasValue);
        _library.Probe(b => (b.Bonus ?? b.Author!.Bonus).HasValue);
        _library.Probe(b => b.Author!.Bonus == null);
        _library.Probe(b => b.Author!.Name == null);
        _library.Probe(b => (int?)b.Author!.Rank == null);
        _library.Probe(b => (object?)b.Author!.Bonus == null);
        _library.Probe(b => b.Author!.Rank == 3);
        _library.Probe(b => !(b.Author!.Rank == 3));
        _library.Probe(b => b.Author!.Rank != b.Editor!.Rank);
        _library.Probe(b => b.Author!.Active == b.Flag);
        _library.Probe(b => b.Author!.Active == b.Editor!.Active);
        _library.Probe(b => b.Author!.Active == false);
        _library.Probe(b => b.Author!.Active != true);
        _library.Probe(b => !(b.Author!.Active == true));
        _library.Probe(b => b.Author == b.Editor);
        _library.Probe(b => b.Author!.Publisher == b.Editor!.Publisher);
        _library.Probe(b => b.Author!.Equals(b.Editor));
        _library.Probe(b => b.Author!.Bonus.Equals(null));
        _library.Probe(b => b.Author!.Bonus.Equals(b.Bonus));
        _library.Probe(b => Equals(b.Author!.Bonus, b.Bonus));
        _library.Probe(b => b.Author!.Nick!.Equals(b.Editor!.Nick));
        _library.Probe(b => b.Author!.Rank.Equals(3));
        _library.Probe(b => b.Author!.Rank.Equals(b.Bonus));
        _library.Probe(b => b.Author!.Active.Equals(b.Flag));
        _library.Probe(b => string.Equals(b.Author!.Nick, b.Editor!.Nick));
        _library.Probe(b => b.Author!.Name.StartsWith("A"));
        _library.Probe(b => !b.Author!.Name.StartsWith("A"));
        _library.Probe(b => b.Author!.Name.Contains("n"));
        _library.Probe(b => !b.Author!.Name.Contains("n"));
        _library.Probe(b => b.Author!.Name.Contains(b.Author!.Nick!));
        _library.Probe(b => b.Title.StartsWith(b.Author!.Name));
        _library.Probe(b => !b.Title.StartsWith(b.Author!.Name));
        _library.Probe(b => string.IsNullOrEmpty(b.Author!.Nick));
        _library.Probe(b => !string.IsNullOrEmpty(b.Author!.Nick));
        _library.Probe(b => new[] { 3, 5 }.Contains(b.Author!.Rank));
        _library.Probe(b => !new[] { 3, 5 }.Contains(b.Author!.Rank));
        _library.Probe(b => new int?[] { 3, null }.Contains(b.Author!.Bonus));
        _library.Probe(b => new[] { "Ann", "Bob" }.Contains(b.Author!.Name));
        _library.Probe(b => b.Author!.Name.CompareTo("B") != 0);
        _library.Probe(b => string.Compare(b.Author!.Name, "B") == 0);
        _library.Probe(b => b.Author!.Bonus == null || b.Author!.Active);
        _library.Probe(b => !(b.Author!.Active && b.Flag));
        _library.Probe(b => !(b.Author!.Active || b.Flag));
        _library.Probe(b => b.Author!.Rank > 5 ? b.Flag : b.Author!.Active);
        _library.Probe(b => !(b.Author!.Rank > 5 ? b.Flag : b.Author!.Active));
        Probe10(b => !(b.Flag ? b.Author!.Rank > 7 : b.Flag));
        Probe10(b => b.Author!.Rank > 5 ? b.Author!.Rank > 7 : b.Author!.Rank > 1);
        _library.Probe(b => (b.Author!.Rank > 5 ? (bool?)b.Flag : null) ?? true);
        _library.Probe(b => (bool?)b.Author!.Active);
        Probe10(b => (bool?)(b.Author!.Rank > 5));
        _library.Probe(b => (bool?)b.Author!.Active ?? b.Editor!.Active);
        _library.Probe(b => (bool?)b.Author!.Active == null);

        if (Ef10)
        {
            _library.Probe(b => b.Author!.Rank > 5);
            _library.Probe(b => !(b.Author!.Rank > 5));
            _library.Probe(b => b.Bonus > 3);
            _library.Probe(b => !(b.Bonus > 3));
            _library.Probe(b => b.Author!.Joined > new DateTime(2020, 1, 1));
            _library.Probe(b => (b.Author!.Rank > 5) == false);
            _library.Probe(b => (b.Author!.Rank > 5) != true);
            _library.Probe(b => (b.Author!.Rank > 5) == b.Flag);
            _library.Probe(b => (b.Author!.Rank > 5) == b.Author!.Active);
            _library.Probe(b => b.Author!.Name.CompareTo("B") > 0);
            _library.Probe(b => !(b.Author!.Name.CompareTo("B") > 0));
            _library.Probe(b => b.Author!.Name.Length > 2);
            _library.Probe(b => (b.Author!.Bonus ?? b.Author!.Rank) > 4);
            _library.Probe(b => b.Author!.Active & b.Flag);
            _library.Probe(b => b.Author!.Active | b.Flag);
            _library.Probe(b => b.Author!.Rank > 5 & b.Flag);
            _library.Probe(b => b.Author!.Rank > 5 | b.Flag);
            _library.Probe(b => !(b.Author!.Rank > 5 || b.Flag));
            _library.Probe(b => !(b.Author!.Rank > 5 && b.Flag));
            _library.Probe(b => !(b.Author!.Rank > 5) && b.Flag);
            _library.Probe(b => !(b.Author!.Rank > 5) || b.Flag);
        }

        _library.Finish(nameof(Bool_Keys_Through_A_Missing_Navigation_Should_Agree));
    }

    [Fact]
    public void Conditional_Tests_Through_A_Missing_Navigation_Should_Agree()
    {
        _library.Probe(b => !b.Author!.Active ? 1 : 2);
        _library.Probe(b => !(b.Author!.Active && b.Flag) ? 1 : 2);
        _library.Probe(b => !(b.Author!.Active | b.Flag) ? 1 : 2);
        _library.Probe(b => b.Author!.Active == false ? 1 : 2);
        _library.Probe(b => (b.Author!.Rank > 5) == false ? 1 : 2);
        _library.Probe(b => false == (b.Author!.Rank > 5) ? 1 : 2);
        Probe10(b => (b.Author!.Rank > 5) != true ? 1 : 2);
        Probe10(b => (b.Author!.Rank > 5) != false ? 1 : 2);
        _library.Probe(b => !!(b.Author!.Rank > 5) ? 1 : 2);
        Probe10(b => ((b.Author!.Rank > 5) == true) == false ? 1 : 2);
        _library.Probe(b => !(b.Author!.Rank > 5) == true ? 1 : 2);
        _library.Probe(b => !(b.Author!.Rank > 5) == false ? 1 : 2);
        Probe10(b => ((bool?)!(b.Author!.Rank > 5) ?? b.Flag) ? 1 : 2);
        Probe10(b => (b.Author!.Rank > 5) == b.Flag ? 1 : 2);
        Probe10(b => !(b.Author!.Rank > 5) == b.Flag ? 1 : 2);
        Probe10(b => !(b.Author!.Rank > 5) & b.Flag ? 1 : 2);
        Probe10(b => !(b.Author!.Rank > 5) | b.Flag ? 1 : 2);
        Probe10(b => !(b.Author!.Rank > 5) && b.Flag ? 1 : 2);
        Probe10(b => !(b.Author!.Rank > 5 && b.Flag) ? 1 : 2);
        Probe10(b => !(b.Author!.Rank > 5 || b.Flag) ? 1 : 2);
        Probe10(b => (b.Author!.Rank > 5 | b.Flag) ? 1 : 2);
        Probe10(b => !(b.Author!.Rank > 5 | b.Flag) ? 1 : 2);
        Probe10(b => (b.Flag ? !(b.Author!.Rank > 7) : b.Flag) ? 1 : 2);
        Probe10(b => !(b.Flag ? b.Author!.Rank > 7 : b.Flag) ? 1 : 2);
        Probe10(b => !((b.Flag ? b.Author!.Rank > 7 : b.Flag) == false) ? 1 : 2);
        _library.Probe(b => !(b.Author!.Rank > 7) ? b.Flag : !b.Flag);
        _library.Probe(b => !(b.Author!.Name.CompareTo("B") > 0) ? 1 : 2);
        _library.Probe(b => string.Compare(b.Author!.Name, "B") <= 0 ? 1 : 2);
        _library.Probe(b => b.Author!.Name.CompareTo("B") != 0 ? 1 : 2);
        _library.Probe(b => !(b.Author!.Awards.Max(a => a.Points) > 4) ? 1 : 2);
        _library.Probe(b => !((b.Author!.Bonus ?? b.Author!.Rank) > 4) ? 1 : 2);
        _library.Probe(b => ((bool?)b.Author!.Active ?? false) ? 1 : 2);
        _library.Probe(b => !((bool?)b.Author!.Active ?? b.Editor!.Active) ? 1 : 2);
        Probe10(b => (bool?)(b.Author!.Rank > 5) == null ? 1 : 2);
        _library.Probe(b => (int)b.Author!.Bonus! > 3 ? 1 : 2);
        _library.Probe(b => (b.Author!.Rank & 2) > 1 ? 1 : 2);
        _library.Probe(b => !b.Author!.Bonus.HasValue == false ? 1 : 2);
        _library.Probe(b => !b.Author!.Rank.Equals(3) ? 1 : 2);
        _library.Probe(b => b.Author == b.Editor ? 1 : 2);
        _library.Probe(b => b.Author != b.Editor ? 1 : 2);
        _library.Probe(b => b.Author!.Books.Select(x => x.Flag).FirstOrDefault() ? 1 : 2);
        _library.Probe(b => b.Author!.Awards.FirstOrDefault() != null ? 1 : 2);
        _library.Finish(nameof(Conditional_Tests_Through_A_Missing_Navigation_Should_Agree));
    }

    // Branches a test guards, or does not, read through the navigation: the key is null where SQL gives NULL.
    [Fact]
    public void Guarded_And_Unguarded_Branches_Should_Agree()
    {
        _library.Probe(b => b.Author != null ? b.Author.Rank : 0, expectAsIs: true);
        _library.Probe(b => b.Author == null || !b.Author.Active ? 0 : b.Author.Rank, expectAsIs: true);
        _library.Probe(b => b.Author!.Active ? b.Author.Rank : 0, expectAsIs: true);
        _library.Probe(b => b.Author!.Active == false ? b.Author.Rank : 0, expectAsIs: true);
        _library.Probe(b => !b.Author!.Active ? 0 : b.Author.Rank);
        _library.Probe(b => !(b.Author!.Active && b.Flag) ? 0 : b.Author.Rank);
        _library.Probe(b => b.Author!.Rank != 3 ? 0 : b.Author.Rank, expectAsIs: true);
        _library.Probe(b => !(b.Author!.Rank > 5) ? b.Author.Rank : 0, expectAsIs: true);
        _library.Probe(b => b.Author!.Rank == (b.Bonus ?? b.Editor!.Rank) ? b.Author.Name : "z");
        _library.Probe(b => b.Author!.Rank == (b.Bonus ?? 0) ? b.Author.Name : "z");
        _library.Probe(b => b.Author!.Rank == (b.Flag ? b.Editor!.Rank : 0) ? b.Author.Name : "z");
        _library.Probe(b => (b.Author!.Bonus ?? 0) > 0 ? b.Author.Rank : 0);
        _library.Probe(b => (b.Author!.Nick ?? "") == "" ? b.Author!.Name : "z");
        _library.Probe(b => b.Author!.Bonus.GetValueOrDefault() > 0 ? b.Author.Rank : 0);
        _library.Probe(b => b.Author!.Bonus.HasValue ? b.Author.Bonus.Value : -1, expectAsIs: true);
        _library.Probe(b => !b.Author!.Bonus.HasValue ? -1 : b.Author.Bonus.Value, expectAsIs: true);
        _library.Probe(b => b.Author!.Bonus.HasValue ? b.Author.Rank : -1, expectAsIs: true);
        _library.Probe(b => !b.Bonus.HasValue ? -1 : b.Bonus.Value, expectAsIs: true);
        _library.Probe(b => b.Bonus.HasValue && b.Bonus.Value > 0 ? b.Bonus.Value : 0, expectAsIs: true);
        _library.Probe(b => (int)b.Author!.Bonus! > 3 ? b.Author.Rank : 0, expectAsIs: true);
        _library.Probe(b => b.Author!.Rank.Equals(3) ? b.Author.Rank : 0, expectAsIs: true);
        _library.Probe(b => b.Author!.Name.Equals(b.Title) ? b.Author.Rank : 0);
        _library.Probe(b => b.Bonus.Equals(b.Author!.Bonus) ? b.Author.Rank : 0);
        Probe10(b => (b.Author!.Rank > 5 | b.Flag) ? b.Author!.Rank : 0);
        _library.Probe(b => b.Author != null & b.Flag ? b.Author!.Rank : 0);
        _library.Probe(b => b.Author!.Books.Count > 0 ? b.Author.Rank : 0, expectAsIs: true);
        _library.Probe(b => b.Author!.Books.Count >= 0 ? b.Author.Rank : 0);
        _library.Probe(b => 0 < b.Author!.Books.Count ? b.Author.Rank : 0, expectAsIs: true);
        _library.Probe(b => b.Author!.Books.Count == 0 ? 0 : b.Author.Rank, expectAsIs: true);
        _library.Probe(b => b.Author!.Awards.Any() ? b.Author.Rank : 0, expectAsIs: true);
        _library.Probe(b => !b.Author!.Awards.Any() ? 0 : b.Author.Rank, expectAsIs: true);
        _library.Probe(b => b.Author!.Awards.All(a => a.Points > 100) ? 0 : b.Author.Rank, expectAsIs: true);
        _library.Probe(b => b.Reviews.Any() ? b.Reviews.Max(r => r.Score) : 0, expectAsIs: true);
        _library.Probe(b => b.Reviews.Count > 0 ? b.Reviews.Average(r => r.Score) : 0, expectAsIs: true);
        _library.Probe(b => b.Reviews.Any() ? b.Reviews.Max(r => r.Reviewer!.Rank) : 0);
        _library.Probe(b => b.Author!.Awards.FirstOrDefault() != null ? b.Author!.Awards.FirstOrDefault()!.Points : 0);
        _library.Probe(b => b.Author!.Rank > 5 ? (b.Author.Name.StartsWith("A") ? b.Author.Rank : -1) : b.Price);
        _library.Probe(b => b.Author!.Rank > 5 ? b.Price : b.Author!.Publisher!.Rank);
        _library.Finish(nameof(Guarded_And_Unguarded_Branches_Should_Agree));
    }

    [Fact]
    public void Coalesce_Through_A_Missing_Navigation_Should_Agree()
    {
        _library.Probe(b => b.Author!.Bonus ?? 0, expectAsIs: true);
        _library.Probe(b => b.Bonus ?? 1.5, expectAsIs: true);
        _library.Probe(b => b.Author!.Bonus ?? b.Author!.Score);
        _library.Probe(b => b.Author!.Bonus ?? b.Author!.Rank);
        _library.Probe(b => b.Author!.Bonus ?? b.Author!.Books.Count);
        _library.Probe(b => b.Author!.Bonus ?? b.Author!.Awards.Sum(a => a.Points));
        _library.Probe(b => b.Author!.Bonus ?? b.Author!.Awards.Max(a => a.Points));
        _library.Probe(b => b.Author!.Bonus ?? b.Author!.Tags.Count);
        _library.Probe(b => b.Author!.Bonus ?? b.Bonus ?? b.Editor!.Rank);
        _library.Probe(b => (b.Author!.Bonus ?? b.Editor!.Bonus) + 1);
        _library.Probe(b => (b.Author!.Publisher!.Level ?? P7Library.Level.Low) == P7Library.Level.High);
        _library.Probe(b => b.Author!.Awards.Max(a => (int?)a.Points) ?? -1);
        _library.Probe(b => b.Author!.Awards.Sum(a => (int?)a.Points) ?? -1);
        _library.Probe(b => (int?)b.Author!.Books.Count ?? -1);
        _library.Probe(b => b.Author!.Nick ?? b.Author!.Publisher!.Name);
        _library.Probe(b => b.Author!.Tags.OrderBy(t => t).FirstOrDefault() ?? "none");
        _library.Finish(nameof(Coalesce_Through_A_Missing_Navigation_Should_Agree));
    }

    [Fact]
    public void Aggregates_Of_A_Missing_Collection_Should_Agree()
    {
        _library.Probe(b => b.Author!.Books.Count);
        _library.Probe(b => b.Author!.Books.Count == 0 ? 1 : 2);
        _library.Probe(b => b.Author!.Books.Count() == 0 ? 1 : 2);
        _library.Probe(b => b.Author!.Books.Count < 1 ? 1 : 2);
        _library.Probe(b => !(b.Author!.Books.Count > 0) ? 1 : 2);
        _library.Probe(b => b.Author!.Books.Count == 0 ? b.Flag : !b.Flag);
        _library.Probe(b => b.Author!.Books.Count == 0 && b.Flag);
        _library.Probe(b => b.Author!.Awards.Sum(a => a.Points) == 0 ? 1 : 2);
        _library.Probe(b => b.Author!.Awards.All(a => a.Points > 100) ? 1 : 2);
        _library.Probe(b => !b.Author!.Awards.Any() ? 1 : 2);
        _library.Probe(b => b.Author!.Awards.Any());
        _library.Probe(b => !b.Author!.Awards.Any());
        _library.Probe(b => b.Author!.Awards.All(a => a.Points > 5));
        _library.Probe(b => b.Author!.Tags.Contains("x") ? 1 : 2);
        _library.Probe(b => !b.Author!.Tags.Contains("x") ? 1 : 2);
        _library.Probe(b => b.Author!.Tags.Count);
        Probe10(b => b.Author!.Tags.Count > 1);
        _library.Probe(b => b.Author!.Tags.Count(t => t != "z"));
        _library.Probe(b => b.Author!.Tags.First());
        _library.Probe(b => b.Author!.Tags.FirstOrDefault());
        _library.Probe(b => b.Author!.Tags.Max());
        _library.Probe(b => b.Author!.Awards.ToList().Count);
        _library.Probe(b => b.Author!.Awards.Max(a => a.Points) > 4 ? 1 : 2);
        _library.Probe(b => b.Author!.Awards.Select(a => a.Points).FirstOrDefault());
        _library.Probe(b => b.Author!.Awards.Select(a => a.Points).First());
        _library.Probe(b => b.Author!.Awards.OrderBy(a => a.Id).Select(a => a.Points).Last());
        _library.Probe(b => b.Author!.Awards.OrderBy(a => a.Id).Select(a => a.Points).LastOrDefault());
        _library.Probe(b => b.Author!.Awards.Select(a => a.Points).SingleOrDefault(p => p > 5));
        _library.Probe(b => b.Author!.Awards.First().Points);
        _library.Probe(b => b.Author!.Awards.FirstOrDefault()!.Points);
        _library.Probe(b => b.Author!.Awards.FirstOrDefault(a => a.Points > 5)!.Points);
        _library.Probe(b => b.Author!.Awards.OrderBy(a => a.Id).Select(a => a.Points).ElementAtOrDefault(1));
        _library.Probe(b => b.Author!.Awards.FirstOrDefault() == null);
        _library.Probe(b => b.Author!.Awards.Select(a => a.Points).DefaultIfEmpty().Max());
        _library.Probe(b => b.Author!.Awards.Average(a => a.Points));
        _library.Probe(b => b.Author!.Books.Select(a => a.Bonus).FirstOrDefault());
        _library.Probe(b => b.Author!.Books.Select(a => a.Bonus).Sum());
        _library.Probe(b => b.Author!.Books.Select(a => a.Title).FirstOrDefault());
        _library.Probe(b => b.Author!.Books.Select(a => a.Flag).FirstOrDefault());
        _library.Probe(b => b.Author!.Books.Sum(x => x.Author!.Rank));
        _library.Probe(b => b.Author!.Books.Sum(x => x.Editor!.Rank));
        _library.Probe(b => b.Author!.Books.Select(x => x.Editor!.Name).FirstOrDefault());
        _library.Probe(b => b.Author!.Awards.Select(a => a.Points).Contains(b.Author!.Rank));
        _library.Probe(b => b.Reviews.Select(r => r.Score).Contains(b.Author!.Rank));
        _library.Probe(b => !b.Reviews.Select(r => r.Score).Contains(b.Author!.Rank));
        _library.Probe(b => b.Reviews.Select(r => r.Score).Concat(b.Author!.Awards.Select(a => a.Points)).Max());
        _library.Probe(b => b.Reviews.Select(r => r.Score).Concat(b.Author!.Awards.Select(a => a.Points)).Count());
        _library.Probe(b => b.Reviews.Select(r => r.Score).Union(b.Author!.Awards.Select(a => a.Points)).Sum());
        _library.Probe(b => b.Author!.Books.AsQueryable().Count());
        _library.Probe(b => b.Author!.Books.AsQueryable().Where(x => x.Price > 0).Count());
        _library.Finish(nameof(Aggregates_Of_A_Missing_Collection_Should_Agree));
    }

    // Nested lambdas that read their own element's missing navigation, or the outer row's.
    [Fact]
    public void Nested_Lambdas_Should_Agree()
    {
        _library.Probe(b => b.Reviews.Sum(r => r.Reviewer!.Rank));
        _library.Probe(b => b.Reviews.Sum(r => (int)r.Reviewer!.Bonus!));
        _library.Probe(b => b.Reviews.Sum(r => r.Reviewer!.Bonus!.Value));
        _library.Probe(b => b.Reviews.Sum(r => r.Reviewer!.Bonus));
        _library.Probe(b => b.Reviews.Sum(r => r.Reviewer!.Bonus ?? 1));
        _library.Probe(b => b.Reviews.Sum(r => r.Reviewer!.Rank > 5 ? 1 : 2));
        _library.Probe(b => b.Reviews.Sum(r => !(r.Reviewer!.Rank > 5) ? 1 : 2));
        _library.Probe(b => b.Reviews.Sum(r => r.Reviewer!.Awards.Count));
        _library.Probe(b => b.Reviews.Sum(r => r.Reviewer!.Awards.Sum(a => a.Points)));
        _library.Probe(b => b.Reviews.Max(r => r.Reviewer!.Awards.Max(a => a.Points)));
        _library.Probe(b => b.Reviews.Max(r => r.Reviewer!.Rank));
        _library.Probe(b => b.Reviews.Max(r => (int?)r.Reviewer!.Rank));
        _library.Probe(b => b.Reviews.Max(r => r.Reviewer!.Name));
        _library.Probe(b => b.Reviews.Max(r => r.Reviewer!.Joined));
        _library.Probe(b => b.Reviews.Max(r => r.Reviewer!.Score));
        _library.Probe(b => b.Reviews.Min(r => r.Reviewer!.Rank));
        _library.Probe(b => b.Reviews.Average(r => r.Reviewer!.Rank));
        _library.Probe(b => b.Reviews.Count(r => r.Reviewer!.Active));
        _library.Probe(b => b.Reviews.Count(r => !r.Reviewer!.Active));
        _library.Probe(b => b.Reviews.Count(r => r.Reviewer!.Rank > 3));
        Probe10(b => b.Reviews.Count(r => !(r.Reviewer!.Rank > 3)));
        Probe10(b => b.Reviews.Count(r => (r.Reviewer!.Rank > 5) == false));
        _library.Probe(b => b.Reviews.Count(r => r.Reviewer!.Name.StartsWith("A")));
        _library.Probe(b => b.Reviews.Count(r => !r.Reviewer!.Name.StartsWith("A")));
        _library.Probe(b => b.Reviews.Any(r => r.Reviewer!.Active));
        Probe10(b => b.Reviews.Any(r => !(r.Reviewer!.Rank > 3)));
        _library.Probe(b => b.Reviews.Any(r => r.Reviewer == b.Author));
        _library.Probe(b => b.Reviews.Any(r => r.Reviewer == null));
        _library.Probe(b => b.Reviews.Any(r => r.Reviewer!.Awards.Any()));
        _library.Probe(b => b.Reviews.All(r => r.Reviewer!.Active));
        Probe10(b => b.Reviews.All(r => r.Reviewer!.Rank > 3));
        _library.Probe(b => b.Reviews.All(r => !(r.Reviewer!.Rank > 3)));
        _library.Probe(b => b.Reviews.Where(r => !r.Reviewer!.Active).Count());
        _library.Probe(b => b.Reviews.Where(r => r.Reviewer!.Rank != 3).Count());
        _library.Probe(b => b.Reviews.Where(r => r.Reviewer!.Active).Select(r => r.Score).FirstOrDefault());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).FirstOrDefault());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).First());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Joined).FirstOrDefault());
        _library.Probe(b => b.Reviews.OrderBy(r => r.Reviewer!.Rank).Select(r => r.Score).FirstOrDefault());
        _library.Probe(b => b.Reviews.OrderByDescending(r => r.Reviewer!.Rank).Select(r => r.Score).FirstOrDefault());
        _library.Probe(b => b.Reviews.OrderBy(r => r.Id).Select(r => r.Reviewer!.Rank).FirstOrDefault());
        _library.Probe(b => b.Reviews.OrderBy(r => r.Id).Select(r => r.Reviewer!.Name).FirstOrDefault());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).Distinct().Count());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).Count());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).Sum());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).Contains(3));
        _library.Probe(b => b.Reviews.Select(r => (int?)r.Reviewer!.Rank).Contains(null));
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).Where(x => x > 3).Count());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).Where(x => x != 3).Count());
        Probe10(b => b.Reviews.Select(r => r.Reviewer!.Rank).All(x => x > 3));
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Active).All(x => x));
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).DefaultIfEmpty().Max());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).DefaultIfEmpty().Sum());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!.Rank).DefaultIfEmpty().Min());
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!).Count(a => a.Active));
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!).Count(a => !a.Active));
        _library.Probe(b => b.Reviews.Select(r => r.Reviewer!).Max(a => a.Rank));
        _library.Probe(b => b.Reviews.SelectMany(r => r.Reviewer!.Books).Count());
        _library.Probe(b => b.Reviews.AsQueryable().Sum(r => r.Reviewer!.Rank));
        _library.Probe(b => b.Reviews.OrderBy(r => r.Id).Select(r => r.Score).FirstOrDefault(x => x > b.Author!.Rank));
        _library.Probe(b => b.Reviews.Count(r => r.Score > b.Author!.Rank));
        _library.Probe(b => b.Reviews.Sum(r => r.Score + b.Author!.Rank));
        Probe10(b => b.Reviews.All(r => r.Score > b.Author!.Rank));
        _library.Probe(b => b.Author!.Awards.Count(a => a.Points > b.Author!.Rank));
        _library.Probe(b => b.Author!.Awards.Where(a => a.Points > b.Editor!.Rank).Sum(a => a.Points));
        _library.Probe(b => b.Reviews.Sum(r => r.Score), expectAsIs: true);
        _library.Probe(b => b.Reviews.Max(r => r.Score));
        _library.Finish(nameof(Nested_Lambdas_Should_Agree));
    }
}
