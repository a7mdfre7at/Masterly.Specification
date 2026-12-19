using Microsoft.Data.Sqlite;
using P5 = Masterly.Specification.EntityFrameworkCore.UnitTests.BreakItP5QueryP4FixesAttackTests;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Coverage for the BI-5.8 fix: a required foreign key left null while the navigation still points to the stored row.
/// </summary>
public sealed class BreakItP5FixCoverageForeignKeyTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<P5.P5Context> _options;

    public BreakItP5FixCoverageForeignKeyTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<P5.P5Context>().UseSqlite(_connection).Options;

        using P5.P5Context seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new P5.Room { Id = 1, Code = "A", Name = "Room A" });
        seed.Add(new P5.Seat { Id = 1, Label = "1", RoomCode = "A" });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    [Fact]
    public async Task UpdateAsync_Should_Let_The_Navigation_Win_Over_A_Required_Foreign_Key_Left_Null()
    {
        P5.Seat seat = new() { Id = 1, Label = "1", RoomCode = null!, Room = new P5.Room { Id = 1, Code = "A", Name = "Room A" } };

        await using (P5.P5Context write = new(_options))
            await new Repository<P5.Seat>(write).UpdateAsync(seat, Ct);

        await using P5.P5Context check = new(_options);
        (await check.Seats.AsNoTracking().SingleAsync(Ct)).RoomCode.ShouldBe("A");
    }
}
