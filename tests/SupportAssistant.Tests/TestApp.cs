using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace SupportAssistant.Tests;

/// <summary>Runs the real app against a real, disposable PostgreSQL container.</summary>
public sealed class TestApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    // Same image as docker-compose.yml, so tests see the same database behaviour.
    public PostgreSqlContainer Database { get; } = new PostgreSqlBuilder("pgvector/pgvector:1.0.0-pg18").Build();

    public async ValueTask InitializeAsync() => await Database.StartAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("ConnectionStrings:Default", Database.GetConnectionString());

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Database.DisposeAsync();
    }
}
