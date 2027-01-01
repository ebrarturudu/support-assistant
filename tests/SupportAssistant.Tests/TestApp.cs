using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Accounts;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(SupportAssistant.Tests.TestApp))]

namespace SupportAssistant.Tests;

/// <summary>
/// Runs the real app against a real, disposable PostgreSQL container. Shared by all test classes
/// to save time; tests stay independent because each one registers its own tenant.
/// </summary>
public sealed class TestApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    // Same image as docker-compose.yml, so tests see the same database behaviour.
    public PostgreSqlContainer Database { get; } = new PostgreSqlBuilder("pgvector/pgvector:1.0.0-pg18").Build();

    public async ValueTask InitializeAsync()
    {
        await Database.StartAsync();
        // Starts the app now: test classes run in parallel, and the lazy start is not thread-safe.
        _ = Server;
    }

    /// <summary>Services that see the data of one tenant, as in a request of that tenant.</summary>
    public IServiceScope ScopeFor(Guid tenantId)
    {
        var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<CurrentTenant>().Use(tenantId);
        return scope;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("ConnectionStrings:Default", Database.GetConnectionString());

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Database.DisposeAsync();
    }
}
