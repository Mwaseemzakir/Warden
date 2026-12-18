using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;

namespace Warden.Sample.Data;

public sealed class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<Order> Orders { get; set; } = [];
    public List<Address> Addresses { get; set; } = [];
}

public sealed class Address
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public string City { get; set; } = string.Empty;
}

public sealed class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public bool IsOpen { get; set; }
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>Computed in C#, so not a column: a query cannot filter on it in SQL.</summary>
    public bool IsLarge => Total > 100m;
}

public sealed class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Order> Orders => Set<Order>();

    public static ShopContext CreateSeeded()
    {
        var options = new DbContextOptionsBuilder<ShopContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var db = new ShopContext(options);
        var ada = new Customer { Id = 1, Name = "Ada" };
        var grace = new Customer { Id = 2, Name = "Grace" };
        var linus = new Customer { Id = 3, Name = "Linus" };
        db.Customers.AddRange(ada, grace, linus);

        var created = new DateTime(2026, 1, 1);
        db.Orders.AddRange(
            new Order { Id = 1, Customer = ada, IsOpen = true, Total = 120m, CreatedAt = created },
            new Order { Id = 2, Customer = ada, IsOpen = false, Total = 80m, CreatedAt = created.AddDays(1) },
            new Order { Id = 3, Customer = grace, IsOpen = true, Total = 45m, CreatedAt = created.AddDays(2) },
            new Order { Id = 4, Customer = linus, IsOpen = true, Total = 300m, CreatedAt = created.AddDays(3) });
        db.SaveChanges();
        return db;
    }
}
