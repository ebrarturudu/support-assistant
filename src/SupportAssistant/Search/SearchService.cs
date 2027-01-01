using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using SupportAssistant.Data;
using SupportAssistant.Embeddings;

namespace SupportAssistant.Search;

public enum SearchMode
{
    Hybrid,
    Vector,
    Text
}

/// <param name="Similarity">Cosine similarity to the question. Null if it was not compared by vector.</param>
public record SearchResult(
    Guid ChunkId, Guid DocumentId, string DocumentName, string? Heading, int? PageNumber, string Text,
    double Score, double? Similarity);

/// <summary>Finds the chunks of the current tenant that fit a question best.</summary>
public partial class SearchService(AppDbContext db, IEmbeddingProvider embeddings)
{
    // Equal scores are ordered by file name and position, so the same documents always give the same answer.
    // Each method delivers more candidates than needed, so that the fusion has something to compare.
    private const int CandidateCount = 20;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public async Task<IReadOnlyList<SearchResult>> SearchAsync(
        string question, SearchMode mode, int count, CancellationToken cancel)
    {
        var rankings = new List<IReadOnlyList<Guid>>();
        Vector? vector = null;
        if (mode is SearchMode.Vector or SearchMode.Hybrid)
        {
            vector = new Vector((await embeddings.EmbedAsync([question], cancel))[0]);
            rankings.Add(await VectorSearchAsync(vector, cancel));
        }

        if (mode is SearchMode.Text or SearchMode.Hybrid)
        {
            rankings.Add(await TextSearchAsync(question, cancel));
        }

        var best = RankFusion.Combine(rankings).Take(count).ToList();
        var ids = best.Select(b => b.Id).ToList();
        var results = await db.Chunks
            .Where(c => ids.Contains(c.Id))
            .Select(c => new SearchResult(c.Id, c.DocumentId, c.Document!.FileName, c.Heading, c.PageNumber, c.Text, 0,
                vector != null
                    && c.Document.EmbeddingModel == embeddings.Model
                    && c.Document.EmbeddingDimensions == embeddings.Dimensions
                    ? 1 - c.Embedding!.CosineDistance(vector)
                    : null))
            .ToDictionaryAsync(r => r.ChunkId, cancel);

        // A chunk can be missing here if its document was deleted in the meantime.
        return best.Where(b => results.ContainsKey(b.Id)).Select(b => results[b.Id] with { Score = b.Score }).ToList();
    }

    private async Task<List<Guid>> VectorSearchAsync(Vector vector, CancellationToken cancel)
    {
        // Compares with every chunk of the tenant. With at most 100 documents this is quick and exact,
        // while an approximate index (HNSW) could miss results once the tenant filter is applied.
        return await db.Chunks
            .Where(c => c.Document!.EmbeddingModel == embeddings.Model
                && c.Document.EmbeddingDimensions == embeddings.Dimensions)
            .OrderBy(c => c.Embedding!.CosineDistance(vector))
            .ThenBy(c => c.Document!.FileName).ThenBy(c => c.DocumentId).ThenBy(c => c.Position)
            .Select(c => c.Id)
            .Take(CandidateCount)
            .ToListAsync(cancel);
    }

    private async Task<List<Guid>> TextSearchAsync(string question, CancellationToken cancel)
    {
        var query = ToTextQuery(question);
        if (query.Length == 0)
        {
            return [];
        }

        return await db.Chunks
            .Where(c => c.SearchVector.Matches(EF.Functions.ToTsQuery("turkish", query)))
            .OrderByDescending(c => c.SearchVector.Rank(EF.Functions.ToTsQuery("turkish", query)))
            .ThenBy(c => c.Document!.FileName).ThenBy(c => c.DocumentId).ThenBy(c => c.Position)
            .Select(c => c.Id)
            .Take(CandidateCount)
            .ToListAsync(cancel);
    }

    /// <summary>
    /// Joins the words with OR: a question always has words that the document does not contain,
    /// and the ranking already prefers chunks with more matches. Only letters and digits are kept,
    /// so the visitor cannot use (or break) the query syntax.
    /// </summary>
    internal static string ToTextQuery(string question)
    {
        // Both spellings, because PostgreSQL lowercases "I" to "i" and Turkish to "ı".
        var words = Word().Matches(question + " " + question.ToLower(Turkish)).Select(m => m.Value).Distinct();
        return string.Join(" | ", words);
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}
