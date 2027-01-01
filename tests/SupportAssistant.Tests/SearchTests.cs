using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Accounts;
using SupportAssistant.Data;
using SupportAssistant.Embeddings;
using SupportAssistant.Search;

namespace SupportAssistant.Tests;

public class SearchTests(TestApp app)
{
    private const string Returns = "# İade\n## Süre\nÜrünler 30 gün içinde iade edilebilir.\n";
    private const string Shipping = "## Kargo ücreti\nKargo ücreti 79 TL'dir.\n## Yurt dışı\nYalnızca Türkiye içine gönderim yapılır.\n";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(SearchMode.Vector)]
    [InlineData(SearchMode.Text)]
    [InlineData(SearchMode.Hybrid)]
    public async Task Every_mode_finds_the_right_chunk_with_its_source(SearchMode mode)
    {
        var tenantId = await TenantWithAsync(("iade.md", Returns), ("kargo.md", Shipping));

        var best = (await SearchAsync(tenantId, "Kargo ücreti ne kadar?", mode))[0];

        Assert.Equal("kargo.md", best.DocumentName);
        Assert.Equal("Kargo ücreti", best.Heading);
        Assert.Equal("Kargo ücreti 79 TL'dir.", best.Text);
    }

    [Theory]
    [InlineData(SearchMode.Vector)]
    [InlineData(SearchMode.Text)]
    [InlineData(SearchMode.Hybrid)]
    public async Task No_mode_returns_chunks_of_another_tenant(SearchMode mode)
    {
        var a = await TenantWithAsync(("a.md", "Kargo ücreti A için 10 TL."));
        var b = await TenantWithAsync(("b.md", "Kargo ücreti B için 20 TL."));

        Assert.Equal(["a.md"], (await SearchAsync(a, "Kargo ücreti", mode)).Select(r => r.DocumentName));
        Assert.Equal(["b.md"], (await SearchAsync(b, "Kargo ücreti", mode)).Select(r => r.DocumentName));
    }

    [Fact]
    public async Task Modes_use_only_their_own_method()
    {
        var tenantId = await TenantWithAsync(("iade.md", Returns));

        // No common word: text search finds nothing, vector search still ranks the closest chunk.
        Assert.Empty(await SearchAsync(tenantId, "zzz", SearchMode.Text));
        Assert.Single(await SearchAsync(tenantId, "zzz", SearchMode.Vector));

        // A provider that always fails proves that text search needs no embedding call.
        Assert.Single(await SearchAsync(tenantId, "iade", SearchMode.Text, new StubEmbeddings("fake-v1", 512, fail: true)));
    }

    [Theory]
    [InlineData("ışık")]
    [InlineData("IŞIK")]
    [InlineData("Işık")]
    [InlineData("iban")]
    [InlineData("IBAN")]
    [InlineData("iade")]
    [InlineData("İADE")]
    public async Task Text_search_handles_Turkish_letters(string word)
    {
        var tenantId = await TenantWithAsync(
            ("isik.txt", "IŞIK ürünleri"), ("iban.txt", "IBAN numarası"), ("iade.txt", "İade koşulları"));
        var expected = word.ToLowerInvariant() is "iban" ? "iban.txt" : word.StartsWith('i') || word.StartsWith('İ') ? "iade.txt" : "isik.txt";

        Assert.Equal([expected], (await SearchAsync(tenantId, word, SearchMode.Text)).Select(r => r.DocumentName));
    }

    [Theory]
    [InlineData("iade & | ! ( :* <-> '")]
    [InlineData("'; DROP TABLE \"Chunks\"; -- iade")]
    public async Task Query_syntax_in_a_question_is_harmless(string question)
    {
        var tenantId = await TenantWithAsync(("iade.md", Returns));

        Assert.Single(await SearchAsync(tenantId, question, SearchMode.Text));
    }

    [Fact]
    public async Task Punctuation_only_finds_nothing_in_text_search()
    {
        var tenantId = await TenantWithAsync(("iade.md", Returns));

        Assert.Empty(await SearchAsync(tenantId, "?!", SearchMode.Text));
    }

    [Theory]
    [InlineData("another-model", 512)]
    [InlineData("fake-v1", 3)]
    public async Task Vectors_of_another_model_are_not_compared(string model, int dimensions)
    {
        var tenantId = await TenantWithAsync(("iade.md", Returns));
        var otherModel = new StubEmbeddings(model, dimensions);

        Assert.Empty(await SearchAsync(tenantId, "iade", SearchMode.Vector, otherModel));
        // Text search keeps working while documents wait to be processed with the new model.
        Assert.Single(await SearchAsync(tenantId, "iade", SearchMode.Hybrid, otherModel));
    }

    [Fact]
    public async Task Documents_are_processed_again_when_the_model_changes()
    {
        var tenantId = await TenantWithAsync(("iade.md", Returns), ("kargo.md", Shipping));
        using var scope = app.ScopeFor(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var oldChunks = await db.Chunks.Select(c => c.Id).ToListAsync(Cancel);

        // The same state as after starting the app with a different model in the settings.
        await db.Documents.ExecuteUpdateAsync(s => s.SetProperty(d => d.EmbeddingModel, "old-model"), Cancel);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await db.Documents.AnyAsync(d => d.EmbeddingModel == "old-model", Cancel))
        {
            Assert.True(DateTime.UtcNow < deadline, "Documents were not processed again in time.");
            await Task.Delay(100, Cancel);
        }

        var newChunks = await db.Chunks.Select(c => c.Id).ToListAsync(Cancel);
        Assert.Equal(3, newChunks.Count);
        Assert.Empty(newChunks.Intersect(oldChunks));
    }

    [Fact]
    public async Task Search_endpoint_needs_login_and_a_valid_question()
    {
        var client = await PanelClient.RegisteredAsync(app);

        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/search?q=iade", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.Http.GetAsync("/api/search?q=", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.Http.GetAsync($"/api/search?q={new string('a', 501)}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.Http.GetAsync("/api/search?q=iade&mode=Text", Cancel)).StatusCode);
    }

    private async Task<Guid> TenantWithAsync(params (string FileName, string Text)[] files)
    {
        var client = await PanelClient.RegisteredAsync(app);
        foreach (var (fileName, text) in files)
        {
            (await client.UploadAsync(fileName, System.Text.Encoding.UTF8.GetBytes(text))).EnsureSuccessStatusCode();
        }

        Assert.All(await client.WaitUntilProcessedAsync(), d => Assert.Equal("Ready", d.Status));
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .Where(u => u.Email == client.Email).Select(u => u.TenantId).SingleAsync(Cancel);
    }

    private async Task<IReadOnlyList<SearchResult>> SearchAsync(
        Guid tenantId, string question, SearchMode mode, IEmbeddingProvider? embeddings = null)
    {
        using var scope = app.ScopeFor(tenantId);
        var search = new SearchService(
            scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            embeddings ?? scope.ServiceProvider.GetRequiredService<IEmbeddingProvider>());
        return await search.SearchAsync(question, mode, 5, Cancel);
    }

    private class StubEmbeddings(string model, int dimensions, bool fail = false) : IEmbeddingProvider
    {
        public string Model => model;
        public int Dimensions => dimensions;

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancel) => fail
            ? throw new InvalidOperationException("Must not be called.")
            : Task.FromResult<IReadOnlyList<float[]>>(texts.Select(_ => Enumerable.Repeat(1f, dimensions).ToArray()).ToList());
    }
}
