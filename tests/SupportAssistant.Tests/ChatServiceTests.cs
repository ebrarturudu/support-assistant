using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SupportAssistant.Accounts;
using SupportAssistant.Chat;
using SupportAssistant.Data;
using SupportAssistant.Search;

namespace SupportAssistant.Tests;

public class ChatServiceTests(TestApp app)
{
    private static readonly (string, string) Shipping = ("kargo.md",
        "## Kargo ücreti\nKargo ücreti 79 TL'dir.\n## Mobilya kargo ücreti\nMobilyalarda kargo ücreti 300 TL'dir.\n");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Answer_carries_the_cited_sources()
    {
        var tenantId = await PanelClient.TenantWithAsync(app, Shipping);
        var model = new StubChat(new ChatReply("79 TL.", ["K1"]));

        var answer = await AskAsync(tenantId, model, "Kargo ücreti ne kadar?");

        Assert.True(answer.Answered);
        Assert.Equal("79 TL.", answer.Answer);
        var source = Assert.Single(answer.Sources);
        Assert.Equal(("kargo.md", model.Requests[0].Sources[0].Heading), (source.Document, source.Heading));
    }

    [Fact]
    public async Task Invented_source_ids_are_removed()
    {
        var tenantId = await PanelClient.TenantWithAsync(app, Shipping);

        var answer = await AskAsync(tenantId, new StubChat(new ChatReply("79 TL.", ["K99", "K1", "K1"])), "Kargo ücreti?");

        Assert.True(answer.Answered);
        Assert.Single(answer.Sources);
    }

    [Theory]
    [InlineData("Uydurma cevap.", "K99")]
    [InlineData("Uydurma cevap.", "kargo.md")]
    [InlineData("Kaynaksız cevap.", null)]
    [InlineData("", "K1")]
    public async Task Answers_without_a_real_source_become_not_found(string reply, string? sourceId)
    {
        var tenantId = await PanelClient.TenantWithAsync(app, Shipping);
        var model = new StubChat(new ChatReply(reply, sourceId is null ? [] : [sourceId]));

        var answer = await AskAsync(tenantId, model, "Kargo ücreti?");

        Assert.Single(model.Requests);
        Assert.Equal((false, ChatService.NotFoundAnswer), (answer.Answered, answer.Answer));
        Assert.Empty(answer.Sources);
    }

    [Fact]
    public async Task Model_is_not_called_without_sources()
    {
        var withoutDocuments = await PanelClient.TenantWithAsync(app);
        var withDocuments = await PanelClient.TenantWithAsync(app, Shipping);
        var model = new StubChat(new ChatReply("Uydurma", ["K1"]));

        var nothingUploaded = await AskAsync(withoutDocuments, model, "Kargo ücreti?");
        var unrelated = await AskAsync(withDocuments, model, "xyzzy qwerty");

        Assert.Empty(model.Requests);
        Assert.All([nothingUploaded, unrelated], a => Assert.Equal(ChatService.NotFoundAnswer, a.Answer));
    }

    [Fact]
    public async Task Follow_up_questions_use_a_short_history()
    {
        var tenantId = await PanelClient.TenantWithAsync(app, Shipping);
        var model = new StubChat(new ChatReply("Cevap", ["K1"]));

        var first = await AskAsync(tenantId, model, "Kargo ücreti 1");
        for (var i = 2; i <= 5; i++)
        {
            var next = await AskAsync(tenantId, model, $"Kargo ücreti {i}", first.ConversationId);
            Assert.Equal(first.ConversationId, next.ConversationId);
        }

        // Alone this finds nothing; the previous question supplies the topic.
        var followUp = await AskAsync(tenantId, model, "Peki ya xyzzy?", first.ConversationId);

        Assert.True(followUp.Answered);
        Assert.Equal(["Kargo ücreti 3", "Kargo ücreti 4", "Kargo ücreti 5"], model.Requests[^1].History.Select(h => h.Question));
    }

    [Fact]
    public async Task Conversations_of_another_tenant_or_invented_ids_are_ignored()
    {
        var a = await PanelClient.TenantWithAsync(app, Shipping);
        var b = await PanelClient.TenantWithAsync(app, Shipping);
        var model = new StubChat(new ChatReply("Cevap", ["K1"]));
        var conversationOfA = (await AskAsync(a, model, "A'nın özel kargo sorusu")).ConversationId;

        foreach (var foreignId in new[] { conversationOfA, Guid.NewGuid() })
        {
            var answer = await AskAsync(b, model, "Kargo ücreti?", foreignId);

            Assert.NotEqual(foreignId, answer.ConversationId);
            Assert.Empty(model.Requests[^1].History);
        }
    }

    [Fact]
    public async Task Questions_are_recorded_for_the_tenant()
    {
        var a = await PanelClient.TenantWithAsync(app, Shipping);
        var b = await PanelClient.TenantWithAsync(app);
        var model = new StubChat(new ChatReply("79 TL.", ["K1"]));
        await AskAsync(a, model, "Kargo ücreti?");
        await AskAsync(a, model, "xyzzy");

        Assert.Equal([("Kargo ücreti?", true), ("xyzzy", false)], await TurnsAsync(a));
        Assert.Empty(await TurnsAsync(b));
    }

    private async Task<List<(string, bool)>> TurnsAsync(Guid tenantId)
    {
        using var scope = app.ScopeFor(tenantId);
        var turns = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ChatTurns
            .OrderBy(t => t.CreatedAt).ToListAsync(Cancel);
        return turns.Select(t => (t.Question, t.Answered)).ToList();
    }

    private async Task<ChatAnswer> AskAsync(Guid tenantId, IChatProvider model, string question, Guid? conversationId = null)
    {
        using var scope = app.ScopeFor(tenantId);
        var services = scope.ServiceProvider;
        var chat = new ChatService(
            services.GetRequiredService<AppDbContext>(), services.GetRequiredService<CurrentTenant>(),
            services.GetRequiredService<SearchService>(), model,
            Options.Create(new ChatOptions()), NullLogger<ChatService>.Instance);
        return await chat.AskAsync(conversationId, question, Cancel);
    }

    private class StubChat(ChatReply reply) : IChatProvider
    {
        public List<ChatRequest> Requests { get; } = [];
        public string Model => "stub";

        public Task<ChatReply> AnswerAsync(ChatRequest request, CancellationToken cancel)
        {
            Requests.Add(request);
            return Task.FromResult(reply);
        }
    }
}
