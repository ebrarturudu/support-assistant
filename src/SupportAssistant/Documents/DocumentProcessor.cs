using Microsoft.EntityFrameworkCore;
using Pgvector;
using SupportAssistant.Data;
using SupportAssistant.Embeddings;
using SupportAssistant.Llm;

namespace SupportAssistant.Documents;

/// <summary>
/// Turns uploaded files into chunks with embeddings, one file at a time. The queue is the Documents
/// table itself, so work survives a restart. Assumes a single running instance of the app.
/// </summary>
public class DocumentProcessor(IServiceScopeFactory scopeFactory, ILogger<DocumentProcessor> logger)
    : BackgroundService
{
    public const int MaxAttempts = 3;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PauseAfterError = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PauseAfterQuota = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var pause = PollInterval;
            try
            {
                if (await ProcessNextAsync(stoppingToken))
                {
                    continue;
                }
            }
            catch (LlmQuotaExceededException)
            {
                logger.LogWarning("Document processing waits, because the daily limit of LLM calls is used up");
                pause = PauseAfterQuota;
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                // For example an outage of the database or the embedding service.
                // The document stays in the table and is tried again after a longer pause.
                logger.LogError(e, "Document processing failed");
                pause = PauseAfterError;
            }

            await Task.Delay(pause, stoppingToken);
        }
    }

    private async Task<bool> ProcessNextAsync(CancellationToken cancel)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var embeddings = scope.ServiceProvider.GetRequiredService<IEmbeddingProvider>();

        // Besides new documents this picks up
        // - "Processing": this loop is the only worker, so those were interrupted by a crash or restart;
        // - "Ready" with another embedding model: the configuration was changed.
        // The worker serves all tenants, therefore it is the one place that skips the tenant filter.
        var document = await db.Documents.IgnoreQueryFilters()
            .Where(d => d.Status == DocumentStatus.Pending
                || d.Status == DocumentStatus.Processing
                || (d.Status == DocumentStatus.Ready
                    && (d.EmbeddingModel != embeddings.Model || d.EmbeddingDimensions != embeddings.Dimensions)))
            .OrderBy(d => d.CreatedAt)
            .FirstOrDefaultAsync(cancel);
        if (document is null)
        {
            return false;
        }

        try
        {
            await ProcessAsync(document, db, embeddings, cancel);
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

    private async Task ProcessAsync(
        Document document, AppDbContext db, IEmbeddingProvider embeddings, CancellationToken cancel)
    {
        if (document.Attempts >= MaxAttempts)
        {
            // Stops a file that crashes the app from blocking the queue forever.
            document.Status = DocumentStatus.Failed;
            document.Error = "Belge işlenemedi. Silip tekrar yükleyin.";
            await db.SaveChangesAsync(cancel);
            return;
        }

        // Saved before the work starts, so an attempt that crashes the app is counted too.
        document.Status = DocumentStatus.Processing;
        document.Attempts++;
        await db.SaveChangesAsync(cancel);

        IReadOnlyList<TextChunk> chunks;
        try
        {
            chunks = Chunker.Split(TextExtractor.Extract(document.FileName, document.Content));
        }
        catch (UnreadableDocumentException e)
        {
            logger.LogWarning(e, "Document {DocumentId} cannot be read", document.Id);
            document.Status = DocumentStatus.Failed;
            document.Error = e.Message;
            await db.SaveChangesAsync(cancel);
            return;
        }

        // The heading often holds the word that people ask for, so it is embedded with the text.
        IReadOnlyList<float[]> vectors;
        try
        {
            vectors = await embeddings.EmbedAsync(chunks.Select(c => $"{c.Heading}\n{c.Text}".Trim()).ToList(), cancel);
        }
        catch (LlmQuotaExceededException)
        {
            // Not the fault of the document, so this does not count as an attempt.
            document.Status = DocumentStatus.Pending;
            document.Attempts--;
            await db.SaveChangesAsync(cancel);
            throw;
        }

        // One transaction: searches see either the old or the new chunks, never a mix.
        await using var transaction = await db.Database.BeginTransactionAsync(cancel);
        await db.Chunks.IgnoreQueryFilters().Where(c => c.DocumentId == document.Id).ExecuteDeleteAsync(cancel);
        db.Chunks.AddRange(chunks.Select((chunk, position) => new DocumentChunk
        {
            TenantId = document.TenantId,
            DocumentId = document.Id,
            Position = position,
            Heading = chunk.Heading,
            PageNumber = chunk.PageNumber,
            Text = chunk.Text,
            Embedding = new Vector(vectors[position])
        }));
        document.Status = DocumentStatus.Ready;
        document.Attempts = 0;
        document.EmbeddingModel = embeddings.Model;
        document.EmbeddingDimensions = embeddings.Dimensions;
        await db.SaveChangesAsync(cancel);
        await transaction.CommitAsync(cancel);
    }
}
