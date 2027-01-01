using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using SupportAssistant.Accounts;
using SupportAssistant.Chat;
using SupportAssistant.Data;
using SupportAssistant.Demo;
using SupportAssistant.Documents;
using SupportAssistant.Embeddings;

namespace SupportAssistant.Evaluation;

/// <summary>
/// "evaluate FOLDER": measures search and answers with FOLDER/sorular.json and writes a report to FOLDER/raporlar.
/// Uses its own database, so that it neither changes real data nor depends on it.
/// </summary>
public static class EvaluationCommand
{
    public static async Task<int> RunAsync(string[] args, TextWriter output)
    {
        var folder = args[1];
        var builder = Host.CreateApplicationBuilder(args[2..]);
        // Only warnings: the result should not disappear between log lines.
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        var connection = new NpgsqlConnectionStringBuilder(builder.Configuration.GetConnectionString("Default"));
        connection.Database += "_evaluation";
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<CurrentTenant>();
        builder.Services.AddAssistant(builder.Configuration, connection.ConnectionString);
        using var host = builder.Build();

        var questions = JsonSerializer.Deserialize<List<EvaluationQuestion>>(
            await File.ReadAllTextAsync(Path.Combine(folder, "sorular.json")), JsonSerializerOptions.Web)!;
        var embeddings = host.Services.GetRequiredService<IEmbeddingProvider>();
        var chat = host.Services.GetRequiredService<IChatProvider>();
        if (!await MayCallPaidServicesAsync(embeddings, chat, questions.Count, builder.Configuration, output))
        {
            return 1;
        }

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.EnsureDeletedAsync();
            await db.Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<DemoSeeder>().SeedAsync();
        }

        // Starts the normal background worker, which processes the demo documents.
        await host.StartAsync();
        await WaitForDocumentsAsync(host.Services);
        var results = await ActivatorUtilities.CreateInstance<Evaluator>(host.Services).RunAsync(questions, CancellationToken.None);
        await host.StopAsync();

        var time = DateTime.UtcNow;
        var report = EvaluationReport.Write(
            time, results, embeddings, chat, host.Services.GetRequiredService<IOptions<ChatOptions>>().Value);
        var isFake = embeddings is FakeEmbeddingProvider || chat is FakeChatProvider;
        var path = Path.Combine(folder, "raporlar",
            $"{time.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture)}-{(isFake ? "fake" : "gercek")}.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, report);

        await output.WriteLineAsync(report[..report.IndexOf("## Soru soru", StringComparison.Ordinal)]);
        await output.WriteLineAsync($"Rapor: {path}");
        return 0;
    }

    private static async Task<bool> MayCallPaidServicesAsync(
        IEmbeddingProvider embeddings, IChatProvider chat, int questions, IConfiguration configuration, TextWriter output)
    {
        var documents = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "demo-veri", "mavi-raf")).Length;
        var embeddingCalls = embeddings is FakeEmbeddingProvider ? 0 : documents + questions;
        var chatCalls = chat is FakeChatProvider ? 0 : questions;
        if (embeddingCalls + chatCalls == 0 || configuration.GetValue("Evaluation:Confirm", false))
        {
            return true;
        }

        await output.WriteLineAsync(
            $"""
            Gerçek model ayarlı, bu çalışma ücretli olabilir.
            Yaklaşık çağrı sayısı: en çok {embeddingCalls} embedding ({embeddings.Model}) ve {chatCalls} sohbet ({chat.Model}).
            Başlatmak için: docker compose run --rm -e Evaluation__Confirm=true evaluation
            """);
        return false;
    }

    private static async Task WaitForDocumentsAsync(IServiceProvider services)
    {
        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (true)
        {
            using var scope = services.CreateScope();
            scope.ServiceProvider.GetRequiredService<CurrentTenant>().Use(DemoSeeder.TenantId);
            var documents = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Documents
                .Select(d => d.Status).ToListAsync();
            if (documents.All(status => status == DocumentStatus.Ready))
            {
                return;
            }

            if (documents.Contains(DocumentStatus.Failed) || DateTime.UtcNow > deadline)
            {
                throw new InvalidOperationException("Demo belgeleri işlenemedi. Embedding ayarlarını ve yukarıdaki hatayı kontrol edin.");
            }

            await Task.Delay(500);
        }
    }
}
