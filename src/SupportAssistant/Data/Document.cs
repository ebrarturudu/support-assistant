namespace SupportAssistant.Data;

public enum DocumentStatus
{
    Pending,
    Processing,
    Ready,
    Failed
}

public class Document
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public required string FileName { get; init; }

    // Kept in the database so that files and their records are backed up and deleted together.
    public required byte[] Content { get; init; }
    public int SizeBytes { get; init; }

    public DocumentStatus Status { get; set; } = DocumentStatus.Pending;
    public string? Error { get; set; }
    public int Attempts { get; set; }

    // Which model produced the vectors of the chunks. Null until the document was processed.
    public string? EmbeddingModel { get; set; }
    public int? EmbeddingDimensions { get; set; }

    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}
