using System.Net.Http.Headers;

namespace SupportAssistant.Llm;

public static class LlmHttpClient
{
    /// <summary>Registers a provider that talks to an OpenAI compatible service, including the daily limit.</summary>
    public static void AddLlmHttpClient<TInterface, TProvider>(
        this IServiceCollection services, string baseUrl, string apiKey, TimeSpan timeout)
        where TInterface : class
        where TProvider : class, TInterface
    {
        services.AddHttpClient<TInterface, TProvider>(http =>
            {
                // Without the final slash, HttpClient would drop the last part of the address (usually "v1").
                http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
                http.Timeout = timeout;
                if (apiKey != "")
                {
                    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                }
            })
            .AddHttpMessageHandler<LlmQuotaHandler>();
    }
}
