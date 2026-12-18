using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Warden.Sample.Data;

namespace Warden.Sample.Reliability;

/// <summary>
/// WRD2001: one DbContext running two queries at the same time. A DbContext is not thread-safe: EF Core throws
/// "A second operation was started on this context instance", or, with some providers, corrupts its state.
/// </summary>
public static class Wrd2001DbContextUsedConcurrently
{
    // ---- Reported ----

    public static async Task<(int Orders, int Customers)> CountBothAsync(ShopContext db)
    {
        var orders = db.Orders.CountAsync();
        var customers = db.Customers.CountAsync();
        await Task.WhenAll(orders, customers); // expect: WRD2001
        return (await orders, await customers);
    }

    public static Task<Order?[]> FindEachAsync(ShopContext db, int[] ids) =>
        Task.WhenAll(ids.Select(id => db.Orders.FirstOrDefaultAsync(o => o.Id == id))); // expect: WRD2001

    // ---- Fixed: one after the other on the same context ----

    public static async Task<(int Orders, int Customers)> CountBothFixedAsync(ShopContext db)
    {
        var orders = await db.Orders.CountAsync();
        var customers = await db.Customers.CountAsync();
        return (orders, customers);
    }

    // ---- Not reported ----

    /// <summary>A context of its own for each query, from a factory: they can run in parallel.</summary>
    public static async Task<(int Orders, int Customers)> CountInParallelAsync(IDbContextFactory<ShopContext> factory)
    {
        await using var first = await factory.CreateDbContextAsync();
        await using var second = await factory.CreateDbContextAsync();
        var orders = first.Orders.CountAsync();
        var customers = second.Customers.CountAsync();
        await Task.WhenAll(orders, customers);
        return (await orders, await customers);
    }
}
