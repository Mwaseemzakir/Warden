using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.EntityFrameworkCore.DbContextUsedConcurrentlyAnalyzer>;

namespace Warden.Tests.EntityFrameworkCore;

public class DbContextUsedConcurrentlyTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using Microsoft.EntityFrameworkCore;

        class Order { public int Id { get; set; } }
        class Customer { public int Id { get; set; } }

        abstract class Shop : DbContext
        {
            public abstract DbSet<Order> Orders { get; }
            public abstract DbSet<Customer> Customers { get; }
        }

        interface IShopFactory { Shop CreateDbContext(); }

        class Reports
        {
            private readonly Shop db;

        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.EntityFrameworkCore, Stubs.EntityFrameworkCoreContext);

    // Reported

    [Fact]
    public async Task Two_queries_on_one_context_are_reported()
    {
        await VerifyAsync("""
                async Task LoadAsync(Shop db)
                {
                    await Task.{|WRD2001:WhenAll(db.Orders.ToListAsync(), db.Customers.ToListAsync())|};
                }
            """);
    }

    [Fact]
    public async Task Tasks_started_into_variables_are_reported()
    {
        await VerifyAsync("""
                async Task LoadAsync()
                {
                    var orders = db.Orders.ToListAsync();
                    var customers = db.Customers.ToListAsync();
                    await Task.{|WRD2001:WhenAll(orders, customers)|};
                }
            """);
    }

    [Fact]
    public async Task Query_and_SaveChanges_are_reported()
    {
        await VerifyAsync("""
                Task SaveAndLoadAsync(Shop db) =>
                    Task.{|WRD2001:WhenAny(db.SaveChangesAsync(), db.Orders.FirstOrDefaultAsync(o => o.Id == 1))|};
            """);
    }

    [Fact]
    public async Task One_query_per_item_is_reported()
    {
        await VerifyAsync("""
                Task<Order[]> FindAllAsync(Shop db, int[] ids) =>
                    Task.{|WRD2001:WhenAll(ids.Select(id => db.Orders.FindAsync(id).AsTask()))|};
            """);
    }

    [Fact]
    public async Task One_query_per_item_in_an_async_lambda_is_reported()
    {
        await VerifyAsync("""
                Task<Order[]> FindAllAsync(int[] ids) =>
                    Task.{|WRD2001:WhenAll(ids.Select(async id => await db.Orders.FirstOrDefaultAsync(o => o.Id == id)))|};
            """);
    }

    // Not reported

    [Fact]
    public async Task Different_contexts_are_not_reported()
    {
        await VerifyAsync("""
                async Task LoadAsync(Shop first, Shop second)
                {
                    await Task.WhenAll(first.Orders.ToListAsync(), second.Customers.ToListAsync());
                }
            """);
    }

    [Fact]
    public async Task One_context_per_item_is_not_reported()
    {
        await VerifyAsync("""
                Task<Order[]> FindAllAsync(IShopFactory factory, int[] ids) =>
                    Task.WhenAll(ids.Select(async id =>
                    {
                        using var context = factory.CreateDbContext();
                        return await context.Orders.FirstOrDefaultAsync(o => o.Id == id);
                    }));
            """);
    }

    [Fact]
    public async Task One_query_and_other_work_is_not_reported()
    {
        await VerifyAsync("""
                async Task LoadAsync(Shop db)
                {
                    await Task.WhenAll(db.Orders.ToListAsync(), Task.Delay(100));
                }
            """);
    }

    [Fact]
    public async Task Awaiting_one_after_another_is_not_reported()
    {
        await VerifyAsync("""
                async Task LoadAsync(Shop db)
                {
                    var orders = await db.Orders.ToListAsync();
                    var customers = await db.Customers.ToListAsync();
                }
            """);
    }
}
