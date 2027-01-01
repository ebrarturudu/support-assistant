using Microsoft.EntityFrameworkCore;
using SupportAssistant.Chat;
using SupportAssistant.Data;
using SupportAssistant.Demo;
using SupportAssistant.Documents;
using SupportAssistant.Embeddings;
using SupportAssistant.Llm;
using SupportAssistant.Search;

namespace SupportAssistant;

public static class AssistantSetup
{
    /// <summary>Documents, search and answers. Shared by the web app and the evaluation, so both measure the same thing.</summary>
    public static void AddAssistant(this IServiceCollection services, IConfiguration configuration, string connectionString)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));
        services.AddScoped<LlmQuota>();
        services.AddTransient<LlmQuotaHandler>();
        services.AddEmbeddings(configuration);
        services.AddChat(configuration);
        services.AddScoped<SearchService>();
        services.AddScoped<DemoSeeder>();
        services.AddHostedService<DocumentProcessor>();
    }
}
