using ComfyOrchestrator.Api.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class MigrationIntegrityTests
{
    [Fact]
    public void StudioDbContext_Has_No_Pending_Model_Changes()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();

        var opts = new DbContextOptionsBuilder<StudioDbContext>()
            .UseSqlite(conn)
            .Options;

        using var db = new StudioDbContext(opts);
        db.Database.HasPendingModelChanges().ShouldBeFalse();
    }
}
