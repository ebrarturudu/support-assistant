using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SupportAssistant.Accounts;
using SupportAssistant.Data;
using SupportAssistant.Search;

namespace SupportAssistant.Chat;

public record AnswerSource(string Document, string? Heading, int? PageNumber, string Text);

public record ChatAnswer(Guid ConversationId, string Answer, bool Answered, IReadOnlyList<AnswerSource> Sources);

/// <summary>Answers a question of a visitor from the documents of the current tenant.</summary>
public class ChatService(
    AppDbContext db,
    CurrentTenant tenant,
    SearchService search,
    IChatProvider chat,
    IOptions<ChatOptions> options,
    ILogger<ChatService> logger)
{
    public const string NotFoundAnswer = "Bu bilgiyi belgelerde bulamadım.";
    public const int HistoryLength = 3;
    private const int SourceCount = 5;

    public async Task<ChatAnswer> AskAsync(Guid? conversationId, string question, CancellationToken cancel)
    {
        var history = await db.ChatTurns
            .Where(t => t.ConversationId == conversationId)
            .OrderByDescending(t => t.CreatedAt)
            .Take(HistoryLength)
            .ToListAsync(cancel);
        history.Reverse();

        // Ids are only accepted if they exist for this tenant. The random id is the only key
        // to a conversation, so clients must not be able to choose it.
        var id = history.Count > 0 ? conversationId!.Value : Guid.NewGuid();

        // "And for furniture?" cannot be searched alone, the previous question adds the topic.
        var searchText = history.Count > 0 ? $"{history[^1].Question} {question}" : question;
        var chunks = (await search.SearchAsync(searchText, SearchMode.Hybrid, SourceCount, cancel))
            .Where(c => c.Similarity is null || c.Similarity >= options.Value.MinSimilarity)
            .ToList();

        // Without sources any answer would be invented, so the model is not even called.
        var (answer, sources) = chunks.Count == 0 ? ("", []) : await AskModelAsync(question, chunks, history, cancel);
        var answered = sources.Count > 0;
        answer = answered ? answer : NotFoundAnswer;

        db.ChatTurns.Add(new ChatTurn
        {
            TenantId = tenant.Id!.Value,
            ConversationId = id,
            Question = question,
            Answer = answer,
            Answered = answered
        });
        await db.SaveChangesAsync(cancel);
        return new ChatAnswer(id, answer, answered, sources);
    }

    private async Task<(string Answer, IReadOnlyList<AnswerSource> Sources)> AskModelAsync(
        string question, List<SearchResult> chunks, List<ChatTurn> history, CancellationToken cancel)
    {
        var byId = chunks.Select((chunk, index) => (Id: $"K{index + 1}", Chunk: chunk)).ToDictionary(x => x.Id, x => x.Chunk);
        var reply = await chat.AnswerAsync(new ChatRequest(
            question,
            byId.Select(x => new ChatSource(x.Key, x.Value.DocumentName, x.Value.Heading, x.Value.Text)).ToList(),
            history.Select(t => new ChatHistoryEntry(t.Question, t.Answer)).ToList()), cancel);

        // Never trust the ids from the model: only chunks that were really given to it count as sources.
        var cited = reply.SourceIds.Distinct().ToList();
        var valid = cited.Where(byId.ContainsKey).ToList();
        if (valid.Count < cited.Count)
        {
            logger.LogWarning("The model cited {Count} sources that it was not given", cited.Count - valid.Count);
        }

        // An answer without a real source cannot be checked by the visitor, so it is treated as not found.
        return reply.Answer == "" || valid.Count == 0
            ? ("", [])
            : (reply.Answer, valid.Select(x => byId[x])
                .Select(c => new AnswerSource(c.DocumentName, c.Heading, c.PageNumber, c.Text)).ToList());
    }
}
