using SupportAssistant.Llm;

namespace SupportAssistant.Chat;

public class ChatOptions
{
    public string Provider { get; set; } = "Fake";
    public string BaseUrl { get; set; } = "";
    public string Model { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public int MaxOutputTokens { get; set; } = 500;
    public string MaxTokensParameter { get; set; } = "max_completion_tokens";

    /// <summary>
    /// Chunks below this cosine similarity are not shown to the model. Deliberately low: it only stops
    /// clearly unrelated questions, the model itself decides about the rest. Depends on the embedding model.
    /// </summary>
    public double MinSimilarity { get; set; } = 0.15;
}

public static class ChatSetup
{
    public static void AddChat(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Chat");
        var options = section.Get<ChatOptions>() ?? new ChatOptions();
        services.Configure<ChatOptions>(section);
        services.AddScoped<ChatService>();

        switch (options.Provider)
        {
            case "Fake":
                services.AddSingleton<IChatProvider, FakeChatProvider>();
                break;
            case "OpenAiCompatible":
                if (options.Model == "" || !Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out _))
                {
                    throw new InvalidOperationException("Chat needs BaseUrl and Model when Provider is OpenAiCompatible.");
                }

                services.AddLlmHttpClient<IChatProvider, OpenAiCompatibleChatProvider>(
                    options.BaseUrl, options.ApiKey, TimeSpan.FromSeconds(60));
                break;
            default:
                throw new InvalidOperationException($"Unknown Chat:Provider '{options.Provider}'.");
        }
    }
}
