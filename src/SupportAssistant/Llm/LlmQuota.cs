using Microsoft.EntityFrameworkCore;
using SupportAssistant.Data;

namespace SupportAssistant.Llm;

/// <summary>Counts paid calls of the whole app per day (UTC). Kept in the database, so a restart does not reset it.</summary>
public class LlmQuota(AppDbContext db, IConfiguration configuration)
{
    public async Task UseOneCallAsync(CancellationToken cancel)
    {
        var limit = configuration.GetValue("Llm:DailyCallLimit", 200);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Check and increment are a single statement. With a separate check,
        // simultaneous requests could all pass it and exceed the limit.
        var counted = limit <= 0 ? 0 : await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "DailyUsage" ("Day", "Calls") VALUES ({today}, 1)
            ON CONFLICT ("Day") DO UPDATE SET "Calls" = "DailyUsage"."Calls" + 1
            WHERE "DailyUsage"."Calls" < {limit}
            """, cancel);
        if (counted == 0)
        {
            throw new LlmQuotaExceededException();
        }
    }
}

/// <summary>
/// Sits inside the HTTP clients of the real providers, so every request that can cost money is counted,
/// no matter which feature sends it. The Fake providers send none and are not counted.
/// </summary>
public class LlmQuotaHandler(IServiceScopeFactory scopeFactory) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        // HttpClient keeps handlers for minutes, a database context must only live for one operation.
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<LlmQuota>().UseOneCallAsync(cancel);
        }

        return await base.SendAsync(request, cancel);
    }
}
