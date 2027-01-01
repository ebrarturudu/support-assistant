using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Accounts;
using SupportAssistant.Data;

namespace SupportAssistant.Tests;

public class TenantIsolationTests(TestApp app)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_tenant_cannot_list_or_delete_documents_of_another()
    {
        var a = await PanelClient.RegisteredAsync(app);
        var b = await PanelClient.RegisteredAsync(app);
        var documentOfB = await b.UploadAndProcessAsync("b.txt", "B'nin gizli bilgisi."u8.ToArray());

        Assert.Empty(await a.ListAsync());
        var delete = await a.SendAsync(HttpMethod.Delete, $"/api/documents/{documentOfB.Id}");

        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.Single(await b.ListAsync());
    }

    [Fact]
    public async Task Database_queries_only_return_rows_of_the_current_tenant()
    {
        var a = await PanelClient.RegisteredAsync(app);
        var b = await PanelClient.RegisteredAsync(app);
        await a.UploadAndProcessAsync("a.txt", "A metni."u8.ToArray());
        await b.UploadAndProcessAsync("b.txt", "B metni."u8.ToArray());

        // No Where clause on purpose: the filter in AppDbContext has to do the work.
        Assert.Equal(["A metni."], await ChunkTextsSeenByAsync(await TenantIdOfAsync(a)));
        Assert.Equal(["B metni."], await ChunkTextsSeenByAsync(await TenantIdOfAsync(b)));
        Assert.Empty(await ChunkTextsSeenByAsync(null));
    }

    private async Task<Guid> TenantIdOfAsync(PanelClient client)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.Where(u => u.Email == client.Email).Select(u => u.TenantId).SingleAsync(Cancel);
    }

    private async Task<List<string>> ChunkTextsSeenByAsync(Guid? tenantId)
    {
        using var scope = app.Services.CreateScope();
        var claims = tenantId is null ? [] : new[] { new Claim(CurrentTenant.ClaimType, tenantId.Value.ToString()) };
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims)) };
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Chunks.Select(c => c.Text).ToListAsync(Cancel);
    }
}
