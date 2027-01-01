using System.Net;
using SupportAssistant.Accounts;
using SupportAssistant.Chat;
using SupportAssistant.Demo;
using SupportAssistant.Embeddings;
using SupportAssistant.Search;

namespace SupportAssistant.Evaluation;

public record QuestionResult(
    EvaluationQuestion Question, IReadOnlyDictionary<SearchMode, int?> Ranks, double? BestSimilarity, ChatAnswer Answer)
{
    public bool HasExpectedText => Question.Expected is { } expected && AnswerCheck.Contains(Answer.Answer, expected);
    public bool CitesRightDocument => Answer.Sources.Any(s => s.Document == Question.Document);
}

/// <summary>Asks every question with the same services that the app uses and records what happens.</summary>
public class Evaluator(IServiceScopeFactory scopeFactory, IEmbeddingProvider embeddings)
{
    public const int SearchDepth = 5;
    private const int MaxRetries = 4;
    private static readonly TimeSpan RetryPause = TimeSpan.FromSeconds(20);

    private readonly CachingEmbeddingProvider cachedEmbeddings = new(embeddings);

    public async Task<List<QuestionResult>> RunAsync(IReadOnlyList<EvaluationQuestion> questions, CancellationToken cancel)
    {
        var results = new List<QuestionResult>();
        foreach (var question in questions)
        {
            results.Add(await RetryWhenBusyAsync(() => AskAsync(question, cancel), cancel));
        }

        return results;
    }

    private async Task<QuestionResult> AskAsync(EvaluationQuestion question, CancellationToken cancel)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentTenant>().Use(DemoSeeder.TenantId);
        var search = ActivatorUtilities.CreateInstance<SearchService>(scope.ServiceProvider, cachedEmbeddings);

        var ranks = new Dictionary<SearchMode, int?>();
        double? bestSimilarity = null;
        foreach (var mode in Enum.GetValues<SearchMode>())
        {
            var found = await search.SearchAsync(question.Question, mode, SearchDepth, cancel);
            var index = found.ToList().FindIndex(r => r.DocumentName == question.Document && r.Heading == question.Heading);
            ranks[mode] = index < 0 ? null : index + 1;
            bestSimilarity = mode == SearchMode.Hybrid ? found.Max(r => r.Similarity) : bestSimilarity;
        }

        // Every question is a new conversation, so no answer influences the next one.
        var chat = ActivatorUtilities.CreateInstance<ChatService>(scope.ServiceProvider, search);
        return new QuestionResult(question, ranks, bestSimilarity, await chat.AskAsync(null, question.Question, cancel));
    }

    /// <summary>Free plans often allow only a few requests per minute. Other errors stop the evaluation.</summary>
    private static async Task<T> RetryWhenBusyAsync<T>(Func<Task<T>> action, CancellationToken cancel)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await action();
            }
            catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.TooManyRequests && attempt <= MaxRetries)
            {
                await Task.Delay(RetryPause, cancel);
            }
        }
    }
}
