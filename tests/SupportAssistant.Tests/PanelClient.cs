using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SupportAssistant.Tests;

/// <summary>Uses the panel API like a browser does: keeps cookies and sends the CSRF token.</summary>
public class PanelClient(WebApplicationFactory<Program> app)
{
    public const string Password = "uzun bir test sifresi";

    public record DocumentInfo(Guid Id, string FileName, string Status, string? Error);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public HttpClient Http { get; } = app.CreateClient();
    public string Email { get; } = $"{Guid.NewGuid():N}@test.example";

    public static async Task<PanelClient> RegisteredAsync(WebApplicationFactory<Program> app)
    {
        var client = new PanelClient(app);
        (await client.RegisterAsync(client.Email)).EnsureSuccessStatusCode();
        return client;
    }

    public Task<HttpResponseMessage> RegisterAsync(string email, string password = Password) =>
        SendAsync(HttpMethod.Post, "/api/auth/register",
            JsonContent.Create(new { businessName = "Test", email, password }));

    public Task<HttpResponseMessage> LoginAsync(string email, string password = Password) =>
        SendAsync(HttpMethod.Post, "/api/auth/login", JsonContent.Create(new { email, password }));

    public Task<HttpResponseMessage> UploadAsync(string fileName, byte[] content) =>
        SendAsync(HttpMethod.Post, "/api/documents",
            new MultipartFormDataContent { { new ByteArrayContent(content), "file", fileName } });

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, HttpContent? content = null)
    {
        var csrf = await Http.GetFromJsonAsync<JsonElement>("/api/auth/csrf", Cancel);
        var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await Http.SendAsync(request, Cancel);
    }

    public async Task<List<DocumentInfo>> ListAsync() =>
        (await Http.GetFromJsonAsync<List<DocumentInfo>>("/api/documents", Cancel))!;

    public async Task<List<DocumentInfo>> WaitUntilProcessedAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var documents = await ListAsync();
            if (documents.All(d => d.Status is "Ready" or "Failed"))
            {
                return documents;
            }

            Assert.True(DateTime.UtcNow < deadline, "Documents were not processed in time.");
            await Task.Delay(100, Cancel);
        }
    }

    public async Task<DocumentInfo> UploadAndProcessAsync(string fileName, byte[] content)
    {
        (await UploadAsync(fileName, content)).EnsureSuccessStatusCode();
        return Assert.Single(await WaitUntilProcessedAsync());
    }
}
