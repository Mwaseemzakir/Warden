using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Warden.Sample.Data;

namespace Warden.Sample.Performance;

/// <summary>
/// WRD1007: rows loaded into memory only to be deleted, or only to have a column set. The database can do both in
/// one statement, without reading the rows or tracking them.
/// </summary>
public static class Wrd1007LoadedToUpdateOrDelete
{
    // ---- Reported ----

    public static int DeleteClosed(ShopContext db)
    {
        var closed = db.Orders.Where(o => !o.IsOpen).ToList();
        db.Orders.RemoveRange(closed); // expect: WRD1007
        return db.SaveChanges();
    }

    public static int CloseAll(ShopContext db)
    {
        foreach (var order in db.Orders.Where(o => o.IsOpen).ToList()) // expect: WRD1007
        {
            order.IsOpen = false;
        }

        return db.SaveChanges();
    }

    // ---- Fixed: one statement each, nothing loaded ----

    public static int DeleteClosedFixed(ShopContext db) =>
        db.Orders.Where(o => !o.IsOpen).ExecuteDelete();

    public static int CloseAllFixed(ShopContext db) =>
        db.Orders.Where(o => o.IsOpen).ExecuteUpdate(setters => setters.SetProperty(o => o.IsOpen, false));

    // ---- Not reported ----

    /// <summary>The new value is worked out in C# for each row, so the rows have to be loaded.</summary>
    public static int Reprice(ShopContext db)
    {
        foreach (var order in db.Orders.Where(o => o.IsOpen).ToList())
        {
            order.Total = PriceWithDiscount(order);
        }

        return db.SaveChanges();
    }

    /// <summary>The loaded rows are also used for something else.</summary>
    public static List<Order> DeleteAndReturn(ShopContext db)
    {
        var closed = db.Orders.Where(o => !o.IsOpen).ToList();
        db.Orders.RemoveRange(closed);
        db.SaveChanges();
        return closed;
    }

    /// <summary>The entities come from the caller, not from a query here.</summary>
    public static int DeleteThese(ShopContext db, List<Order> orders)
    {
        db.Orders.RemoveRange(orders);
        return db.SaveChanges();
    }

    private static decimal PriceWithDiscount(Order order) => order.Total * 0.9m;
}
