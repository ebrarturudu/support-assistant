using System.Net.Http.Headers;

namespace SupportAssistant.Embeddings;

public class EmbeddingOptions
{
    public string Provider { get; set; } = "Fake";
    public string BaseUrl { get; set; } = "";
    public string Model { get; set; } = "";
    public int Dimensions { get; set; }
    public string ApiKey { get; set; } = "";
}

public static class EmbeddingSetup
{
    public static void AddEmbeddings(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Embedding");
        var provider = section["Provider"] ?? "Fake";

        if (provider == "Fake")
        {
            services.AddSingleton<IEmbeddingProvider, FakeEmbeddingProvider>();
            return;
        }

        if (provider != "OpenAiCompatible")
        {
            throw new InvalidOperationException($"Unknown Embedding:Provider '{provider}'.");
        }

        // Checked at startup: a missing setting should not first show up as a failed document.
        var options = section.Get<EmbeddingOptions>()!;
        if (options.Model == "" || options.Dimensions <= 0 || !Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("Embedding needs BaseUrl, Model and Dimensions when Provider is OpenAiCompatible.");
        }

        services.Configure<EmbeddingOptions>(section);
        services.AddHttpClient<IEmbeddingProvider, OpenAiCompatibleEmbeddingProvider>(http =>
        {
            // Without the final slash, HttpClient would drop the last part of the address (usually "v1").
            http.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            http.Timeout = TimeSpan.FromSeconds(30);
            if (options.ApiKey != "")
            {
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
            }
        });
    }
}
