using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Data;
using SupportAssistant.Llm;

namespace SupportAssistant.Tests;

public class LimitTests(TestApp app)
{
    private const string Own = "http://localhost";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Chat_is_limited_per_address()
    {
        await using var limited = app.With(new() { ["RateLimits:ChatPerIp"] = "2" });
        var botId = await WidgetApiTests.CreateBotAsync(app);

        // The last two IPv6 addresses belong to the same /64 network as the first one.
        Assert.Equal([200, 200, 429], await AskFromAsync(limited, botId, "1.1.1.1", "1.1.1.1", "1.1.1.1"));
        Assert.Equal([200], await AskFromAsync(limited, botId, "2.2.2.2"));
        Assert.Equal([200, 200, 429], await AskFromAsync(limited, botId, "2001:db8::1", "2001:db8::2", "2001:db8::3"));
    }

    [Fact]
    public async Task Chat_is_limited_per_bot_across_addresses()
    {
        await using var limited = app.With(new() { ["RateLimits:ChatPerBot"] = "2" });
        var botId = await WidgetApiTests.CreateBotAsync(app);
        var otherBotId = await WidgetApiTests.CreateBotAsync(app);

        Assert.Equal([200, 200, 429], await AskFromAsync(limited, botId, "1.1.1.1", "2.2.2.2", "3.3.3.3"));
        Assert.Equal([200], await AskFromAsync(limited, otherBotId, "3.3.3.3"));
    }

    [Fact]
    public async Task Login_attempts_are_limited_per_address()
    {
        await using var limited = app.With(new() { ["RateLimits:AccountPerIp"] = "2" });
        var client = new PanelClient(limited);

        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync(client.Email)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.LoginAsync(client.Email)).StatusCode);
    }

    [Theory]
    [InlineData("10.0.0.5", 200)] // The trusted proxy reports two different visitors.
    [InlineData("9.9.9.9", 429)] // Somebody else only claims to be two visitors.
    public async Task Forwarded_addresses_count_only_from_the_trusted_proxy(string sender, int secondStatus)
    {
        await using var limited = app.With(new()
        {
            ["RateLimits:ChatPerIp"] = "1",
            ["Proxy:TrustedNetwork"] = "10.0.0.0/8"
        });
        var botId = await WidgetApiTests.CreateBotAsync(app);
        var client = limited.CreateClient();

        var statuses = new List<int>();
        foreach (var visitor in new[] { "1.1.1.1", "2.2.2.2" })
        {
            var response = await WidgetApiTests.AskAsync(
                client, botId, Own, "Kargo?", (TestApp.IpHeader, sender), ("X-Forwarded-For", visitor));
            statuses.Add((int)response.StatusCode);
        }

        Assert.Equal([200, secondStatus], statuses);
    }

    [Fact]
    public async Task Daily_quota_stops_calls_to_the_real_service()
    {
        await ResetUsageAsync();
        var service = new StubLlmService();
        await using var limited = app.With(new()
        {
            ["Llm:DailyCallLimit"] = "3",
            ["Embedding:Provider"] = "OpenAiCompatible",
            ["Embedding:BaseUrl"] = "https://llm.example/v1",
            ["Embedding:Model"] = "test-embedding",
            ["Embedding:Dimensions"] = "2",
            ["Chat:Provider"] = "OpenAiCompatible",
            ["Chat:BaseUrl"] = "https://llm.example/v1",
            ["Chat:Model"] = "test-chat"
        }, services => services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => service)));
        var botId = await WidgetApiTests.CreateBotAsync(app);

        // Every question needs two calls: one for the embedding, one for the answer.
        Assert.Equal([200, 503, 503], await AskFromAsync(limited, botId, "1.1.1.1", "1.1.1.1", "1.1.1.1"));
        Assert.Equal(3, service.Calls);
    }

    [Fact]
    public async Task Quota_holds_for_simultaneous_calls()
    {
        await ResetUsageAsync();
        await using var limited = app.With(new() { ["Llm:DailyCallLimit"] = "5" });
        _ = limited.Server;

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
        {
            using var scope = limited.Services.CreateScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<LlmQuota>().UseOneCallAsync(Cancel);
                return true;
            }
            catch (LlmQuotaExceededException)
            {
                return false;
            }
        }));

        Assert.Equal(5, results.Count(allowed => allowed));
    }

    private async Task ResetUsageAsync()
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().DailyUsage.ExecuteDeleteAsync(Cancel);
    }

    private static async Task<List<int>> AskFromAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> target, Guid botId, params string[] addresses)
    {
        var client = target.CreateClient();
        var statuses = new List<int>();
        foreach (var address in addresses)
        {
            var response = await WidgetApiTests.AskAsync(client, botId, Own, "Kargo ücreti?", (TestApp.IpHeader, address));
            statuses.Add((int)response.StatusCode);
        }

        return statuses;
    }

    /// <summary>Answers like an OpenAI compatible service and counts the calls that reach it.</summary>
    private class StubLlmService : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Calls++;
            object body = request.RequestUri!.AbsolutePath.EndsWith("/embeddings")
                ? new { data = new[] { new { index = 0, embedding = new[] { 1f, 0f } } } }
                : new { choices = new[] { new { message = new { content = """{"cevap":"79 TL","kaynaklar":["K1"]}""" } } } };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
        }

        // The app disposes its handlers, but the test still reads the counter.
        protected override void Dispose(bool disposing)
        {
        }
    }
}
