namespace SupportAssistant.Chat;

/// <summary>A chunk given to the model. The short id (K1, K2...) is easier to repeat than a real one.</summary>
public record ChatSource(string Id, string Document, string? Heading, string Text);

public record ChatHistoryEntry(string Question, string Answer);

public record ChatRequest(string Question, IReadOnlyList<ChatSource> Sources, IReadOnlyList<ChatHistoryEntry> History);

/// <summary>What the model says. An empty answer means that the sources do not contain it.</summary>
public record ChatReply(string Answer, IReadOnlyList<string> SourceIds);

public interface IChatProvider
{
    string Model { get; }

    Task<ChatReply> AnswerAsync(ChatRequest request, CancellationToken cancel);
}
