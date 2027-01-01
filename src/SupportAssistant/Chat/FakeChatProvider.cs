namespace SupportAssistant.Chat;

/// <summary>Free stand-in without a language model: quotes the best source instead of writing an answer.</summary>
public class FakeChatProvider : IChatProvider
{
    public string Model => "fake-v1";

    public Task<ChatReply> AnswerAsync(ChatRequest request, CancellationToken cancel)
    {
        var best = request.Sources[0];
        return Task.FromResult(new ChatReply(best.Text, [best.Id]));
    }
}
