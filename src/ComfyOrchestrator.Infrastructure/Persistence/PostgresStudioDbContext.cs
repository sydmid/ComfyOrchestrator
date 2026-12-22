using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ComfyOrchestrator.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL-specific derivation of StudioDbContext used to keep an isolated
/// EF Core migration history and snapshot under Persistence/Migrations/Postgres.
/// </summary>
public sealed class PostgresStudioDbContext(DbContextOptions<PostgresStudioDbContext> options)
    : StudioDbContext(options);

public sealed class PostgresStudioDbContextFactory : IDesignTimeDbContextFactory<PostgresStudioDbContext>
{
    public PostgresStudioDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("COMFY_POSTGRES_CONNECTION")
            ?? "Host=127.0.0.1;Port=5432;Database=comfy_orchestrator;Username=comfy;Password=comfy_dev_only";

        var opts = new DbContextOptionsBuilder<PostgresStudioDbContext>()
            .UseNpgsql(cs)
            .Options;

        return new PostgresStudioDbContext(opts);
    }
}
