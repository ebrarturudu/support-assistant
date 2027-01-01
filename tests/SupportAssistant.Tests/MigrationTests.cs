using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Data;

namespace SupportAssistant.Tests;

public class MigrationTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Startup_migration_enables_pgvector()
    {
        var cancel = TestContext.Current.CancellationToken;
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var distance = await db.Database
            .SqlQuery<double>($"SELECT '[1,0]'::vector <-> '[1,2]'::vector AS \"Value\"")
            .SingleAsync(cancel);

        Assert.Equal(2, distance);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(cancel));
    }
}
