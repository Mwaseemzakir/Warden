using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.EntityFrameworkCore.LoadedToUpdateOrDeleteAnalyzer>;

namespace Warden.Tests.EntityFrameworkCore;

public class LoadedToUpdateOrDeleteTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using Microsoft.EntityFrameworkCore;

        class Order
        {
            public int Id { get; set; }
            public bool IsOpen { get; set; }
            public bool IsCancelled { get; set; }
            public decimal Total { get; set; }
            public string Note { get; set; }
            public Customer Customer { get; set; }
        }

        class Customer { public string Name { get; set; } }

        abstract class Shop : DbContext
        {
            public abstract DbSet<Order> Orders { get; }

        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.EntityFrameworkCore, Stubs.EntityFrameworkCoreContext);

    // Reported

    [Fact]
    public async Task RemoveRange_of_a_query_is_reported()
    {
        await VerifyAsync("""
                void Purge()
                {
                    Orders.{|WRD1007:RemoveRange(Orders.Where(o => o.IsCancelled))|};
                    SaveChanges();
                }
            """);
    }

    [Fact]
    public async Task RemoveRange_of_a_loaded_list_is_reported()
    {
        await VerifyAsync("""
                async Task PurgeAsync()
                {
                    var cancelled = await Orders.Where(o => o.IsCancelled).ToListAsync();
                    Orders.{|WRD1007:RemoveRange(cancelled)|};
                    await SaveChangesAsync();
                }
            """);
    }

    [Fact]
    public async Task Loop_that_only_sets_properties_is_reported()
    {
        await VerifyAsync("""
                void CloseAll(string note)
                {
                    {|WRD1007:foreach (var order in Orders.Where(o => o.IsOpen))|}
                    {
                        order.IsOpen = false;
                        order.Total *= 1.1m;
                        order.Note = note;
                    }

                    SaveChanges();
                }
            """);
    }

    [Fact]
    public async Task Loop_over_a_loaded_list_is_reported()
    {
        await VerifyAsync("""
                async Task CloseAllAsync()
                {
                    var open = await Orders.Where(o => o.IsOpen).ToListAsync();
                    {|WRD1007:foreach (var order in open)|}
                    {
                        order.IsOpen = false;
                    }

                    await SaveChangesAsync();
                }
            """);
    }

    // Not reported

    [Fact]
    public async Task RemoveRange_of_a_parameter_is_not_reported()
    {
        await VerifyAsync("""
                void Purge(IEnumerable<Order> orders)
                {
                    Orders.RemoveRange(orders);
                    SaveChanges();
                }
            """);
    }

    [Fact]
    public async Task Loaded_list_used_after_the_loop_is_not_reported()
    {
        await VerifyAsync("""
                List<Order> CloseAll()
                {
                    var open = Orders.Where(o => o.IsOpen).ToList();
                    foreach (var order in open)
                    {
                        order.IsOpen = false;
                    }

                    SaveChanges();
                    return open;
                }
            """);
    }

    [Fact]
    public async Task Loop_with_a_method_call_is_not_reported()
    {
        await VerifyAsync("""
                void CloseAll()
                {
                    foreach (var order in Orders.Where(o => o.IsOpen))
                    {
                        order.Note = Describe(order);
                    }

                    SaveChanges();
                }

                static string Describe(Order order) => order.Id.ToString();
            """);
    }

    [Fact]
    public async Task Loop_that_sets_a_navigation_is_not_reported()
    {
        await VerifyAsync("""
                void Reassign(Customer customer)
                {
                    foreach (var order in Orders.Where(o => o.IsOpen))
                    {
                        order.Customer = customer;
                    }

                    SaveChanges();
                }
            """);
    }

    [Fact]
    public async Task Loop_without_SaveChanges_after_it_is_not_reported()
    {
        await VerifyAsync("""
                void Preview()
                {
                    foreach (var order in Orders.Where(o => o.IsOpen))
                    {
                        order.IsOpen = false;
                    }
                }
            """);
    }

    [Fact]
    public async Task Loop_over_an_in_memory_list_is_not_reported()
    {
        await VerifyAsync("""
                void CloseAll(List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        order.IsOpen = false;
                    }

                    SaveChanges();
                }
            """);
    }

    [Fact]
    public async Task Nothing_is_reported_before_Entity_Framework_Core_7()
    {
        // No ExecuteDelete in the stubs: the project cannot use the bulk operations.
        const string oldEntityFrameworkCore = """
            namespace Microsoft.EntityFrameworkCore
            {
                using System.Collections.Generic;
                using System.Linq;

                public abstract class DbSet<T> : IQueryable<T> where T : class
                {
                    public abstract System.Type ElementType { get; }
                    public abstract System.Linq.Expressions.Expression Expression { get; }
                    public abstract IQueryProvider Provider { get; }
                    public abstract IEnumerator<T> GetEnumerator();
                    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
                    public virtual void RemoveRange(IEnumerable<T> entities) { }
                }

                public class DbContext
                {
                    public virtual int SaveChanges() => 0;
                }
            }
            """;

        await Verify.VerifyAnalyzerAsync(
            """
            using System.Linq;
            using Microsoft.EntityFrameworkCore;

            class Order { public bool IsCancelled { get; set; } }

            abstract class Shop : DbContext
            {
                public abstract DbSet<Order> Orders { get; }

                void Purge()
                {
                    Orders.RemoveRange(Orders.Where(o => o.IsCancelled));
                    SaveChanges();
                }
            }
            """,
            oldEntityFrameworkCore);
    }
}
