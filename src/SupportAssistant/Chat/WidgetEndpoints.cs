using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupportAssistant.Accounts;
using SupportAssistant.Data;
using SupportAssistant.Llm;
using SupportAssistant.Search;

namespace SupportAssistant.Chat;

/// <summary>The public API that the widget calls from the websites of the businesses. Needs no login.</summary>
public static class WidgetEndpoints
{
    public record ChatMessage(Guid? ConversationId, string? Question);

    public static void MapWidgetEndpoints(this IEndpointRouteBuilder app)
    {
        var widget = app.MapGroup("/api/widget/{botId:guid}")
            .AddEndpointFilter<BotAccessFilter>()
            .AddEndpointFilter<LlmErrorFilter>();

        widget.MapGet("/", async (AppDbContext db, CurrentTenant current, CancellationToken cancel) =>
            Results.Ok(await db.Tenants
                .Where(t => t.Id == current.Id)
                .Select(t => new { t.BotName, t.WelcomeMessage })
                .SingleAsync(cancel)));

        // Browsers ask with OPTIONS first, whether another website may send JSON. BotAccessFilter answers.
        widget.MapMethods("/chat", [HttpMethods.Options], () => Results.NoContent());

        widget.MapPost("/chat", async (ChatMessage message, ChatService chat, CancellationToken cancel) =>
        {
            var question = message.Question?.Trim();
            if (string.IsNullOrEmpty(question) || question.Length > SearchEndpoints.MaxQuestionLength)
            {
                return Results.Problem($"Soru 1-{SearchEndpoints.MaxQuestionLength} karakter olmalı.", statusCode: 400);
            }

            return Results.Ok(await chat.AskAsync(message.ConversationId, question, cancel));
        }).WithMetadata(new RequestSizeLimitAttribute(16 * 1024));
    }
}
