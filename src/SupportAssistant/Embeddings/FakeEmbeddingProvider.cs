using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SupportAssistant.Embeddings;

/// <summary>
/// Free and deterministic stand-in for development and tests. It only notices shared words and
/// word beginnings; it does not understand meaning, so its search quality says nothing about a real model.
/// </summary>
public partial class FakeEmbeddingProvider : IEmbeddingProvider
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public string Model => "fake-v2";
    // Large enough that unrelated words rarely share a position and look similar.
    public int Dimensions => 2048;

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancel) =>
        Task.FromResult<IReadOnlyList<float[]>>(texts.Select(Embed).ToList());

    private float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        foreach (Match match in Word().Matches(text.ToLower(Turkish)))
        {
            var word = match.Value;
            vector[Bucket(word)] += 1;
            // Turkish adds suffixes, so the beginning of a word is a rough replacement for its stem.
            vector[Bucket("^" + word[..Math.Min(4, word.Length)])] += 1;
        }

        var length = MathF.Sqrt(vector.Sum(x => x * x));
        if (length == 0)
        {
            // Cosine distance is undefined for a vector of zeros.
            vector[0] = length = 1;
        }

        return vector.Select(x => x / length).ToArray();
    }

    // FNV-1a instead of GetHashCode, which gives different values in every process.
    private int Bucket(string feature)
    {
        var hash = 2166136261;
        foreach (var b in Encoding.UTF8.GetBytes(feature))
        {
            hash = (hash ^ b) * 16777619;
        }

        return (int)(hash % (uint)Dimensions);
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}
