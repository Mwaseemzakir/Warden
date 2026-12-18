using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.EntityFrameworkCore.DbContextCapturedBySingletonAnalyzer>;

namespace Warden.Tests.EntityFrameworkCore;

public class DbContextCapturedBySingletonTests
{
    private static string Code(string body) => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.Extensions.DependencyInjection;
        using Microsoft.Extensions.Hosting;

        class Shop : DbContext { }

        interface IPriceCache { }
        class PriceCache : IPriceCache { public PriceCache(Shop db) { } }
        class SafePriceCache : IPriceCache { public SafePriceCache(IServiceScopeFactory scopes) { } }
        class FlexibleCache : IPriceCache
        {
            public FlexibleCache(Shop db) { }
            public FlexibleCache() { }
        }

        class OrderCleanup : BackgroundService { public OrderCleanup(Shop db) { } }

        static class Setup
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.EntityFrameworkCoreContext, Stubs.DependencyInjection);

    // Reported

    [Fact]
    public async Task Singleton_with_a_context_is_reported()
    {
        await VerifyAsync("""
                static void Add(IServiceCollection services) =>
                    services.{|WRD2002:AddSingleton<IPriceCache, PriceCache>()|};
            """);
    }

    [Fact]
    public async Task Singleton_of_its_own_type_is_reported()
    {
        await VerifyAsync("""
                static void Add(IServiceCollection services) =>
                    services.{|WRD2002:AddSingleton<PriceCache>()|};
            """);
    }

    [Fact]
    public async Task Singleton_registered_with_typeof_is_reported()
    {
        await VerifyAsync("""
                static void Add(IServiceCollection services) =>
                    services.{|WRD2002:AddSingleton(typeof(IPriceCache), typeof(PriceCache))|};
            """);
    }

    [Fact]
    public async Task Hosted_service_with_a_context_is_reported()
    {
        await VerifyAsync("""
                static void Add(IServiceCollection services) =>
                    services.{|WRD2002:AddHostedService<OrderCleanup>()|};
            """);
    }

    // Not reported

    [Fact]
    public async Task Scoped_service_is_not_reported()
    {
        await VerifyAsync("""
                static void Add(IServiceCollection services) =>
                    services.AddScoped<IPriceCache, PriceCache>();
            """);
    }

    [Fact]
    public async Task Singleton_with_a_scope_factory_is_not_reported()
    {
        await VerifyAsync("""
                static void Add(IServiceCollection services) =>
                    services.AddSingleton<IPriceCache, SafePriceCache>();
            """);
    }

    [Fact]
    public async Task Singleton_with_a_factory_is_not_reported()
    {
        await VerifyAsync("""
                static void Add(IServiceCollection services) =>
                    services.AddSingleton<IPriceCache>(provider => new SafePriceCache(null));
            """);
    }

    [Fact]
    public async Task Type_with_a_constructor_that_needs_no_context_is_not_reported()
    {
        await VerifyAsync("""
                static void Add(IServiceCollection services) =>
                    services.AddSingleton<IPriceCache, FlexibleCache>();
            """);
    }
}
