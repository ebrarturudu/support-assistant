using Microsoft.EntityFrameworkCore;
using SupportAssistant.Accounts;
using SupportAssistant.Data;

namespace SupportAssistant.Demo;

/// <summary>Creates the imaginary shop "Mavi Raf" and keeps its documents equal to demo-veri/mavi-raf.</summary>
public class DemoSeeder(AppDbContext db, CurrentTenant currentTenant)
{
    // Fixed, so that the demo page can refer to it.
    public static readonly Guid TenantId = Guid.Parse("00000000-0000-7000-8000-000000000001");
    public static readonly Guid PublicId = Guid.Parse("00000000-0000-4000-8000-000000000001");

    public async Task SeedAsync()
    {
        currentTenant.Use(TenantId);
        var tenant = await db.Tenants.SingleOrDefaultAsync(t => t.Id == TenantId);
        if (tenant is null)
        {
            tenant = new Tenant { Id = TenantId, Name = "Mavi Raf" };
            db.Tenants.Add(tenant);
        }

        tenant.PublicId = PublicId;
        tenant.BotName = "Mavi Raf Asistanı";

        var existing = await db.Documents.ToListAsync();
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "demo-veri", "mavi-raf"))
            .ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes);

        // Unchanged files are left alone, so a restart does not cause new embedding calls.
        // Failed ones are added again, for example after an outage of the embedding service.
        var unchanged = existing
            .Where(d => d.Status != DocumentStatus.Failed
                && files.TryGetValue(d.FileName, out var content) && content.SequenceEqual(d.Content))
            .ToList();
        db.Documents.RemoveRange(existing.Except(unchanged));
        db.Documents.AddRange(files
            .Where(file => unchanged.All(d => d.FileName != file.Key))
            .Select(file => new Document
            {
                TenantId = TenantId,
                FileName = file.Key,
                Content = file.Value,
                SizeBytes = file.Value.Length
            }));
        await db.SaveChangesAsync();
    }
}
