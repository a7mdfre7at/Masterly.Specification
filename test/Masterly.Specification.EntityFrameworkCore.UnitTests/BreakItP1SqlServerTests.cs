#if NET10_0
namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 1: what SearchFor sends to SQL Server. No server is contacted; the command text
/// and its parameter are read with ToQueryString.
/// </summary>
public sealed class BreakItP1SqlServerTests
{
    private sealed class SqlServerShop(DbContextOptions<SqlServerShop> options) : DbContext(options)
    {
        public DbSet<Customer> Customers => Set<Customer>();
    }

    [Fact]
    public void SearchFor_Should_Match_A_Bracket_Literally_On_Sql_Server()
    {
        using SqlServerShop db = new(new DbContextOptionsBuilder<SqlServerShop>()
            .UseSqlServer("Server=never-contacted.invalid;Database=breakit_p1_query_and_repositories_a")
            .Options);

        // The user types "[a-z]". SearchFor promises that wildcards in the text are matched literally.
        QuerySpecification<Customer> query = Spec.Query<Customer>().SearchFor("[a-z]", c => c.Name);
        string sql = db.Customers.WithSpecification(query).ToQueryString();

        TestContext.Current.TestOutputHelper?.WriteLine(sql);

        // In T-SQL LIKE, '[' opens a character class unless it is escaped, so the pattern must
        // carry the escape character in front of it.
        sql.ShouldContain("ESCAPE");
        sql.ShouldContain(@"%\[a-z]%");
    }
}
#endif
