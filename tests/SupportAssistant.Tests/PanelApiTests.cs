using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Chat;

namespace SupportAssistant.Tests;

public class PanelApiTests(TestApp app)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saved_settings_reach_the_widget_of_this_tenant_only()
    {
        var a = await PanelClient.RegisteredAsync(app);
        var b = await PanelClient.RegisteredAsync(app);

        var response = await SaveAsync(a, "A Botu", ["https://a.example/iletisim", " HTTPS://A.example ", "", "https://çiçek.example", "http://localhost:3000"]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var settings = await a.Http.GetFromJsonAsync<JsonElement>("/api/panel/bot", Cancel);
        Assert.Equal(
            ["https://a.example", "https://xn--iek-1lab.example", "http://localhost:3000"],
            settings.GetProperty("allowedOrigins").EnumerateArray().Select(o => o.GetString()));
        var widget = await app.CreateClient().GetFromJsonAsync<JsonElement>(
            $"/api/widget/{settings.GetProperty("publicId").GetGuid()}/", Cancel);
        Assert.Equal("A Botu", widget.GetProperty("botName").GetString());
        var other = await b.Http.GetFromJsonAsync<JsonElement>("/api/panel/bot", Cancel);
        Assert.Equal("Destek Asistanı", other.GetProperty("botName").GetString());
    }

    [Theory]
    [InlineData("", "https://a.example")]
    [InlineData("Bot", "a.example")]
    [InlineData("Bot", "javascript:alert(1)")]
    [InlineData("Bot", "*")]
    public async Task Invalid_settings_are_rejected(string botName, string origin)
    {
        var client = await PanelClient.RegisteredAsync(app);

        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(client, botName, [origin])).StatusCode);
    }

    [Fact]
    public async Task Questions_are_listed_for_their_tenant_and_can_be_filtered()
    {
        var a = await PanelClient.RegisteredAsync(app);
        var b = await PanelClient.RegisteredAsync(app);
        await a.UploadAndProcessAsync("kargo.md", "Kargo ücreti 79 TL'dir."u8.ToArray());
        foreach (var question in new[] { "Kargo ücreti?", "xyzzy" })
        {
            using var scope = app.ScopeFor(await a.TenantIdAsync());
            await scope.ServiceProvider.GetRequiredService<ChatService>().AskAsync(null, question, Cancel);
        }

        Assert.Equal(["xyzzy", "Kargo ücreti?"], await QuestionsAsync(a, unanswered: false));
        Assert.Equal(["xyzzy"], await QuestionsAsync(a, unanswered: true));
        Assert.Empty(await QuestionsAsync(b, unanswered: false));
    }

    [Theory]
    [InlineData("/api/panel/bot")]
    [InlineData("/api/panel/questions")]
    public async Task Panel_requires_login(string url)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync(url, Cancel)).StatusCode);
    }

    private static async Task<IEnumerable<string?>> QuestionsAsync(PanelClient client, bool unanswered) =>
        (await client.Http.GetFromJsonAsync<JsonElement>($"/api/panel/questions?unanswered={unanswered}", Cancel))
            .EnumerateArray().Select(q => q.GetProperty("question").GetString());

    private static Task<HttpResponseMessage> SaveAsync(PanelClient client, string botName, string[] allowedOrigins) =>
        client.SendAsync(HttpMethod.Put, "/api/panel/bot",
            JsonContent.Create(new { botName, welcomeMessage = "Merhaba", allowedOrigins }));
}
