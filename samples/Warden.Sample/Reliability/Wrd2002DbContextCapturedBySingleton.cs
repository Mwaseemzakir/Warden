using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Warden.Sample.Data;

namespace Warden.Sample.Reliability;

/// <summary>
/// WRD2002: a singleton, or a hosted service, whose constructor takes a DbContext. The DbContext is scoped: the
/// container refuses it with scope validation on, and without it one context is shared by every request forever,
/// tracking more and more entities and used from several threads at once.
/// </summary>
public static class Wrd2002DbContextCapturedBySingleton
{
    public sealed class OrderTotals(ShopContext db)
    {
        public decimal Revenue() => db.Orders.Sum(o => o.Total);
    }

    public sealed class CloseOldOrders(ShopContext db) : BackgroundService
    {
        protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
            db.Orders.Where(o => o.CreatedAt < DateTime.UtcNow.AddYears(-1)).ExecuteUpdateAsync(s => s.SetProperty(o => o.IsOpen, false), stoppingToken);
    }

    /// <summary>The fix for a hosted service: create a scope, and a context in it, for each run.</summary>
    public sealed class CloseOldOrdersFixed(IServiceScopeFactory scopes) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ShopContext>();
            await db.Orders.Where(o => o.CreatedAt < DateTime.UtcNow.AddYears(-1)).ExecuteUpdateAsync(s => s.SetProperty(o => o.IsOpen, false), stoppingToken);
        }
    }

    /// <summary>A factory is a singleton itself, and each call returns a new context.</summary>
    public sealed class OrderTotalsFromFactory(IDbContextFactory<ShopContext> factory)
    {
        public decimal Revenue()
        {
            using var db = factory.CreateDbContext();
            return db.Orders.Sum(o => o.Total);
        }
    }

    // ---- Reported ----

    public static void Register(IServiceCollection services)
    {
        services.AddSingleton<OrderTotals>(); // expect: WRD2002
        services.AddHostedService<CloseOldOrders>(); // expect: WRD2002
    }

    // ---- Not reported ----

    public static void RegisterFixed(IServiceCollection services)
    {
        services.AddScoped<OrderTotals>();
        services.AddHostedService<CloseOldOrdersFixed>();
        services.AddSingleton<OrderTotalsFromFactory>();
    }
}
