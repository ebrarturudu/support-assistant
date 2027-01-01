namespace SupportAssistant.Data;

/// <summary>One question with its answer. Holds no IP address or other data about the visitor.</summary>
public class ChatTurn
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid ConversationId { get; init; }
    public required string Question { get; init; }
    public required string Answer { get; init; }
    public bool Answered { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}
