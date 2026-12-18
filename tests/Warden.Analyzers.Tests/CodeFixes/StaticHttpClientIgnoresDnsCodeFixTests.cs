using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpCodeFixVerifier<
    Warden.Http.StaticHttpClientIgnoresDnsAnalyzer,
    Warden.Http.StaticHttpClientIgnoresDnsCodeFixProvider>;

namespace Warden.Tests.CodeFixes;

public class StaticHttpClientIgnoresDnsCodeFixTests
{
    private static string Code(string member) => $$"""
        using System;
        using System.Net.Http;

        static class Api
        {
            {{member}}
        }
        """;

    [Fact]
    public async Task Default_handler_gets_a_SocketsHttpHandler()
    {
        await Verify.VerifyCodeFixWithStubsAsync(
            Code("static readonly HttpClient Client = {|WRD2004:new HttpClient()|};"),
            Code("static readonly HttpClient Client = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });"));
    }

    [Fact]
    public async Task Object_initializer_is_kept()
    {
        await Verify.VerifyCodeFixWithStubsAsync(
            Code("static readonly HttpClient Client = {|WRD2004:new HttpClient { Timeout = TimeSpan.FromSeconds(5) }|};"),
            Code("static readonly HttpClient Client = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) }) { Timeout = TimeSpan.FromSeconds(5) };"));
    }

    [Fact]
    public async Task Target_typed_new()
    {
        await Verify.VerifyCodeFixWithStubsAsync(
            Code("static readonly HttpClient Client = {|WRD2004:new()|};"),
            Code("static readonly HttpClient Client = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });"));
    }

    [Fact]
    public async Task Empty_HttpClientHandler_is_replaced()
    {
        await Verify.VerifyCodeFixWithStubsAsync(
            Code("static readonly HttpClient Client = {|WRD2004:new HttpClient(new HttpClientHandler())|};"),
            Code("static readonly HttpClient Client = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });"));
    }

    [Fact]
    public async Task SocketsHttpHandler_gets_the_lifetime()
    {
        await Verify.VerifyCodeFixWithStubsAsync(
            Code("static readonly HttpClient Client = {|WRD2004:new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(2) })|};"),
            Code("static readonly HttpClient Client = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(2), PooledConnectionLifetime = TimeSpan.FromMinutes(2) });"));
    }

    [Fact]
    public async Task Multi_line_initializer_gets_a_new_line()
    {
        await Verify.VerifyCodeFixWithStubsAsync(
            Code("""
                static readonly HttpClient Client = {|WRD2004:new(new SocketsHttpHandler
                    {
                        ConnectTimeout = TimeSpan.FromSeconds(2),
                    })|};
                """),
            Code("""
                static readonly HttpClient Client = new(new SocketsHttpHandler
                    {
                        ConnectTimeout = TimeSpan.FromSeconds(2),
                        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                    });
                """));
    }

    [Fact]
    public async Task Names_that_are_not_imported_stay_qualified()
    {
        await Verify.VerifyCodeFixWithStubsAsync(
            """
            static class Api
            {
                static readonly System.Net.Http.HttpClient Client = {|WRD2004:new()|};
            }
            """,
            """
            static class Api
            {
                static readonly System.Net.Http.HttpClient Client = new(new global::System.Net.Http.SocketsHttpHandler { PooledConnectionLifetime = global::System.TimeSpan.FromMinutes(2) });
            }
            """);
    }

    [Fact]
    public async Task HttpClientHandler_with_settings_gets_no_fix()
    {
        await Verify.VerifyNoCodeFixWithStubsAsync(
            Code("static readonly HttpClient Client = {|WRD2004:new HttpClient(new HttpClientHandler { UseCookies = false })|};"));
    }
}
