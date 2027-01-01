using NpgsqlTypes;
using Pgvector;

namespace SupportAssistant.Data;

/// <summary>A searchable piece of a document, with what is needed to cite it.</summary>
public class DocumentChunk
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    // Repeated from the document so that searches can filter by tenant without a join.
    public Guid TenantId { get; init; }
    public Guid DocumentId { get; init; }
    public Document? Document { get; init; }

    public int Position { get; init; }
    public string? Heading { get; init; }
    public int? PageNumber { get; init; }
    public required string Text { get; init; }

    // Null only for chunks from before embeddings existed; those documents are processed again.
    public Vector? Embedding { get; init; }

    // Filled by PostgreSQL, see AppDbContext.
    public NpgsqlTsVector SearchVector { get; private set; } = null!;
}
