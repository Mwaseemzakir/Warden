using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.HttpsMetadataNotRequiredAnalyzer>;

namespace Warden.Tests.Security;

public class HttpsMetadataNotRequiredTests
{
    private static string Code(string body) => $$"""
        using System;
        using Microsoft.AspNetCore.Authentication.JwtBearer;
        using Microsoft.AspNetCore.Builder;
        using Microsoft.Extensions.Hosting;

        static class Setup
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.AspNetCoreBuilder);

    [Fact]
    public async Task Unconditional_false_is_reported()
    {
        await VerifyAsync("""
                static void Configure(JwtBearerOptions options) => {|WRD5011:options.RequireHttpsMetadata = false|};
            """);
    }

    [Fact]
    public async Task False_in_an_object_initializer_is_reported()
    {
        await VerifyAsync("""
                static JwtBearerOptions Create() => new() { Authority = "https://login.example.com", {|WRD5011:RequireHttpsMetadata = false|} };
            """);
    }

    [Fact]
    public async Task Value_from_the_environment_is_not_reported()
    {
        await VerifyAsync("""
                static void Configure(JwtBearerOptions options, WebApplicationBuilder builder) =>
                    options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
            """);
    }

    [Fact]
    public async Task False_inside_a_development_check_is_not_reported()
    {
        await VerifyAsync("""
                static void Configure(JwtBearerOptions options, IHostEnvironment environment)
                {
                    if (environment.IsDevelopment())
                    {
                        options.RequireHttpsMetadata = false;
                    }
                }
            """);
    }

    [Fact]
    public async Task True_is_not_reported()
    {
        await VerifyAsync("""
                static void Configure(JwtBearerOptions options) => options.RequireHttpsMetadata = true;
            """);
    }
}
