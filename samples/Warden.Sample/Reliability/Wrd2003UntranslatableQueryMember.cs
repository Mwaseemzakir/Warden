using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Warden.Sample.Data;

namespace Warden.Sample.Reliability;

/// <summary>
/// WRD2003: a query that filters or sorts on something only C# knows: a computed property, or a method of your own.
/// A relational provider cannot turn it into SQL and throws "could not be translated" when the query runs, which a
/// test against the in-memory provider never shows.
/// </summary>
public static class Wrd2003UntranslatableQueryMember
{
    // ---- Reported ----

    public static List<Order> Large(ShopContext db) =>
        db.Orders.Where(o => o.IsLarge).ToList(); // expect: WRD2003

    public static List<Order> Recent(ShopContext db) =>
        db.Orders.Where(o => IsRecent(o)).ToList(); // expect: WRD2003

    public static List<Customer> Named(ShopContext db, string name) =>
        db.Customers.Where(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList(); // expect: WRD2003

    // ---- Fixed: written with columns, which become SQL ----

    public static List<Order> LargeFixed(ShopContext db) =>
        db.Orders.Where(o => o.Total > 100m).ToList();

    public static List<Order> RecentFixed(ShopContext db)
    {
        var since = DateTime.UtcNow.AddDays(-30);
        return db.Orders.Where(o => o.CreatedAt >= since).ToList();
    }

    /// <summary>Case-insensitive or not is up to the column's collation in SQL.</summary>
    public static List<Customer> NamedFixed(ShopContext db, string name) =>
        db.Customers.Where(c => c.Name == name).ToList();

    // ---- Not reported ----

    /// <summary>The method does not use the row, so EF Core runs it once, before the query, and sends the result.</summary>
    public static List<Order> SinceStartOfMonth(ShopContext db) =>
        db.Orders.Where(o => o.CreatedAt >= StartOfMonth()).ToList();

    /// <summary>A projection runs its last Select in C#, so a computed property is fine there.</summary>
    public static List<bool> LargeFlags(ShopContext db) =>
        db.Orders.Select(o => o.IsLarge).ToList();

    private static bool IsRecent(Order order) => order.CreatedAt >= DateTime.UtcNow.AddDays(-30);

    private static DateTime StartOfMonth() => new(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
}
