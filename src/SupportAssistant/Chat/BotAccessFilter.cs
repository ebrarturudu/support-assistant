using Microsoft.EntityFrameworkCore;
using SupportAssistant.Accounts;
using SupportAssistant.Data;

namespace SupportAssistant.Chat;

/// <summary>
/// Finds the tenant of the public bot id and checks that the website may use the bot.
/// Programs other than browsers can fake the Origin header, so this only stops other websites from
/// embedding the bot. Rate limits and the daily quota are the actual protection against abuse.
/// </summary>
public class BotAccessFilter(AppDbContext db, CurrentTenant currentTenant) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.HttpContext.Request;
        var botId = Guid.Parse((string)request.RouteValues["botId"]!);
        var tenant = await db.Tenants.AsNoTracking()
            .SingleOrDefaultAsync(t => t.PublicId == botId, context.HttpContext.RequestAborted);
        if (tenant is null)
        {
            return Results.Problem("Bot bulunamadı.", statusCode: 404);
        }

        var origin = request.Headers.Origin.ToString();
        // The app's own pages (demo and panel) may always use a bot. Browsers leave the header out
        // when such a page only reads, but always send it with a request from another website.
        var isOwnPage = origin == $"{request.Scheme}://{request.Host}"
            || (origin == "" && HttpMethods.IsGet(request.Method));
        if (!isOwnPage && !tenant.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            return Results.Problem("Bu site botu kullanmaya izinli değil.", statusCode: 403);
        }

        var headers = context.HttpContext.Response.Headers;
        headers.AccessControlAllowOrigin = origin;
        headers.AccessControlAllowMethods = "GET, POST";
        headers.AccessControlAllowHeaders = "Content-Type";
        headers.Vary = "Origin";

        currentTenant.Use(tenant.Id);
        return await next(context);
    }
}
