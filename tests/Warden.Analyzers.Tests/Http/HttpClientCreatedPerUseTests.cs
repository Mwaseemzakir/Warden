using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Warden.Http;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Http.HttpClientCreatedPerUseAnalyzer>;

namespace Warden.Tests.Http;

public class HttpClientCreatedPerUseTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Net.Http;
        using System.Threading.Tasks;

        class Weather
        {
        {{body}}
        }
        """;

    // Reported

    [Fact]
    public async Task Using_declaration_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                async Task<string> GetAsync(string city)
                {
                    using var client = {|WRD1005:new HttpClient()|};
                    return await client.GetStringAsync("https://example.com/weather/" + city);
                }
            """));
    }

    [Fact]
    public async Task Using_statement_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                async Task<string> GetAsync(string city)
                {
                    using (var client = {|WRD1005:new HttpClient { Timeout = TimeSpan.FromSeconds(5) }|})
                    {
                        return await client.GetStringAsync("https://example.com/weather/" + city);
                    }
                }
            """));
    }

    [Fact]
    public async Task Client_that_disposes_its_handler_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                static readonly HttpMessageHandler Handler = new SocketsHttpHandler();

                async Task<string> GetAsync()
                {
                    using var client = {|WRD1005:new HttpClient(Handler, disposeHandler: true)|};
                    return await client.GetStringAsync("https://example.com");
                }
            """));
    }

    [Fact]
    public async Task Target_typed_new_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                async Task<string> GetAsync()
                {
                    using HttpClient client = {|WRD1005:new()|};
                    return await client.GetStringAsync("https://example.com");
                }
            """));
    }

    // Not reported

    [Fact]
    public async Task Static_client_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                static readonly HttpClient Client = new HttpClient();

                Task<string> GetAsync() => Client.GetStringAsync("https://example.com");
            """));
    }

    [Fact]
    public async Task Shared_handler_kept_alive_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                static readonly HttpMessageHandler Handler = new SocketsHttpHandler();

                async Task<string> GetAsync()
                {
                    using var client = new HttpClient(Handler, disposeHandler: false);
                    return await client.GetStringAsync("https://example.com");
                }
            """));
    }

    [Fact]
    public async Task Client_returned_to_the_caller_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                HttpClient Create() => new HttpClient { BaseAddress = new Uri("https://example.com") };
            """));
    }

    [Fact]
    public async Task Client_in_Main_is_not_reported()
    {
        var test = new CSharpCodeFixTest<HttpClientCreatedPerUseAnalyzer, EmptyCodeFixProvider, DefaultVerifier>
        {
            TestCode = """
                using System.Net.Http;
                using System.Threading.Tasks;

                static class Program
                {
                    static async Task Main()
                    {
                        using var client = new HttpClient();
                        await client.GetStringAsync("https://example.com");
                    }
                }
                """,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.OutputKind = OutputKind.ConsoleApplication;

        await test.RunAsync();
    }

    [Fact]
    public async Task Client_in_top_level_statements_is_not_reported()
    {
        var test = new CSharpCodeFixTest<HttpClientCreatedPerUseAnalyzer, EmptyCodeFixProvider, DefaultVerifier>
        {
            TestCode = """
                using System.Net.Http;

                using var client = new HttpClient();
                await client.GetStringAsync("https://example.com");
                """,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.OutputKind = OutputKind.ConsoleApplication;

        await test.RunAsync();
    }
}
