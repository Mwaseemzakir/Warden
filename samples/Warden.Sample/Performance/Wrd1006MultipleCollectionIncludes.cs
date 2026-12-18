using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Warden.Sample.Data;

namespace Warden.Sample.Performance;

/// <summary>
/// WRD1006: two collections included side by side in one query. The SQL joins both, so every customer row is repeated
/// once per order times once per address: a customer with 50 orders and 4 addresses comes back as 200 rows.
/// </summary>
public static class Wrd1006MultipleCollectionIncludes
{
    // ---- Reported ----

    public static List<Customer> WithOrdersAndAddresses(ShopContext db) =>
        db.Customers
            .Include(c => c.Orders)
            .Include(c => c.Addresses) // expect: WRD1006
            .ToList();

    // ---- Fixed: one SQL query per collection ----

    public static List<Customer> WithOrdersAndAddressesSplit(ShopContext db) =>
        db.Customers
            .Include(c => c.Orders)
            .Include(c => c.Addresses)
            .AsSplitQuery()
            .ToList();

    // ---- Not reported ----

    /// <summary>One collection: no repeated rows to multiply.</summary>
    public static List<Customer> WithOrders(ShopContext db) =>
        db.Customers.Include(c => c.Orders).ToList();

    /// <summary>A collection, then a reference under it: one path, not two side by side.</summary>
    public static List<Customer> WithOrdersAndTheirCustomer(ShopContext db) =>
        db.Customers
            .Include(c => c.Orders)
            .ThenInclude(o => o.Customer)
            .ToList();

    /// <summary>AsSingleQuery says the single query is wanted, for example for a consistent snapshot.</summary>
    public static List<Customer> SingleQueryOnPurpose(ShopContext db) =>
        db.Customers
            .Include(c => c.Orders)
            .Include(c => c.Addresses)
            .AsSingleQuery()
            .ToList();
}
