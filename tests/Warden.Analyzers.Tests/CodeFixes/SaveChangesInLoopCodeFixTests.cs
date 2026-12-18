using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpCodeFixVerifier<
    Warden.EntityFrameworkCore.SaveChangesInLoopAnalyzer,
    Warden.EntityFrameworkCore.SaveChangesInLoopCodeFixProvider>;

namespace Warden.Tests.CodeFixes;

public class SaveChangesInLoopCodeFixTests
{
    private static string Code(string body) => $$"""
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Microsoft.EntityFrameworkCore;

        class Order { public bool IsOpen { get; set; } }

        class Service
        {
        {{body}}
        }
        """;

    [Fact]
    public async Task SaveChanges_moves_after_the_loop()
    {
        var source = Code("""
                void Close(DbContext db, List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        order.IsOpen = false;
                        db.{|WRD1004:SaveChanges()|};
                    }
                }
            """);

        var fixedSource = Code("""
                void Close(DbContext db, List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        order.IsOpen = false;
                    }

                    db.SaveChanges();
                }
            """);

        await Verify.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.EntityFrameworkCoreContext);
    }

    [Fact]
    public async Task Awaited_call_keeps_its_await()
    {
        var source = Code("""
                async Task CloseAsync(DbContext db, List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        db.Add(order);
                        await db.{|WRD1004:SaveChangesAsync()|}.ConfigureAwait(false);
                    }

                    return;
                }
            """);

        var fixedSource = Code("""
                async Task CloseAsync(DbContext db, List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        db.Add(order);
                    }

                    await db.SaveChangesAsync().ConfigureAwait(false);

                    return;
                }
            """);

        await Verify.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.EntityFrameworkCoreContext);
    }

    [Fact]
    public async Task Loop_with_a_return_gets_no_fix()
    {
        var source = Code("""
                void Close(DbContext db, List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        if (order == null)
                        {
                            return;
                        }

                        db.{|WRD1004:SaveChanges()|};
                    }
                }
            """);

        await Verify.VerifyNoCodeFixWithStubsAsync(source, Stubs.EntityFrameworkCoreContext);
    }

    [Fact]
    public async Task Result_that_is_used_gets_no_fix()
    {
        var source = Code("""
                int Close(DbContext db, List<Order> orders)
                {
                    var saved = 0;
                    foreach (var order in orders)
                    {
                        saved += db.{|WRD1004:SaveChanges()|};
                    }

                    return saved;
                }
            """);

        await Verify.VerifyNoCodeFixWithStubsAsync(source, Stubs.EntityFrameworkCoreContext);
    }

    [Fact]
    public async Task Context_declared_in_the_loop_gets_no_fix()
    {
        var source = Code("""
                void Close(List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        var db = new DbContext();
                        db.{|WRD1004:SaveChanges()|};
                    }
                }
            """);

        await Verify.VerifyNoCodeFixWithStubsAsync(source, Stubs.EntityFrameworkCoreContext);
    }
}
