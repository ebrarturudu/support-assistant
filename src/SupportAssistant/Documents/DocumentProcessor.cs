using Microsoft.EntityFrameworkCore;
using SupportAssistant.Data;

namespace SupportAssistant.Documents;

/// <summary>
/// Turns uploaded files into chunks, one at a time. The queue is the Documents table itself,
/// so work survives a restart. Assumes a single running instance of the app.
/// </summary>
public class DocumentProcessor(IServiceScopeFactory scopeFactory, ILogger<DocumentProcessor> logger)
    : BackgroundService
{
    public const int MaxAttempts = 3;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await ProcessNextAsync(stoppingToken))
                {
                    continue;
                }
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                // For example a database outage. The document stays in the table and is tried again.
                logger.LogError(e, "Document processing failed");
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task<bool> ProcessNextAsync(CancellationToken cancel)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // "Processing" is included on purpose: this loop is the only worker, so a document
        // that is already in that state was interrupted by a crash or a restart.
        // The worker serves all tenants, therefore it is the one place that skips the tenant filter.
        var document = await db.Documents.IgnoreQueryFilters()
            .Where(d => d.Status == DocumentStatus.Pending || d.Status == DocumentStatus.Processing)
            .OrderBy(d => d.CreatedAt)
            .FirstOrDefaultAsync(cancel);
        if (document is null)
        {
            return false;
        }

        try
        {
            if (document.Attempts >= MaxAttempts)
            {
                // Stops a file that crashes the app from blocking the queue forever.
                document.Status = DocumentStatus.Failed;
                document.Error = "Belge işlenemedi. Silip tekrar yükleyin.";
                await db.SaveChangesAsync(cancel);
                return true;
            }

            // Saved before the work starts, so an attempt that crashes the app is counted too.
            document.Status = DocumentStatus.Processing;
            document.Attempts++;
            await db.SaveChangesAsync(cancel);

            try
            {
                var chunks = Chunker.Split(TextExtractor.Extract(document.FileName, document.Content));
                db.Chunks.AddRange(chunks.Select((chunk, position) => new DocumentChunk
                {
                    TenantId = document.TenantId,
                    DocumentId = document.Id,
                    Position = position,
                    Heading = chunk.Heading,
                    PageNumber = chunk.PageNumber,
                    Text = chunk.Text
                }));
                document.Status = DocumentStatus.Ready;
            }
            catch (UnreadableDocumentException e)
            {
                logger.LogWarning(e, "Document {DocumentId} cannot be read", document.Id);
                document.Status = DocumentStatus.Failed;
                document.Error = e.Message;
            }

            // Chunks and status are written in one transaction.
            await db.SaveChangesAsync(cancel);
        }
        catch (DbUpdateException) when (!cancel.IsCancellationRequested)
        {
            var exists = await db.Documents.IgnoreQueryFilters().AnyAsync(d => d.Id == document.Id, cancel);
            if (exists)
            {
                throw;
            }

            logger.LogInformation("Document {DocumentId} was deleted while it was processed", document.Id);
        }

        return true;
    }
}
