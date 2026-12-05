using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Warden.Sample.Data;

namespace Warden.Sample.Performance;

/// <summary>
/// WRD1004: SaveChanges on every iteration of a loop. Each call is a database round trip and a transaction of its own.
/// </summary>
public static class Wrd1004SaveChangesInLoop
{
    // ---- Reported ----

    public static int CloseOpenOrders(ShopContext db)
    {
        var orders = db.Orders.Where(o => o.IsOpen).ToList();
        foreach (var order in orders)
        {
            order.IsOpen = false;
            db.SaveChanges(); // expect: WRD1004
        }

        return orders.Count;
    }

    public static async Task ImportAsync(ShopContext db, IEnumerable<Customer> customers)
    {
        foreach (var customer in customers)
        {
            db.Customers.Add(customer);
            await db.SaveChangesAsync(); // expect: WRD1004
        }
    }

    // ---- Fixed: one SaveChanges after the loop, one transaction ----

    public static int CloseOpenOrdersFixed(ShopContext db)
    {
        var orders = db.Orders.Where(o => o.IsOpen).ToList();
        foreach (var order in orders)
        {
            order.IsOpen = false;
        }

        db.SaveChanges();
        return orders.Count;
    }

    // ---- Not reported ----

    /// <summary>Saving every 500 items keeps memory flat on a large import.</summary>
    public static async Task ImportEveryFiveHundredAsync(ShopContext db, IEnumerable<Customer> customers)
    {
        var count = 0;
        foreach (var customer in customers)
        {
            db.Customers.Add(customer);
            if (++count % 500 == 0)
            {
                await db.SaveChangesAsync();
            }
        }

        await db.SaveChangesAsync();
    }

    public static void ImportInBatches(ShopContext db, IEnumerable<Customer> customers)
    {
        foreach (var batch in customers.Chunk(500))
        {
            db.Customers.AddRange(batch);
            db.SaveChanges();
        }
    }

    /// <summary>Each item is saved on its own on purpose, so one bad row does not undo the others.</summary>
    public static int ImportEachOnItsOwn(ShopContext db, IEnumerable<Customer> customers)
    {
        var failed = 0;
        foreach (var customer in customers)
        {
            try
            {
                db.Customers.Add(customer);
                db.SaveChanges();
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                failed++;
            }
        }

        return failed;
    }

    public static async Task DrainAsync(ShopContext db, Queue<Order> pending)
    {
        while (pending.Count > 0)
        {
            db.Orders.Add(pending.Dequeue());
            await db.SaveChangesAsync();
        }
    }

    public static Action[] Deferred(ShopContext db, IEnumerable<Order> orders) =>
        orders.Select(order => (Action)(() => db.SaveChanges())).ToArray();
}
