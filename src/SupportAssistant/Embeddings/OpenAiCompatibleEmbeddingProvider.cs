using Microsoft.Extensions.Options;
using SupportAssistant.Llm;

namespace SupportAssistant.Embeddings;

/// <summary>Calls POST {BaseUrl}/embeddings, which OpenAI and many other services and local servers offer.</summary>
public class OpenAiCompatibleEmbeddingProvider(HttpClient http, IOptions<EmbeddingOptions> options) : IEmbeddingProvider
{
    // Far below the limit of 2048 inputs, to keep a single request small and quick.
    public const int BatchSize = 64;

    private record EmbeddingRequest(string Model, IEnumerable<string> Input);
    private record EmbeddingResponse(List<EmbeddingItem> Data);
    private record EmbeddingItem(int Index, float[] Embedding);

    public string Model => options.Value.Model;
    public int Dimensions => options.Value.Dimensions;

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancel)
    {
        var vectors = new List<float[]>(texts.Count);
        foreach (var batch in texts.Chunk(BatchSize))
        {
            using var response = await http.PostAsJsonAsync("embeddings", new EmbeddingRequest(Model, batch), cancel);
            // Throws without the response body, which could repeat document text in the logs.
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(cancel);

            var items = body?.Data.OrderBy(d => d.Index).ToList() ?? [];
            if (!items.Select(i => i.Index).SequenceEqual(Enumerable.Range(0, batch.Length)))
            {
                throw new LlmResponseException("The embedding service did not return one vector per text.");
            }

            if (items.Find(i => i.Embedding.Length != Dimensions) is { } wrong)
            {
                throw new LlmResponseException(
                    $"The embedding service returned {wrong.Embedding.Length} dimensions, but Embedding:Dimensions is {Dimensions}.");
            }

            vectors.AddRange(items.Select(i => i.Embedding));
        }

        return vectors;
    }
}
