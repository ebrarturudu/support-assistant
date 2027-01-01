using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Data;

namespace SupportAssistant.Tests;

public class WidgetApiTests(TestApp app)
{
    private const string Shop = "https://magaza.example";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Allowed_website_gets_an_answer_with_sources()
    {
        var botId = await CreateBotAsync();

        var response = await AskAsync(app.CreateClient(), botId, Shop, "Kargo ücreti ne kadar?");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Shop, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.True(body.GetProperty("answered").GetBoolean());
        Assert.Equal("kargo.md", body.GetProperty("sources")[0].GetProperty("document").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("https://baska.example")]
    [InlineData("http://magaza.example")]
    [InlineData("https://magaza.example.kotu.example")]
    public async Task Other_websites_are_refused(string? origin)
    {
        var botId = await CreateBotAsync();

        var response = await AskAsync(app.CreateClient(), botId, origin, "Kargo ücreti?");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Own_pages_are_allowed_and_unknown_bots_are_not_found()
    {
        var botId = await CreateBotAsync();
        var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await AskAsync(client, botId, "http://localhost", "Kargo?")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AskAsync(client, Guid.NewGuid(), "http://localhost", "Kargo?")).StatusCode);
    }

    [Fact]
    public async Task Preflight_request_allows_json_from_the_allowed_website()
    {
        var request = new HttpRequestMessage(HttpMethod.Options, $"/api/widget/{await CreateBotAsync()}/chat");
        request.Headers.Add("Origin", Shop);
        request.Headers.Add("Access-Control-Request-Method", "POST");

        var response = await app.CreateClient().SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Content-Type", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Headers")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Empty_questions_are_rejected(string? question)
    {
        var response = await AskAsync(app.CreateClient(), await CreateBotAsync(), Shop, question);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Question_length_is_limited()
    {
        var botId = await CreateBotAsync();
        var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await AskAsync(client, botId, Shop, new string('a', 500))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(client, botId, Shop, new string('a', 501))).StatusCode);
    }

    private Task<Guid> CreateBotAsync() => CreateBotAsync(app);

    internal static async Task<Guid> CreateBotAsync(TestApp app)
    {
        var tenantId = await PanelClient.TenantWithAsync(app, ("kargo.md", "## Kargo ücreti\nKargo ücreti 79 TL'dir."));
        using var scope = app.ScopeFor(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = await db.Tenants.SingleAsync(t => t.Id == tenantId, Cancel);
        tenant.AllowedOrigins = [Shop];
        await db.SaveChangesAsync(Cancel);
        return tenant.PublicId;
    }

    internal static Task<HttpResponseMessage> AskAsync(
        HttpClient client, Guid botId, string? origin, string? question, params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/widget/{botId}/chat") { Content = JsonContent.Create(new { question }) };
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        return client.SendAsync(request, Cancel);
    }
}
