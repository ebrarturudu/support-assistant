namespace SupportAssistant.Embeddings;

/// <summary>Turns text into vectors, so that texts with a similar meaning are close to each other.</summary>
public interface IEmbeddingProvider
{
    // Stored with every document. Vectors of different models cannot be compared.
    string Model { get; }
    int Dimensions { get; }

    /// <summary>Returns one vector per text, in the same order.</summary>
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancel);
}
