using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.SensitiveDataLoggingEnabledAnalyzer>;

namespace Warden.Tests.Security;

public class SensitiveDataLoggingEnabledTests
{
    private static string Code(string body) => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.Extensions.Hosting;

        class Setup
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.EntityFrameworkCoreContext, Stubs.AspNetCoreBuilder);

    // Reported

    [Fact]
    public async Task Unconditional_call_is_reported()
    {
        await VerifyAsync("""
                void Configure(DbContextOptionsBuilder options)
                {
                    options.{|WRD5006:EnableSensitiveDataLogging()|};
                }
            """);
    }

    [Fact]
    public async Task Call_with_true_is_reported()
    {
        await VerifyAsync("""
                void Configure(DbContextOptionsBuilder options)
                {
                    options.EnableDetailedErrors().{|WRD5006:EnableSensitiveDataLogging(true)|};
                }
            """);
    }

    [Fact]
    public async Task Call_in_a_lambda_is_reported()
    {
        await VerifyAsync("""
                void AddContext(Action<Action<DbContextOptionsBuilder>> addDbContext)
                {
                    addDbContext(options => options.{|WRD5006:EnableSensitiveDataLogging()|});
                }
            """);
    }

    [Fact]
    public async Task Call_after_a_condition_that_does_not_exit_is_reported()
    {
        await VerifyAsync("""
                void Configure(DbContextOptionsBuilder options, IHostEnvironment environment)
                {
                    if (environment.IsDevelopment())
                    {
                        options.EnableDetailedErrors();
                    }

                    options.{|WRD5006:EnableSensitiveDataLogging()|};
                }
            """);
    }

    // Not reported

    [Fact]
    public async Task Call_inside_IsDevelopment_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(DbContextOptionsBuilder options, IHostEnvironment environment)
                {
                    if (environment.IsDevelopment())
                    {
                        options.EnableSensitiveDataLogging();
                    }
                }
            """);
    }

    [Fact]
    public async Task Call_with_a_runtime_value_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(DbContextOptionsBuilder options, IHostEnvironment environment)
                {
                    options.EnableSensitiveDataLogging(environment.IsDevelopment());
                }
            """);
    }

    [Fact]
    public async Task Call_with_false_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(DbContextOptionsBuilder options)
                {
                    options.EnableSensitiveDataLogging(false);
                }
            """);
    }

    [Fact]
    public async Task Call_in_a_lambda_inside_a_condition_is_not_reported()
    {
        await VerifyAsync("""
                void AddContext(Action<Action<DbContextOptionsBuilder>> addDbContext, bool verbose)
                {
                    if (verbose)
                    {
                        addDbContext(options => options.EnableSensitiveDataLogging());
                    }
                }
            """);
    }

    [Fact]
    public async Task Call_after_an_early_return_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(DbContextOptionsBuilder options, IHostEnvironment environment)
                {
                    if (!environment.IsDevelopment())
                    {
                        return;
                    }

                    options.EnableSensitiveDataLogging();
                }
            """);
    }

    [Fact]
    public async Task Call_in_a_ternary_is_not_reported()
    {
        await VerifyAsync("""
                DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, bool verbose) =>
                    verbose ? options.EnableSensitiveDataLogging() : options;
            """);
    }

    [Fact]
    public async Task Call_inside_if_DEBUG_is_not_reported()
    {
        await VerifyAsync("""
                void Configure(DbContextOptionsBuilder options)
                {
            #if !RELEASE
                    options.EnableSensitiveDataLogging();
            #endif
                }
            """);
    }

    [Fact]
    public async Task Call_in_a_development_method_is_not_reported()
    {
        await VerifyAsync("""
                void ConfigureDevelopmentServices(DbContextOptionsBuilder options)
                {
                    options.EnableSensitiveDataLogging();
                }
            """);
    }
}
