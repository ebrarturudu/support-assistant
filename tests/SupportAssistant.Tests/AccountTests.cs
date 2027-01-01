using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Documents;

namespace SupportAssistant.Tests;

public class AccountTests(TestApp app)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Register_logout_and_login_change_access()
    {
        var client = await PanelClient.RegisteredAsync(app);
        Assert.Equal(HttpStatusCode.OK, (await client.Http.GetAsync("/api/auth/me", Cancel)).StatusCode);

        await client.SendAsync(HttpMethod.Post, "/api/auth/logout");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.Http.GetAsync("/api/auth/me", Cancel)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.LoginAsync(client.Email)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.Http.GetAsync("/api/auth/me", Cancel)).StatusCode);
    }

    [Fact]
    public async Task Repeated_wrong_passwords_lock_the_account()
    {
        var owner = await PanelClient.RegisteredAsync(app);
        var attacker = new PanelClient(app);

        for (var i = 0; i < 5; i++)
        {
            var response = await attacker.LoginAsync(owner.Email, "yanlis bir sifre");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // Even the right password is refused now.
        Assert.Equal(HttpStatusCode.Unauthorized, (await attacker.LoginAsync(owner.Email)).StatusCode);
    }

    [Fact]
    public async Task Invalid_registrations_are_rejected_in_Turkish()
    {
        var existing = await PanelClient.RegisteredAsync(app);
        var client = new PanelClient(app);

        var duplicate = await client.RegisterAsync(existing.Email);
        var shortPassword = await client.RegisterAsync(client.Email, "kisa");
        var badEmail = await client.RegisterAsync("e-posta degil");

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Contains("bir hesap var", await duplicate.Content.ReadAsStringAsync(Cancel));
        Assert.Contains("en az 10 karakter", await shortPassword.Content.ReadAsStringAsync(Cancel));
        Assert.Equal(HttpStatusCode.BadRequest, badEmail.StatusCode);
    }

    [Fact]
    public async Task Registration_can_be_turned_off()
    {
        await using var closedApp = app.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Registration:Enabled", "false");
            // The shared app already runs the worker, and it is built to be the only one on a database.
            builder.ConfigureTestServices(services => services.Remove(
                services.Single(s => s.ImplementationType == typeof(DocumentProcessor))));
        });
        var client = new PanelClient(closedApp);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.RegisterAsync(client.Email)).StatusCode);
    }

    [Fact]
    public async Task Changes_without_a_csrf_token_are_rejected()
    {
        var client = await PanelClient.RegisteredAsync(app);

        var logout = await client.Http.PostAsync("/api/auth/logout", null, Cancel);
        var delete = await client.Http.DeleteAsync($"/api/documents/{Guid.NewGuid()}", Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, logout.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
    }

    [Fact]
    public async Task Documents_require_login()
    {
        var client = new PanelClient(app);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.Http.GetAsync("/api/documents", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.UploadAsync("a.txt", "a"u8.ToArray())).StatusCode);
    }
}
