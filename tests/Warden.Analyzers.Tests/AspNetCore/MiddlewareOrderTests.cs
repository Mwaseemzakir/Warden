using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.AspNetCore.MiddlewareOrderAnalyzer>;

namespace Warden.Tests.AspNetCore;

public class MiddlewareOrderTests
{
    private static string Code(string body) => $$"""
        using Microsoft.AspNetCore.Builder;

        static class Pipeline
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.AspNetCoreBuilder);

    // Reported

    [Fact]
    public async Task Authentication_after_authorization_is_reported()
    {
        await VerifyAsync("""
                static void Configure(WebApplication app)
                {
                    app.UseRouting();
                    app.UseAuthorization();
                    app.{|WRD2005:UseAuthentication()|};
                }
            """);
    }

    [Fact]
    public async Task Cors_after_authorization_is_reported()
    {
        await VerifyAsync("""
                static void Configure(IApplicationBuilder app)
                {
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.{|WRD2005:UseCors("frontend")|};
                }
            """);
    }

    [Fact]
    public async Task Chained_calls_are_reported()
    {
        await VerifyAsync("""
                static void Configure(IApplicationBuilder app) =>
                    app.UseAuthorization().{|WRD2005:UseAuthentication()|};
            """);
    }

    // Not reported

    [Fact]
    public async Task Correct_order_is_not_reported()
    {
        await VerifyAsync("""
                static void Configure(WebApplication app)
                {
                    app.UseRouting();
                    app.UseCors();
                    app.UseAuthentication();
                    app.UseAuthorization();
                }
            """);
    }

    [Fact]
    public async Task Different_applications_are_not_compared()
    {
        await VerifyAsync("""
                static void Configure(IApplicationBuilder api, IApplicationBuilder admin)
                {
                    api.UseAuthorization();
                    admin.UseAuthentication();
                }
            """);
    }

    [Fact]
    public async Task Different_methods_are_not_compared()
    {
        await VerifyAsync("""
                static void First(IApplicationBuilder app) => app.UseAuthorization();

                static void Second(IApplicationBuilder app) => app.UseAuthentication();
            """);
    }
}
