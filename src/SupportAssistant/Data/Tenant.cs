namespace SupportAssistant.Data;

/// <summary>A business that uses the product. Every document belongs to exactly one tenant.</summary>
public class Tenant
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}
