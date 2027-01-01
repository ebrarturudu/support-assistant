namespace SupportAssistant.Data;

/// <summary>A business that uses the product. Every document belongs to exactly one tenant.</summary>
public class Tenant
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; set; }

    // Visible in the page source of the website, therefore separate from the internal id.
    public Guid PublicId { get; set; } = Guid.NewGuid();

    public string BotName { get; set; } = "Destek Asistanı";
    public string WelcomeMessage { get; set; } = "Merhaba! Size nasıl yardımcı olabilirim?";

    // Websites that may show the bot, for example "https://www.mavi-raf.example".
    public List<string> AllowedOrigins { get; set; } = [];

    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}
