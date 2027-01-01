using Microsoft.EntityFrameworkCore;
using SupportAssistant.Accounts;
using SupportAssistant.Data;

namespace SupportAssistant.Panel;

/// <summary>Bot settings and the questions of visitors, for the logged-in business.</summary>
public static class PanelEndpoints
{
    private const int MaxOrigins = 20;
    private const int QuestionCount = 50;

    public record BotSettings(string? BotName, string? WelcomeMessage, List<string>? AllowedOrigins);

    public static void MapPanelEndpoints(this IEndpointRouteBuilder app)
    {
        var panel = app.MapGroup("/api/panel").RequireAuthorization().AddEndpointFilter<CsrfFilter>();

        panel.MapGet("/bot", async (AppDbContext db, CurrentTenant current, CancellationToken cancel) =>
            Results.Ok(await db.Tenants
                .Where(t => t.Id == current.Id)
                .Select(t => new { t.PublicId, t.BotName, t.WelcomeMessage, t.AllowedOrigins })
                .SingleAsync(cancel)));

        panel.MapPut("/bot", SaveBotAsync);

        panel.MapGet("/questions", async (AppDbContext db, CancellationToken cancel, bool unanswered = false) =>
            Results.Ok(await db.ChatTurns
                .Where(t => !unanswered || !t.Answered)
                .OrderByDescending(t => t.CreatedAt)
                .Take(QuestionCount)
                .Select(t => new { t.Question, t.Answer, t.Answered, t.CreatedAt })
                .ToListAsync(cancel)));
    }

    private static async Task<IResult> SaveBotAsync(
        BotSettings settings, AppDbContext db, CurrentTenant current, CancellationToken cancel)
    {
        var botName = settings.BotName?.Trim() ?? "";
        var welcomeMessage = settings.WelcomeMessage?.Trim() ?? "";
        if (botName.Length is 0 or > 60 || welcomeMessage.Length is 0 or > 300)
        {
            return Results.Problem("Bot adı 1-60, karşılama mesajı 1-300 karakter olmalı.", statusCode: 400);
        }

        var origins = new List<string>();
        foreach (var address in (settings.AllowedOrigins ?? []).Where(a => !string.IsNullOrWhiteSpace(a)))
        {
            if (ToOrigin(address) is not { } origin)
            {
                return Results.Problem($"Geçerli bir site adresi değil: {address}. Örnek: https://www.siteniz.com", statusCode: 400);
            }

            origins.Add(origin);
        }

        if (origins.Count > MaxOrigins)
        {
            return Results.Problem($"En çok {MaxOrigins} site eklenebilir.", statusCode: 400);
        }

        var tenant = await db.Tenants.SingleAsync(t => t.Id == current.Id, cancel);
        tenant.BotName = botName;
        tenant.WelcomeMessage = welcomeMessage;
        tenant.AllowedOrigins = origins.Distinct().ToList();
        await db.SaveChangesAsync(cancel);
        return Results.Ok(new { tenant.AllowedOrigins });
    }

    /// <summary>
    /// Reduces an address to the form that browsers send in the Origin header: no path, lowercase,
    /// international names in ASCII ("https://çiçek.example/" becomes "https://xn--iek-1lab.example").
    /// </summary>
    internal static string? ToOrigin(string address)
    {
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            return null;
        }

        return $"{uri.Scheme}://{uri.IdnHost.ToLowerInvariant()}{(uri.IsDefaultPort ? "" : $":{uri.Port}")}";
    }
}
