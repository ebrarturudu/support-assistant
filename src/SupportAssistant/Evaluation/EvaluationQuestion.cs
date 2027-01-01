using System.Text.Json.Serialization;

namespace SupportAssistant.Evaluation;

/// <summary>One entry of degerlendirme/sorular.json.</summary>
public record EvaluationQuestion(
    string Id,
    [property: JsonPropertyName("soru")] string Question,
    [property: JsonPropertyName("cevaplanabilir")] bool Answerable,
    [property: JsonPropertyName("belge")] string? Document,
    [property: JsonPropertyName("baslik")] string? Heading,
    [property: JsonPropertyName("beklenen")] string? Expected);
