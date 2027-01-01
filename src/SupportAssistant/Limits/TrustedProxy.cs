using Microsoft.AspNetCore.HttpOverrides;

namespace SupportAssistant.Limits;

public static class TrustedProxy
{
    /// <summary>
    /// Behind a reverse proxy every request seems to come from the proxy. Its X-Forwarded-* headers hold the
    /// real address, but anyone can send them, so they only count if the configured network sent them.
    /// </summary>
    public static void UseTrustedProxy(this WebApplication app)
    {
        var network = app.Configuration["Proxy:TrustedNetwork"];
        if (string.IsNullOrEmpty(network))
        {
            return;
        }

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
        };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        app.UseForwardedHeaders(options);
    }
}
