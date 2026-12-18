using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.ForwardedHeadersFromAnyoneAnalyzer>;

namespace Warden.Tests.Security;

public class ForwardedHeadersFromAnyoneTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Net;
        using Microsoft.AspNetCore.Builder;

        static class Setup
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.AspNetCoreBuilder);

    // Reported

    [Fact]
    public async Task Both_lists_cleared_is_reported()
    {
        await VerifyAsync("""
                static void Configure(ForwardedHeadersOptions options)
                {
                    options.KnownNetworks.Clear();
                    {|WRD5010:options.KnownProxies.Clear()|};
                }
            """);
    }

    [Fact]
    public async Task KnownIPNetworks_cleared_is_reported()
    {
        await VerifyAsync("""
                static Action<ForwardedHeadersOptions> Configure() => options =>
                {
                    {|WRD5010:options.KnownProxies.Clear()|};
                    options.KnownIPNetworks.Clear();
                };
            """);
    }

    // Not reported

    [Fact]
    public async Task Only_proxies_cleared_is_not_reported()
    {
        await VerifyAsync("""
                static void Configure(ForwardedHeadersOptions options)
                {
                    options.KnownProxies.Clear();
                }
            """);
    }

    [Fact]
    public async Task Proxy_added_back_is_not_reported()
    {
        await VerifyAsync("""
                static void Configure(ForwardedHeadersOptions options)
                {
                    options.KnownNetworks.Clear();
                    options.KnownProxies.Clear();
                    options.KnownProxies.Add(IPAddress.Parse("10.0.0.5"));
                }
            """);
    }

    [Fact]
    public async Task Different_options_objects_are_not_combined()
    {
        await VerifyAsync("""
                static void Configure(ForwardedHeadersOptions first, ForwardedHeadersOptions second)
                {
                    first.KnownNetworks.Clear();
                    second.KnownProxies.Clear();
                }
            """);
    }
}
