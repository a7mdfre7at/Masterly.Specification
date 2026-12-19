namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it pass 3, area composition-p2-fixes: a parsed string comparison against SQLite when a value is null.
/// </summary>
public sealed class BreakItP3ParsedStringOrderingTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose()
    {
        _database.Dispose();
    }

    private (List<string> InMemory, List<string> InSql) RunOnCustomers(ISpecification<Customer> specification)
    {
        using ShopContext context = _database.CreateContext();
        List<Customer> all = context.Customers.AsNoTracking().ToList();

        List<string> inMemory = all.Where(specification.IsSatisfiedBy).Select(c => c.Name).Order().ToList();
        List<string> inSql = context.Customers.Where(specification).Select(c => c.Name).ToList().Order().ToList();

        return (inMemory, inSql);
    }

    [Fact]
    public void A_Parsed_String_Comparison_Should_Return_The_Same_Rows_In_Sql_And_In_Memory_When_A_Value_Is_Null()
    {
        // Carol has no e-mail address. Control: the same rule built with Property.For agrees.
        (List<string> builtInMemory, List<string> builtInSql) = RunOnCustomers(Property<Customer>.For(c => c.Email).LessThan("m"));
        builtInSql.ShouldBe(builtInMemory);

        (List<string> inMemory, List<string> inSql) = RunOnCustomers(Spec.Parse<Customer>("Email < 'm'"));

        inSql.ShouldBe(inMemory);
    }
}
