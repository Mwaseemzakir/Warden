using System.Threading.Tasks;
using Xunit;
using CertificateFix = Warden.Tests.Verifiers.CSharpCodeFixVerifier<
    Warden.Security.CertificateValidationDisabledAnalyzer,
    Warden.Security.RemoveDisabledCheckCodeFixProvider>;
using DeveloperPageFix = Warden.Tests.Verifiers.CSharpCodeFixVerifier<
    Warden.Security.DeveloperExceptionPageEnabledAnalyzer,
    Warden.Security.DevelopmentOnlyCodeFixProvider>;
using HttpsMetadataFix = Warden.Tests.Verifiers.CSharpCodeFixVerifier<
    Warden.Security.HttpsMetadataNotRequiredAnalyzer,
    Warden.Security.DevelopmentOnlyCodeFixProvider>;
using RedirectFix = Warden.Tests.Verifiers.CSharpCodeFixVerifier<
    Warden.Security.OpenRedirectAnalyzer,
    Warden.Security.OpenRedirectCodeFixProvider>;
using SensitiveLoggingFix = Warden.Tests.Verifiers.CSharpCodeFixVerifier<
    Warden.Security.SensitiveDataLoggingEnabledAnalyzer,
    Warden.Security.DevelopmentOnlyCodeFixProvider>;
using TokenFix = Warden.Tests.Verifiers.CSharpCodeFixVerifier<
    Warden.Security.TokenValidationDisabledAnalyzer,
    Warden.Security.RemoveDisabledCheckCodeFixProvider>;

namespace Warden.Tests.CodeFixes;

public class SecurityCodeFixTests
{
    // WRD5003

    [Fact]
    public async Task WRD5003_removes_the_initializer_member()
    {
        var source = """
            using Microsoft.IdentityModel.Tokens;

            static class Setup
            {
                static TokenValidationParameters Create() => new()
                {
                    ValidIssuer = "https://login.example.com",
                    {|WRD5003:ValidateLifetime = false|},
                    RequireSignedTokens = true,
                };
            }
            """;

        var fixedSource = """
            using Microsoft.IdentityModel.Tokens;

            static class Setup
            {
                static TokenValidationParameters Create() => new()
                {
                    ValidIssuer = "https://login.example.com",
                    RequireSignedTokens = true,
                };
            }
            """;

        await TokenFix.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.IdentityModelTokens);
    }

    [Fact]
    public async Task WRD5003_removes_the_statement()
    {
        var source = """
            using Microsoft.IdentityModel.Tokens;

            static class Setup
            {
                static void Configure(TokenValidationParameters parameters)
                {
                    parameters.ValidIssuer = "https://login.example.com";
                    {|WRD5003:parameters.ValidateAudience = false|};
                }
            }
            """;

        var fixedSource = """
            using Microsoft.IdentityModel.Tokens;

            static class Setup
            {
                static void Configure(TokenValidationParameters parameters)
                {
                    parameters.ValidIssuer = "https://login.example.com";
                }
            }
            """;

        await TokenFix.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.IdentityModelTokens);
    }

    // WRD5004

    [Fact]
    public async Task WRD5004_removes_the_callback()
    {
        var source = """
            using System.Net.Http;

            static class Setup
            {
                static HttpClientHandler Create() => new()
                {
                    {|WRD5004:ServerCertificateCustomValidationCallback = (message, certificate, chain, errors) => true|},
                    UseCookies = false,
                };
            }
            """;

        var fixedSource = """
            using System.Net.Http;

            static class Setup
            {
                static HttpClientHandler Create() => new()
                {
                    UseCookies = false,
                };
            }
            """;

        await CertificateFix.VerifyCodeFixWithStubsAsync(source, fixedSource);
    }

    // WRD5006

    [Fact]
    public async Task WRD5006_passes_the_environment_check()
    {
        var source = """
            using System;
            using Microsoft.AspNetCore.Builder;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.Extensions.Hosting;

            static class Setup
            {
                static void Add(WebApplicationBuilder builder, Action<Action<DbContextOptionsBuilder>> addDbContext) =>
                    addDbContext(options => options.{|WRD5006:EnableSensitiveDataLogging()|});
            }
            """;

        var fixedSource = """
            using System;
            using Microsoft.AspNetCore.Builder;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.Extensions.Hosting;

            static class Setup
            {
                static void Add(WebApplicationBuilder builder, Action<Action<DbContextOptionsBuilder>> addDbContext) =>
                    addDbContext(options => options.EnableSensitiveDataLogging(builder.Environment.IsDevelopment()));
            }
            """;

        await SensitiveLoggingFix.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.EntityFrameworkCoreContext, Stubs.AspNetCoreBuilder);
    }

    [Fact]
    public async Task WRD5006_adds_the_hosting_using_when_needed()
    {
        var source = """
            using Microsoft.EntityFrameworkCore;

            static class Setup
            {
                static void Configure(DbContextOptionsBuilder options, Microsoft.Extensions.Hosting.IHostEnvironment environment) =>
                    options.{|WRD5006:EnableSensitiveDataLogging(true)|};
            }
            """;

        var fixedSource = """
            using Microsoft.EntityFrameworkCore;
            using Microsoft.Extensions.Hosting;

            static class Setup
            {
                static void Configure(DbContextOptionsBuilder options, Microsoft.Extensions.Hosting.IHostEnvironment environment) =>
                    options.EnableSensitiveDataLogging(environment.IsDevelopment());
            }
            """;

        await SensitiveLoggingFix.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.EntityFrameworkCoreContext, Stubs.AspNetCoreBuilder);
    }

    [Fact]
    public async Task WRD5006_without_an_environment_gets_no_fix()
    {
        var source = """
            using Microsoft.EntityFrameworkCore;

            static class Setup
            {
                static void Configure(DbContextOptionsBuilder options) =>
                    options.{|WRD5006:EnableSensitiveDataLogging()|};
            }
            """;

        await SensitiveLoggingFix.VerifyNoCodeFixWithStubsAsync(source, Stubs.EntityFrameworkCoreContext, Stubs.AspNetCoreBuilder);
    }

    // WRD5007

    [Fact]
    public async Task WRD5007_wraps_the_call_in_a_development_check()
    {
        var source = """
            using Microsoft.AspNetCore.Builder;
            using Microsoft.Extensions.Hosting;

            static class Pipeline
            {
                static void Configure(WebApplication app)
                {
                    app.{|WRD5007:UseDeveloperExceptionPage()|};
                    app.UseExceptionHandler("/error");
                }
            }
            """;

        var fixedSource = """
            using Microsoft.AspNetCore.Builder;
            using Microsoft.Extensions.Hosting;

            static class Pipeline
            {
                static void Configure(WebApplication app)
                {
                    if (app.Environment.IsDevelopment())
                    {
                        app.UseDeveloperExceptionPage();
                    }
                    app.UseExceptionHandler("/error");
                }
            }
            """;

        await DeveloperPageFix.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.AspNetCoreBuilder);
    }

    [Fact]
    public async Task WRD5007_expression_body_gets_no_fix()
    {
        var source = """
            using Microsoft.AspNetCore.Builder;

            static class Pipeline
            {
                static void Configure(WebApplication app) => app.{|WRD5007:UseDeveloperExceptionPage()|};
            }
            """;

        await DeveloperPageFix.VerifyNoCodeFixWithStubsAsync(source, Stubs.AspNetCoreBuilder);
    }

    // WRD5011

    [Fact]
    public async Task WRD5011_requires_https_outside_development()
    {
        var source = """
            using Microsoft.AspNetCore.Authentication.JwtBearer;
            using Microsoft.AspNetCore.Builder;
            using Microsoft.Extensions.Hosting;

            static class Setup
            {
                static void Configure(WebApplicationBuilder builder, JwtBearerOptions options) =>
                    {|WRD5011:options.RequireHttpsMetadata = false|};
            }
            """;

        var fixedSource = """
            using Microsoft.AspNetCore.Authentication.JwtBearer;
            using Microsoft.AspNetCore.Builder;
            using Microsoft.Extensions.Hosting;

            static class Setup
            {
                static void Configure(WebApplicationBuilder builder, JwtBearerOptions options) =>
                    options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
            }
            """;

        await HttpsMetadataFix.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.AspNetCoreBuilder);
    }

    // WRD5008

    [Fact]
    public async Task WRD5008_uses_LocalRedirect()
    {
        var source = """
            using Microsoft.AspNetCore.Http;
            using Microsoft.AspNetCore.Mvc;

            class AccountController : ControllerBase
            {
                public IActionResult Login(string returnUrl) => {|WRD5008:Redirect(returnUrl)|};

                public IResult Minimal(string returnUrl) => Results.{|WRD5008:Redirect(returnUrl)|};

                public IActionResult Result(string returnUrl) => {|WRD5008:new RedirectResult(returnUrl)|};
            }
            """;

        var fixedSource = """
            using Microsoft.AspNetCore.Http;
            using Microsoft.AspNetCore.Mvc;

            class AccountController : ControllerBase
            {
                public IActionResult Login(string returnUrl) => LocalRedirect(returnUrl);

                public IResult Minimal(string returnUrl) => Results.LocalRedirect(returnUrl);

                public IActionResult Result(string returnUrl) => new LocalRedirectResult(returnUrl);
            }
            """;

        await RedirectFix.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.AspNetCoreWeb);
    }

    [Fact]
    public async Task WRD5008_response_redirect_gets_no_fix()
    {
        var source = """
            using Microsoft.AspNetCore.Mvc;

            class AccountController : ControllerBase
            {
                public void Login(string returnUrl) => Response.{|WRD5008:Redirect(returnUrl)|};
            }
            """;

        await RedirectFix.VerifyNoCodeFixWithStubsAsync(source, Stubs.AspNetCoreWeb);
    }
}
