using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.DeveloperExceptionPageEnabledAnalyzer>;

namespace Warden.Tests.Security;

public class DeveloperExceptionPageEnabledTests
{
    private static string Code(string body) => $$"""
        using System;
        using Microsoft.AspNetCore.Builder;
        using Microsoft.Extensions.Hosting;

        class Startup
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.AspNetCoreBuilder);

    // Reported

    [Fact]
    public async Task Unconditional_call_is_reported()
    {
        await VerifyAsync("""
                void Configure(IApplicationBuilder app)
                {
                    app.{|WRD5007:UseDeveloperExceptionPage()|};
                }
            """);
    }

    [Fact]
    public async Task Call_after_an_if_without_exit_is_reported()
    {
        await VerifyAsync("""
                void Configure(IApplicationBuilder app, IHostEnvironment environment)
                {
                    if (!environment.IsDevelopment())
                    {
                        app.UseExceptionHandler("/error");
                    }

                    app.{|WRD5007:UseDeveloperExceptionPage()|};
                }
            """);
    }

    [Fact]
    public async Task Static_call_is_reported()
    {
        await VerifyAsync("""
                void Configure(IApplicationBuilder app)
                {
                    DeveloperExceptionPageExtensions.{|WRD5007:UseDeveloperExceptionPage(app)|};
                }
            """);
    }

    // Not reported

    [Fact]
    public async Task Call_inside_IsDevelopment_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(IApplicationBuilder app, IHostEnvironment environment)
                {
                    if (environment.IsDevelopment())
                    {
                        app.UseDeveloperExceptionPage();
                    }
                    else
                    {
                        app.UseExceptionHandler("/error");
                    }
                }
            """);
    }

    [Fact]
    public async Task Call_in_the_else_branch_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(IApplicationBuilder app, IHostEnvironment environment)
                {
                    if (environment.EnvironmentName == "Production")
                    {
                        app.UseExceptionHandler("/error");
                    }
                    else
                    {
                        app.UseDeveloperExceptionPage();
                    }
                }
            """);
    }

    [Fact]
    public async Task Call_after_an_early_throw_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(IApplicationBuilder app, IHostEnvironment environment)
                {
                    if (!environment.IsDevelopment()) throw new InvalidOperationException("Development only.");
                    app.UseDeveloperExceptionPage();
                }
            """);
    }

    [Fact]
    public async Task Call_in_a_switch_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(IApplicationBuilder app, IHostEnvironment environment)
                {
                    switch (environment.EnvironmentName)
                    {
                        case "Development":
                            app.UseDeveloperExceptionPage();
                            break;
                    }
                }
            """);
    }

    [Fact]
    public async Task Call_in_ConfigureDevelopment_is_not_reported()
    {
        await VerifyAsync("""
                void ConfigureDevelopment(IApplicationBuilder app)
                {
                    app.UseDeveloperExceptionPage();
                }
            """);
    }

    [Fact]
    public async Task Call_inside_if_DEBUG_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(IApplicationBuilder app)
                {
            #if !RELEASE
                    app.UseDeveloperExceptionPage();
            #endif
                }
            """);
    }
}
