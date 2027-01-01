using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SupportAssistant.Accounts;
using SupportAssistant.Data;

namespace SupportAssistant.Tests;

public class MigrationTests(TestApp app)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Startup_migration_enables_pgvector()
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var distance = await db.Database
            .SqlQuery<double>($"SELECT '[1,0]'::vector <-> '[1,2]'::vector AS \"Value\"")
            .SingleAsync(Cancel);

        Assert.Equal(2, distance);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Cancel));
    }

    /// <summary>All other tests start with an empty database, where a missing default value goes unnoticed.</summary>
    [Fact]
    public async Task Database_with_data_can_be_upgraded()
    {
        var connection = new NpgsqlConnectionStringBuilder(app.Database.GetConnectionString()) { Database = "upgrade_test" };
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(connection.ConnectionString, npgsql => npgsql.UseVector()).Options,
            new CurrentTenant(new HttpContextAccessor()));
        await db.GetService<IMigrator>().MigrateAsync("AccountsAndDocuments", Cancel);
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "Tenants" ("Id", "Name", "CreatedAt")
            SELECT gen_random_uuid(), 'Eski ' || n, now() FROM generate_series(1, 2) n;
            INSERT INTO "Documents" ("Id", "TenantId", "FileName", "Content", "SizeBytes", "Status", "Attempts", "CreatedAt")
            SELECT gen_random_uuid(), "Id", 'a.txt', 'a', 1, 'Ready', 1, now() FROM "Tenants";
            INSERT INTO "Chunks" ("Id", "TenantId", "DocumentId", "Position", "Text")
            SELECT gen_random_uuid(), "TenantId", "Id", 0, 'a' FROM "Documents";
            """, Cancel);

        await db.Database.MigrateAsync(Cancel);

        var tenants = await db.Tenants.ToListAsync(Cancel);
        Assert.Equal(2, tenants.Select(t => t.PublicId).Distinct().Count());
        Assert.All(tenants, t => Assert.Empty(t.AllowedOrigins));
        Assert.Equal(2, await db.Chunks.IgnoreQueryFilters().CountAsync(Cancel));
    }
}
