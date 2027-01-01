using Microsoft.EntityFrameworkCore;

namespace SupportAssistant.Data;

/// <summary>Deletes questions and answers after 30 days, as the widget promises its visitors.</summary>
public class ChatCleanup(IServiceScopeFactory scopeFactory, ILogger<ChatCleanup> logger) : BackgroundService
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Runs right after the start as well, so frequent restarts cannot postpone the cleanup forever.
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DeleteOldTurnsAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "Deleting old questions failed; trying again in an hour");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }

    public async Task<int> DeleteOldTurnsAsync(CancellationToken cancel)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var limit = DateTime.UtcNow - MaxAge;
        // The rule applies to every tenant, so this skips the tenant filter like DocumentProcessor does.
        return await db.ChatTurns.IgnoreQueryFilters().Where(t => t.CreatedAt < limit).ExecuteDeleteAsync(cancel);
    }
}
