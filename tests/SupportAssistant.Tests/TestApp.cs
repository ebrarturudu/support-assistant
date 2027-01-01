using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Accounts;
using SupportAssistant.Documents;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(SupportAssistant.Tests.TestApp))]

namespace SupportAssistant.Tests;

/// <summary>
/// Runs the real app against a real, disposable PostgreSQL container. Shared by all test classes
/// to save time; tests stay independent because each one registers its own tenant.
/// </summary>
public sealed class TestApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string IpHeader = "X-Test-Ip";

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

    /// <summary>The same app and database with other settings.</summary>
    public WebApplicationFactory<Program> With(
        Dictionary<string, string> settings, Action<IServiceCollection>? configure = null) =>
        WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services =>
            {
                // This app already runs the worker, and it is built to be the only one on a database.
                services.Remove(services.Single(s => s.ImplementationType == typeof(DocumentProcessor)));
                configure?.Invoke(services);
            });
        });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default", Database.GetConnectionString());
        // All tests share one address, so the normal limits would stop them. LimitTests sets its own.
        foreach (var limit in new[] { "ChatPerIp", "ChatPerBot", "AccountPerIp" })
        {
            builder.UseSetting($"RateLimits:{limit}", "100000");
        }

        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, TestIpFilter>());
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Database.DisposeAsync();
    }

    /// <summary>The test server has no real connections, so tests name the address of the sender in a header.</summary>
    private class TestIpFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (IPAddress.TryParse(context.Request.Headers[IpHeader], out var ip))
                {
                    context.Connection.RemoteIpAddress = ip;
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
