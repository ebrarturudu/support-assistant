namespace SupportAssistant.Limits;

public static class SecurityHeaders
{
    // Second line of defence: even if HTML got into a page by mistake, the browser would not run scripts from it.
    private const string ContentPolicy =
        "default-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    public static void UseSecurityHeaders(this WebApplication app) => app.Use((context, next) =>
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = ContentPolicy;
        // Browsers must not guess another file type, for example treat text as a script.
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        // widget.js is the one file that other websites are meant to load.
        headers["Cross-Origin-Resource-Policy"] = context.Request.Path == "/widget.js" ? "cross-origin" : "same-origin";
        return next(context);
    });
}
