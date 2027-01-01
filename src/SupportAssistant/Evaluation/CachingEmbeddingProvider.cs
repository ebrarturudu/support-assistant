using System.Collections.Concurrent;
using SupportAssistant.Embeddings;

namespace SupportAssistant.Evaluation;

/// <summary>The same question is searched several times during an evaluation, but only paid for once.</summary>
public class CachingEmbeddingProvider(IEmbeddingProvider inner) : IEmbeddingProvider
{
    private readonly ConcurrentDictionary<string, float[]> cache = new();

    public string Model => inner.Model;
    public int Dimensions => inner.Dimensions;

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancel)
    {
        var missing = texts.Where(t => !cache.ContainsKey(t)).Distinct().ToList();
        if (missing.Count > 0)
        {
            var vectors = await inner.EmbedAsync(missing, cancel);
            for (var i = 0; i < missing.Count; i++)
            {
                cache[missing[i]] = vectors[i];
            }
        }

        return texts.Select(t => cache[t]).ToList();
    }
}
