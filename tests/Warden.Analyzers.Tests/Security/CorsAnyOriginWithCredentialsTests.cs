using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.CorsAnyOriginWithCredentialsAnalyzer>;

namespace Warden.Tests.Security;

public class CorsAnyOriginWithCredentialsTests
{
    private static string Code(string body) => $$"""
        using Microsoft.AspNetCore.Cors.Infrastructure;

        class Startup
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.AspNetCoreCors);

    // Reported

    [Fact]
    public async Task Any_origin_then_credentials_is_reported()
    {
        await VerifyAsync("""
                void Configure(CorsOptions options) =>
                    options.AddDefaultPolicy(policy => policy
                        .{|WRD5002:SetIsOriginAllowed(_ => true)|}
                        .AllowAnyHeader()
                        .AllowCredentials());
            """);
    }

    [Fact]
    public async Task Credentials_then_any_origin_is_reported()
    {
        await VerifyAsync("""
                void Configure(CorsOptions options) =>
                    options.AddPolicy("api", policy => policy.AllowCredentials().{|WRD5002:SetIsOriginAllowed(origin => true)|});
            """);
    }

    [Fact]
    public async Task Separate_statements_on_the_same_builder_are_reported()
    {
        await VerifyAsync("""
                void Configure(CorsOptions options) =>
                    options.AddDefaultPolicy(policy =>
                    {
                        policy.{|WRD5002:SetIsOriginAllowed(origin => { return true; })|};
                        policy.AllowAnyMethod();
                        policy.AllowCredentials();
                    });
            """);
    }

    // Not reported

    [Fact]
    public async Task Any_origin_without_credentials_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(CorsOptions options) =>
                    options.AddDefaultPolicy(policy => policy.SetIsOriginAllowed(_ => true).AllowAnyHeader());
            """);
    }

    [Fact]
    public async Task Origin_check_with_credentials_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(CorsOptions options) =>
                    options.AddDefaultPolicy(policy => policy
                        .SetIsOriginAllowed(origin => origin.EndsWith(".example.com"))
                        .AllowCredentials());
            """);
    }

    [Fact]
    public async Task Listed_origins_with_credentials_are_not_reported()
    {
        await VerifyAsync("""
                void Configure(CorsOptions options) =>
                    options.AddDefaultPolicy(policy => policy.WithOrigins("https://app.example.com").AllowCredentials());
            """);
    }

    [Fact]
    public async Task Credentials_on_a_different_policy_are_not_reported()
    {
        await VerifyAsync("""
                void Configure(CorsOptions options)
                {
                    options.AddPolicy("public", policy => policy.SetIsOriginAllowed(_ => true));
                    options.AddPolicy("app", policy => policy.WithOrigins("https://app.example.com").AllowCredentials());
                }
            """);
    }
}
