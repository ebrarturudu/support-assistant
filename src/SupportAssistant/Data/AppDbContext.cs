using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SupportAssistant.Accounts;

namespace SupportAssistant.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options, CurrentTenant currentTenant)
    : IdentityUserContext<AppUser>(options), IDataProtectionKeyContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentChunk> Chunks => Set<DocumentChunk>();
    public DbSet<ChatTurn> ChatTurns => Set<ChatTurn>();
    public DbSet<DailyUsage> DailyUsage => Set<DailyUsage>();

    // Keys that encrypt the login cookie. Without them every redeploy would log everyone out.
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    private Guid? TenantId => currentTenant.Id;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Declared in the model so that the migration enables pgvector on every new database.
        modelBuilder.HasPostgresExtension("vector");

        modelBuilder.Entity<Tenant>(tenant =>
        {
            tenant.Property(t => t.Name).HasMaxLength(100);
            // The defaults are for tenants from before these columns existed.
            tenant.Property(t => t.PublicId).HasDefaultValueSql("gen_random_uuid()");
            tenant.HasIndex(t => t.PublicId).IsUnique();
            tenant.Property(t => t.AllowedOrigins).HasDefaultValueSql("'{}'");
            tenant.Property(t => t.BotName).HasMaxLength(60).HasDefaultValue("Destek Asistanı");
            tenant.Property(t => t.WelcomeMessage).HasMaxLength(300).HasDefaultValue("Merhaba! Size nasıl yardımcı olabilirim?");
        });

        modelBuilder.Entity<DailyUsage>().HasKey(u => u.Day);

        // Tenant filters live here, not in each query, so a forgotten Where cannot leak data.
        // Without a logged-in tenant TenantId is null and nothing matches.
        modelBuilder.Entity<Document>(document =>
        {
            document.HasQueryFilter(d => d.TenantId == TenantId);
            document.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId);
            document.Property(d => d.FileName).HasMaxLength(200);
            document.Property(d => d.EmbeddingModel).HasMaxLength(200);
            document.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
            document.HasIndex(d => new { d.Status, d.CreatedAt });
        });

        modelBuilder.Entity<DocumentChunk>(chunk =>
        {
            chunk.HasQueryFilter(c => c.TenantId == TenantId);
            chunk.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId);
            chunk.HasIndex(c => new { c.DocumentId, c.Position }).IsUnique();

            // Indexed with both lowercase forms of "I": PostgreSQL alone turns "IŞIK" into "işik",
            // which "ışık" would not find. The second half uses the Turkish rule instead.
            const string text = """coalesce("Heading", '') || ' ' || "Text" """;
            chunk.Property(c => c.SearchVector).HasComputedColumnSql(
                $"to_tsvector('turkish', {text}) || to_tsvector('turkish', translate({text}, 'Iİ', 'ıi'))",
                stored: true);
            chunk.HasIndex(c => c.SearchVector).HasMethod("GIN");

            // No fixed size, because it depends on the configured embedding model.
            chunk.Property(c => c.Embedding).HasColumnType("vector");
        });

        modelBuilder.Entity<ChatTurn>(turn =>
        {
            turn.HasQueryFilter(t => t.TenantId == TenantId);
            turn.HasOne<Tenant>().WithMany().HasForeignKey(t => t.TenantId);
            turn.HasIndex(t => new { t.ConversationId, t.CreatedAt });
            turn.HasIndex(t => new { t.TenantId, t.CreatedAt });
        });
    }
}
