using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Warden.Sample.Data;

namespace Warden.Sample.Performance;

/// <summary>
/// WRD1003: a query inside a foreach loop uses the loop variable, so it runs once per item (N+1 queries).
/// </summary>
public static class Wrd1003QueryInLoop
{
    // ---- Reported ----

    public static Dictionary<int, string> CustomerNamePerOrder(ShopContext db)
    {
        var names = new Dictionary<int, string>();
        foreach (var order in db.Orders.ToList())
        {
            var customer = db.Customers.First(c => c.Id == order.CustomerId); // expect: WRD1003
            names[order.Id] = customer.Name;
        }

        return names;
    }

    public static Dictionary<string, int> OrderCountPerCustomer(ShopContext db, List<Customer> customers)
    {
        var counts = new Dictionary<string, int>();
        foreach (var customer in customers)
        {
            var orders = db.Orders.Where(o => o.CustomerId == customer.Id).ToList(); // expect: WRD1003
            counts[customer.Name] = orders.Count;
        }

        return counts;
    }

    public static async Task<List<string>> CustomersWithOpenOrdersAsync(ShopContext db, List<Customer> customers)
    {
        var names = new List<string>();
        foreach (var customer in customers)
        {
            if (await db.Orders.AnyAsync(o => o.CustomerId == customer.Id && o.IsOpen)) // expect: WRD1003
            {
                names.Add(customer.Name);
            }

            // A multi-line query is reported on the line of the call that runs it.
            var latest = await db.Orders
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync(o => o.CustomerId == customer.Id); // expect: WRD1003
            var all = await db.Orders.Where(o => o.CustomerId == customer.Id).ToListAsync(); // expect: WRD1003
        }

        return names;
    }

    public static async Task<List<Customer>> CustomersByIdAsync(ShopContext db, List<int> ids)
    {
        var customers = new List<Customer>();
        foreach (var id in ids)
        {
            var customer = db.Customers.Find(id); // expect: WRD1003
            var same = await db.Customers.FindAsync(id); // expect: WRD1003
            customers.Add(customer!);
        }

        return customers;
    }

    public static async Task<Dictionary<int, int>> CountsFromLoopVariableAsync(ShopContext db, List<Order> orders)
    {
        var counts = new Dictionary<int, int>();
        foreach (var order in orders)
        {
            var customerId = order.CustomerId;
            counts[order.Id] = await db.Orders.CountAsync(o => o.CustomerId == customerId); // expect: WRD1003
        }

        return counts;
    }

    public static decimal TotalOfOpenOrders(ShopContext db, List<Customer> customers)
    {
        var total = 0m;
        foreach (var customer in customers)
        {
            foreach (var order in db.Orders.Where(o => o.CustomerId == customer.Id && o.IsOpen)) // expect: WRD1003
            {
                total += order.Total;
            }
        }

        return total;
    }

    // Not called: the in-memory provider cannot run ExecuteDelete. Shown for the analyzer only.
    public static async Task DeleteClosedOrdersAsync(ShopContext db, List<int> customerIds)
    {
        foreach (var customerId in customerIds)
        {
            await db.Orders.Where(o => o.CustomerId == customerId && !o.IsOpen).ExecuteDeleteAsync(); // expect: WRD1003
        }
    }

    // ---- Not reported ----

    // The fix for all of the above: one query before the loop.
    public static async Task<Dictionary<int, string>> CustomerNamePerOrderFixedAsync(ShopContext db)
    {
        var orders = await db.Orders.Include(o => o.Customer).ToListAsync();
        return orders.ToDictionary(o => o.Id, o => o.Customer!.Name);
    }

    public static async Task<List<Customer>> CustomersByIdFixedAsync(ShopContext db, List<int> ids)
    {
        return await db.Customers.Where(c => ids.Contains(c.Id)).ToListAsync();
    }

    // Wasteful, but the same result each time: not N+1.
    public static int SameQueryEachTime(ShopContext db, List<Order> orders)
    {
        var total = 0;
        foreach (var order in orders)
        {
            total += db.Orders.Count();
        }

        return total;
    }

    // Batches are loaded on purpose.
    public static List<Customer> CustomersInBatches(ShopContext db, List<int> ids)
    {
        var customers = new List<Customer>();
        foreach (var batch in ids.Chunk(500))
        {
            customers.AddRange(db.Customers.Where(c => batch.Contains(c.Id)).ToList());
        }

        return customers;
    }

    // Building a query does not run it.
    public static IQueryable<Order> ExcludeCustomers(ShopContext db, List<int> customerIds)
    {
        IQueryable<Order> query = db.Orders;
        foreach (var customerId in customerIds)
        {
            query = query.Where(o => o.CustomerId != customerId);
        }

        return query;
    }

    // Adding entities does not go to the database until SaveChanges.
    public static async Task AddOrdersAsync(ShopContext db, List<Order> orders)
    {
        foreach (var order in orders)
        {
            await db.Orders.AddAsync(order);
        }
    }

    // A lambda may run later, or never.
    public static List<Func<Customer>> DeferredLookups(ShopContext db, List<Order> orders)
    {
        var lookups = new List<Func<Customer>>();
        foreach (var order in orders)
        {
            lookups.Add(() => db.Customers.First(c => c.Id == order.CustomerId));
        }

        return lookups;
    }

    // for and while loops are usually paging, which is fine.
    public static List<Order> AllInPages(ShopContext db)
    {
        var all = new List<Order>();
        for (var page = 0; ; page++)
        {
            var orders = db.Orders.OrderBy(o => o.Id).Skip(page * 2).Take(2).ToList();
            if (orders.Count == 0)
            {
                return all;
            }

            all.AddRange(orders);
        }
    }

    // In-memory lists are not queries.
    public static List<Customer> InMemoryLookup(List<Order> orders, List<Customer> customers)
    {
        var result = new List<Customer>();
        foreach (var order in orders)
        {
            result.Add(customers.First(c => c.Id == order.CustomerId));
        }

        return result;
    }
}
