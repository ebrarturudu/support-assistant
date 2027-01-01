using SupportAssistant.Llm;

namespace SupportAssistant.Search;

public static class SearchEndpoints
{
    public const int MaxQuestionLength = 500;

    /// <summary>Lets a business check in the panel what the bot would find for a question.</summary>
    public static void MapSearchEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/search", async (string? q, SearchMode? mode, SearchService search, CancellationToken cancel) =>
        {
            if (string.IsNullOrWhiteSpace(q) || q.Length > MaxQuestionLength)
            {
                return Results.Problem($"Soru 1-{MaxQuestionLength} karakter olmalı.", statusCode: 400);
            }

            return Results.Ok(await search.SearchAsync(q, mode ?? SearchMode.Hybrid, 5, cancel));
        }).RequireAuthorization().AddEndpointFilter<LlmErrorFilter>();
    }
}
