using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Data;
using SupportAssistant.Demo;

namespace SupportAssistant.Tests;

public class DemoSeederTests
{
    [Fact]
    public async Task Demo_documents_are_loaded_once_and_replaced_when_they_change()
    {
        var cancel = TestContext.Current.CancellationToken;
        // Own database, because this test changes the demo tenant that the whole app shares.
        await using var app = new TestApp();
        await app.InitializeAsync();
        using var scope = app.ScopeFor(DemoSeeder.TenantId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeder = scope.ServiceProvider.GetRequiredService<DemoSeeder>();
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await db.Documents.CountAsync(d => d.Status == DocumentStatus.Ready, cancel) < 5)
        {
            Assert.True(DateTime.UtcNow < deadline, "Demo documents were not processed in time.");
            await Task.Delay(100, cancel);
        }

        var before = await IdsByNameAsync();
        await seeder.SeedAsync();
        Assert.Equal(before, await IdsByNameAsync());

        await db.Documents.Where(d => d.FileName == "kargo.md")
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Content, "Eski metin."u8.ToArray()), cancel);
        db.ChangeTracker.Clear();
        await seeder.SeedAsync();
        var after = await IdsByNameAsync();
        Assert.Equal(["kargo.md"], after.Keys.Where(name => after[name] != before[name]));

        async Task<SortedDictionary<string, Guid>> IdsByNameAsync() =>
            new(await db.Documents.ToDictionaryAsync(d => d.FileName, d => d.Id, cancel));
    }
}
