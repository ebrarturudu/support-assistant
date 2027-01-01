using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SupportAssistant.Data;

namespace SupportAssistant.Tests;

public class ProductionTests(TestApp app)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Questions_are_deleted_after_30_days()
    {
        var client = await PanelClient.RegisteredAsync(app);
        var tenantId = await client.TenantIdAsync();
        using var scope = app.ScopeFor(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var days in new[] { 29, 31 })
        {
            db.ChatTurns.Add(new ChatTurn
            {
                TenantId = tenantId,
                ConversationId = Guid.NewGuid(),
                Question = $"{days} gün önce",
                Answer = "Cevap",
                CreatedAt = DateTime.UtcNow.AddDays(-days)
            });
        }

        await db.SaveChangesAsync(Cancel);

        await new ChatCleanup(app.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<ChatCleanup>.Instance)
            .DeleteOldTurnsAsync(Cancel);

        Assert.Equal(["29 gün önce"], await db.ChatTurns.Select(t => t.Question).ToListAsync(Cancel));
    }

    [Theory]
    [InlineData("/", "same-origin")]
    [InlineData("/panel/", "same-origin")]
    [InlineData("/widget.js", "cross-origin")]
    [InlineData("/api/auth/csrf", "same-origin")]
    public async Task Every_answer_has_security_headers(string url, string resourcePolicy)
    {
        var response = await app.CreateClient().GetAsync(url, Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("default-src 'self'", Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal(resourcePolicy, Assert.Single(response.Headers.GetValues("Cross-Origin-Resource-Policy")));
    }

    [Fact]
    public async Task Cookies_are_secure_behind_the_https_proxy()
    {
        await using var production = app.With(new()
        {
            ["environment"] = "Production",
            ["Proxy:TrustedNetwork"] = "10.0.0.0/8"
        });
        var client = new PanelClient(production);
        client.Http.BaseAddress = new Uri("https://destek.example");
        client.Http.DefaultRequestHeaders.Add(TestApp.IpHeader, "10.0.0.5");
        client.Http.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

        var csrf = await client.Http.GetAsync("/api/auth/csrf", Cancel);
        var register = await client.RegisterAsync(client.Email);

        Assert.Equal(HttpStatusCode.NoContent, register.StatusCode);
        foreach (var cookie in csrf.Headers.GetValues("Set-Cookie").Concat(register.Headers.GetValues("Set-Cookie")))
        {
            Assert.Contains("secure", cookie);
            Assert.Contains("httponly", cookie);
            Assert.Contains("samesite=strict", cookie);
        }

        Assert.True(csrf.Headers.Contains("Strict-Transport-Security"));
    }
}
