using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Warden.Sample.Data;

namespace Warden.Sample.Performance;

/// <summary>
/// WRD1001: a query operator runs in memory after ToList, ToArray or ToHashSet loaded the whole query.
/// Each method returns the same result as its fixed version: the problem is how much data it reads to get there.
/// </summary>
public static class Wrd1001QueryOperatorAfterMaterialization
{
    // ---- Reported, with a one-click fix ----

    public static List<Order> OpenOrders(ShopContext db) =>
        db.Orders.ToList().Where(o => o.IsOpen).ToList(); // expect: WRD1001

    public static bool HasBigOrders(ShopContext db) =>
        db.Orders.ToList().Any(o => o.Total > 100m); // expect: WRD1001

    public static int OpenOrderCount(ShopContext db) =>
        db.Orders.ToArray().Count(o => o.IsOpen); // expect: WRD1001

    public static Order? FirstForAda(ShopContext db) =>
        db.Orders.ToList().FirstOrDefault(o => o.CustomerId == 1); // expect: WRD1001

    public static decimal Revenue(ShopContext db) =>
        db.Orders.ToList().Sum(o => o.Total); // expect: WRD1001

    public static IEnumerable<Order> SecondPage(ShopContext db) =>
        db.Orders
            .OrderBy(o => o.Id)
            .ToList() // expect: WRD1001
            .Skip(2)
            .Take(2);

    public static IEnumerable<Order> OpenOrdersAsSet(ShopContext db) =>
        db.Orders.ToHashSet().Where(o => o.IsOpen); // expect: WRD1001

    public static async Task<IEnumerable<Order>> OrdersForAsync(ShopContext db, int customerId) =>
        (await db.Orders.ToListAsync()).Where(o => o.CustomerId == customerId); // expect: WRD1001

    public static async Task<IEnumerable<Order>> OpenOrdersConfiguredAsync(ShopContext db) =>
        (await db.Orders.ToListAsync().ConfigureAwait(false)).Where(o => o.IsOpen); // expect: WRD1001

    // ---- Reported, without a fix: the rewritten code would not run in the database ----

    // The fix would need AnyAsync, which belongs to EF Core, not System.Linq. Write it by hand.
    public static async Task<bool> HasOpenOrdersAsync(ShopContext db) =>
        (await db.Orders.ToListAsync()).Any(o => o.IsOpen); // expect: WRD1001 (no fix)

    // A method group cannot become an expression tree: moving it before ToList would still load every row.
    public static IEnumerable<Order> OpenOrdersByMethod(ShopContext db) =>
        db.Orders.ToList().Where(IsOpen); // expect: WRD1001 (no fix)

    // A statement lambda cannot become an expression tree either.
    public static IEnumerable<Order> OpenOrdersWithBlock(ShopContext db) =>
        db.Orders.ToList().Where(o => { return o.IsOpen; }); // expect: WRD1001 (no fix)

    // ---- Not reported ----

    public static List<Order> OpenOrdersFixed(ShopContext db) =>
        db.Orders.Where(o => o.IsOpen).ToList();

    // AsEnumerable is the documented way to switch to in-memory evaluation on purpose.
    public static IEnumerable<Order> FlaggedOrders(ShopContext db) =>
        db.Orders.Where(o => o.IsOpen).AsEnumerable().Where(IsOpen);

    // Select often calls code the database cannot run, so it is left alone.
    public static List<string> Labels(ShopContext db) =>
        db.Orders.ToList().Select(o => o.Id.ToString("D6")).ToList();

    // The rule only follows a direct chain, not a list stored in a variable.
    public static int CountFromVariable(ShopContext db)
    {
        var all = db.Orders.ToList();
        return all.Count(o => o.IsOpen);
    }

    // In-memory lists are not queries.
    public static IEnumerable<Order> OpenInMemory(List<Order> orders) =>
        orders.ToList().Where(o => o.IsOpen);

    private static bool IsOpen(Order order) => order.IsOpen;
}
