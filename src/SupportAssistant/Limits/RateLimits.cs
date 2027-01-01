using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;

namespace SupportAssistant.Limits;

/// <summary>Requests per minute. The counters are in memory, which is enough for a single instance.</summary>
public static class RateLimits
{
    public static void AddRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var chatPerIp = configuration.GetValue("RateLimits:ChatPerIp", 10);
        var chatPerBot = configuration.GetValue("RateLimits:ChatPerBot", 60);
        var accountPerIp = configuration.GetValue("RateLimits:AccountPerIp", 10);

        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    IsChat(context) ? PerMinute("chat " + IpKey(context), chatPerIp)
                    : IsLoginOrRegister(context) ? PerMinute("account " + IpKey(context), accountPerIp)
                    : Unlimited()),
                // Many addresses together must not use up the quota through a single bot either.
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    IsChat(context) ? PerMinute("bot " + context.Request.RouteValues["botId"], chatPerBot) : Unlimited()));

            options.OnRejected = async (context, cancel) =>
            {
                // Lets the widget read this message on any website; it contains nothing private.
                context.HttpContext.Response.Headers.AccessControlAllowOrigin = "*";
                await Results.Problem("Çok fazla istek gönderildi. Lütfen bir dakika sonra tekrar deneyin.", statusCode: 429)
                    .ExecuteAsync(context.HttpContext);
            };
        });
    }

    private static bool IsChat(HttpContext context) =>
        HttpMethods.IsPost(context.Request.Method) && context.Request.RouteValues.ContainsKey("botId");

    private static bool IsLoginOrRegister(HttpContext context) =>
        HttpMethods.IsPost(context.Request.Method)
        && (context.Request.Path.StartsWithSegments("/api/auth/login")
            || context.Request.Path.StartsWithSegments("/api/auth/register"));

    private static RateLimitPartition<string> PerMinute(string key, int count) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = count,
            Window = TimeSpan.FromMinutes(1)
        });

    private static RateLimitPartition<string> Unlimited() => RateLimitPartition.GetNoLimiter("");

    internal static string IpKey(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        if (ip is null)
        {
            return "unknown";
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        // One IPv6 connection usually owns a whole /64 network and could change its address for every request.
        return ip.AddressFamily == AddressFamily.InterNetworkV6
            ? new IPAddress([.. ip.GetAddressBytes()[..8], .. new byte[8]]).ToString()
            : ip.ToString();
    }
}
