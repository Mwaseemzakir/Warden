using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.EntityFrameworkCore.SaveChangesInLoopAnalyzer>;

namespace Warden.Tests.EntityFrameworkCore;

public class SaveChangesInLoopTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using Microsoft.EntityFrameworkCore;

        class Order { public int Id { get; set; } public bool IsOpen { get; set; } }

        class ShopContext : DbContext { }

        class Orders
        {
        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.EntityFrameworkCoreContext);

    // Reported

    [Fact]
    public async Task SaveChanges_in_foreach_is_reported()
    {
        await VerifyAsync("""
                void Close(ShopContext db, List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        order.IsOpen = false;
                        db.{|WRD1004:SaveChanges()|};
                    }
                }
            """);
    }

    [Fact]
    public async Task SaveChangesAsync_in_foreach_is_reported()
    {
        await VerifyAsync("""
                async Task ImportAsync(ShopContext db, IEnumerable<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        db.Add(order);
                        await db.{|WRD1004:SaveChangesAsync()|};
                    }
                }
            """);
    }

    [Fact]
    public async Task SaveChanges_with_an_argument_is_reported()
    {
        await VerifyAsync("""
                void Close(ShopContext db, Order[] orders)
                {
                    foreach (var order in orders)
                    {
                        db.{|WRD1004:SaveChanges(acceptAllChangesOnSuccess: true)|};
                    }
                }
            """);
    }

    [Fact]
    public async Task SaveChanges_in_a_using_block_in_the_loop_is_reported()
    {
        await VerifyAsync("""
                void Close(Func<ShopContext> createContext, List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        using (var db = createContext())
                        {
                            db.Add(order);
                            db.{|WRD1004:SaveChanges()|};
                        }
                    }
                }
            """);
    }

    [Fact]
    public async Task SaveChanges_called_inside_the_context_is_reported()
    {
        await VerifyAsync("""
                class ImportContext : DbContext
                {
                    public void Import(List<Order> orders)
                    {
                        foreach (var order in orders)
                        {
                            Add(order);
                            {|WRD1004:SaveChanges()|};
                        }
                    }
                }
            """);
    }

    // Not reported

    [Fact]
    public async Task SaveChanges_after_the_loop_is_not_reported()
    {
        await VerifyAsync("""
                void Close(ShopContext db, List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        order.IsOpen = false;
                    }

                    db.SaveChanges();
                }
            """);
    }

    [Fact]
    public async Task Saving_every_n_items_is_not_reported()
    {
        await VerifyAsync("""
                void Import(ShopContext db, List<Order> orders)
                {
                    var count = 0;
                    foreach (var order in orders)
                    {
                        db.Add(order);
                        if (++count % 500 == 0)
                        {
                            db.SaveChanges();
                        }
                    }

                    db.SaveChanges();
                }
            """);
    }

    [Fact]
    public async Task Saving_each_item_in_a_try_is_not_reported()
    {
        await VerifyAsync("""
                void Import(ShopContext db, List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        try
                        {
                            db.Add(order);
                            db.SaveChanges();
                        }
                        catch (InvalidOperationException)
                        {
                        }
                    }
                }
            """);
    }

    [Fact]
    public async Task Loop_over_batches_is_not_reported()
    {
        await VerifyAsync("""
                void Import(ShopContext db, List<Order> orders)
                {
                    foreach (var batch in orders.Chunk(500))
                    {
                        foreach (var order in batch)
                        {
                            db.Add(order);
                        }

                        db.SaveChanges();
                    }
                }
            """);
    }

    [Fact]
    public async Task While_loop_worker_is_not_reported()
    {
        await VerifyAsync("""
                async Task RunAsync(ShopContext db, Queue<Order> queue)
                {
                    while (queue.Count > 0)
                    {
                        db.Add(queue.Dequeue());
                        await db.SaveChangesAsync();
                    }
                }
            """);
    }

    [Fact]
    public async Task SaveChanges_in_a_lambda_in_the_loop_is_not_reported()
    {
        await VerifyAsync("""
                void Schedule(ShopContext db, List<Order> orders, List<Action> work)
                {
                    foreach (var order in orders)
                    {
                        work.Add(() => db.SaveChanges());
                    }
                }
            """);
    }

    [Fact]
    public async Task SaveChanges_on_a_type_that_is_not_a_DbContext_is_not_reported()
    {
        await VerifyAsync("""
                class Repository { public void SaveChanges() { } }

                void Close(Repository repository, List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        repository.SaveChanges();
                    }
                }
            """);
    }
}
