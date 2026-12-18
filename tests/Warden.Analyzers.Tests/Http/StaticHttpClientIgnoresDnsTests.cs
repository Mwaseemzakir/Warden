using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Http.StaticHttpClientIgnoresDnsAnalyzer>;

namespace Warden.Tests.Http;

public class StaticHttpClientIgnoresDnsTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Net.Http;

        class Api
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) => Verify.VerifyAnalyzerAsync(Code(body));

    // Reported

    [Fact]
    public async Task Static_field_with_the_default_handler_is_reported()
    {
        await VerifyAsync("""
                static readonly HttpClient Client = {|WRD2004:new HttpClient()|};
            """);
    }

    [Fact]
    public async Task Target_typed_new_with_an_initializer_is_reported()
    {
        await VerifyAsync("""
                static readonly HttpClient Client = {|WRD2004:new() { Timeout = TimeSpan.FromSeconds(5) }|};
            """);
    }

    [Fact]
    public async Task Static_property_is_reported()
    {
        await VerifyAsync("""
                static HttpClient Client { get; } = {|WRD2004:new HttpClient(new HttpClientHandler())|};
            """);
    }

    [Fact]
    public async Task SocketsHttpHandler_without_a_lifetime_is_reported()
    {
        await VerifyAsync("""
                static readonly HttpClient Client = {|WRD2004:new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(2) })|};
            """);
    }

    [Fact]
    public async Task Assignment_in_a_static_constructor_is_reported()
    {
        await VerifyAsync("""
                static readonly HttpClient Client;

                static Api()
                {
                    Client = {|WRD2004:new HttpClient()|};
                }
            """);
    }

    [Fact]
    public async Task Lazy_assignment_is_reported()
    {
        await VerifyAsync("""
                static HttpClient client;

                static HttpClient Client => client ??= {|WRD2004:new HttpClient()|};
            """);
    }

    // Not reported

    [Fact]
    public async Task SocketsHttpHandler_with_a_lifetime_is_not_reported()
    {
        await VerifyAsync("""
                static readonly HttpClient Client = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });
            """);
    }

    [Fact]
    public async Task Handler_from_a_field_is_not_reported()
    {
        await VerifyAsync("""
                static readonly SocketsHttpHandler Handler = new() { PooledConnectionLifetime = TimeSpan.FromMinutes(2) };
                static readonly HttpClient Client = new(Handler);
            """);
    }

    [Fact]
    public async Task Instance_field_is_not_reported()
    {
        await VerifyAsync("""
                readonly HttpClient client = new HttpClient();
            """);
    }

    [Fact]
    public async Task Local_variable_is_not_reported()
    {
        await VerifyAsync("""
                static void Use()
                {
                    var client = new HttpClient();
                }
            """);
    }
}
