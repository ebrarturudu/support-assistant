using Microsoft.AspNetCore.Antiforgery;

namespace SupportAssistant.Accounts;

/// <summary>Rejects state-changing panel requests that do not carry the token from /api/auth/csrf.</summary>
public class CsrfFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public const string HeaderName = "X-CSRF-TOKEN";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!HttpMethods.IsGet(request.Method))
        {
            // Checked first because the library would otherwise read the whole upload looking for a form field.
            if (!request.Headers.ContainsKey(HeaderName) || !await antiforgery.IsRequestValidAsync(context.HttpContext))
            {
                return Results.Problem("Oturum doğrulanamadı. Sayfayı yenileyip tekrar deneyin.", statusCode: 400);
            }
        }

        return await next(context);
    }
}
