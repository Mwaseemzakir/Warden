using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5010: X-Forwarded-For and X-Forwarded-Proto accepted from any client. Anyone can then send
/// <c>X-Forwarded-For: 127.0.0.1</c> to get past an IP allow list or a rate limit, or put someone else's address
/// in your logs.
/// </summary>
public static class Wrd5010ForwardedHeadersFromAnyone
{
    // ---- Reported ----

    public static void TrustEveryone(IServiceCollection services) =>
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownProxies.Clear(); // expect: WRD5010
            options.KnownIPNetworks.Clear();
        });

    // ---- Not reported ----

    /// <summary>Only the load balancer's network may set the headers.</summary>
    public static void TrustTheLoadBalancer(IServiceCollection services) =>
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("10.0.0.0/8"));
        });

    /// <summary>The defaults trust only the loopback address.</summary>
    public static void Defaults(IServiceCollection services) =>
        services.Configure<ForwardedHeadersOptions>(options =>
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);
}
