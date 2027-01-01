using Microsoft.EntityFrameworkCore;

namespace SupportAssistant.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Declared in the model so that the migration enables pgvector on every new database.
        modelBuilder.HasPostgresExtension("vector");
    }
}
