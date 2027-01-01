namespace SupportAssistant.Llm;

/// <summary>Turns problems of the LLM service into an understandable answer without internal details.</summary>
public class LlmErrorFilter(ILogger<LlmErrorFilter> logger) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (LlmQuotaExceededException)
        {
            logger.LogWarning("The daily limit of LLM calls is used up");
            return Results.Problem("Bugünkü kullanım sınırı doldu. Lütfen yarın tekrar deneyin.", statusCode: 503);
        }
        // HttpClient reports its own timeout as a cancellation; a visitor who left is a different case.
        catch (Exception e) when (e is HttpRequestException or LlmResponseException
            || (e is TaskCanceledException && !context.HttpContext.RequestAborted.IsCancellationRequested))
        {
            logger.LogError(e, "The LLM service failed");
            return Results.Problem("Şu anda cevap veremiyorum. Lütfen biraz sonra tekrar deneyin.", statusCode: 502);
        }
    }
}
