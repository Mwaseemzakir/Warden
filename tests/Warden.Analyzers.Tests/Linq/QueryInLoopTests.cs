using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Linq.QueryInLoopAnalyzer>;

namespace Warden.Tests.Linq;

public class QueryInLoopTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using Microsoft.EntityFrameworkCore;

        class Customer
        {
            public int Id { get; set; }
        }

        class Order
        {
            public int Id { get; set; }
            public int CustomerId { get; set; }
        }

        class Queries
        {
            DbSet<Customer> Customers = null;
            DbSet<Order> Orders = null;

        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.EntityFrameworkCore);

    // Reported

    [Fact]
    public async Task Queryable_operator_using_the_loop_variable_is_reported()
    {
        await VerifyAsync("""
                void Run(List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        var customer = Customers.{|WRD1003:First(c => c.Id == order.CustomerId)|};
                    }
                }
            """);
    }

    [Fact]
    public async Task ToList_using_the_loop_variable_is_reported()
    {
        await VerifyAsync("""
                void Run(List<Customer> customers)
                {
                    foreach (var customer in customers)
                    {
                        var orders = Orders.Where(o => o.CustomerId == customer.Id).{|WRD1003:ToList()|};
                    }
                }
            """);
    }

    [Fact]
    public async Task Async_query_is_reported()
    {
        await VerifyAsync("""
                async Task Run(List<Customer> customers)
                {
                    foreach (var customer in customers)
                    {
                        var orders = await Orders.Where(o => o.CustomerId == customer.Id).{|WRD1003:ToListAsync()|};
                        var hasAny = await Orders.{|WRD1003:AnyAsync(o => o.CustomerId == customer.Id)|};
                    }
                }
            """);
    }

    [Fact]
    public async Task Find_is_reported()
    {
        await VerifyAsync("""
                async Task Run(List<int> ids)
                {
                    foreach (var id in ids)
                    {
                        var customer = Customers.{|WRD1003:Find(id)|};
                        var same = await Customers.{|WRD1003:FindAsync(id)|};
                    }
                }
            """);
    }

    [Fact]
    public async Task Variable_declared_in_the_loop_is_reported()
    {
        await VerifyAsync("""
                void Run(List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        var customerId = order.CustomerId;
                        var count = Orders.{|WRD1003:Count(o => o.CustomerId == customerId)|};
                    }
                }
            """);
    }

    [Fact]
    public async Task Inner_foreach_over_a_query_is_reported()
    {
        await VerifyAsync("""
                void Run(List<Customer> customers)
                {
                    foreach (var customer in customers)
                    {
                        foreach (var order in {|WRD1003:Orders.Where(o => o.CustomerId == customer.Id)|})
                        {
                        }
                    }
                }
            """);
    }

    [Fact]
    public async Task ExecuteDelete_is_reported()
    {
        await VerifyAsync("""
                async Task Run(List<int> customerIds)
                {
                    foreach (var customerId in customerIds)
                    {
                        await Orders.Where(o => o.CustomerId == customerId).{|WRD1003:ExecuteDeleteAsync()|};
                    }
                }
            """);
    }

    // Not reported

    [Fact]
    public async Task For_and_while_loops_are_not_reported()
    {
        // Usually paging, which is the right way to read a large table.
        await VerifyAsync("""
                void Run()
                {
                    for (var page = 0; page < 10; page++)
                    {
                        var orders = Orders.Skip(page * 100).Take(100).ToList();
                    }

                    var skip = 0;
                    while (skip < 1000)
                    {
                        var orders = Orders.Skip(skip).Take(100).ToList();
                        skip += 100;
                    }
                }
            """);
    }

    [Fact]
    public async Task Query_that_does_not_use_the_loop_is_not_reported()
    {
        // Wasteful but not N+1: the result is the same every time. Hoisting it is a different fix.
        await VerifyAsync("""
                void Run(List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        var total = Orders.Count();
                    }
                }
            """);
    }

    [Fact]
    public async Task Query_before_the_loop_is_not_reported()
    {
        await VerifyAsync("""
                void Run(List<Order> orders)
                {
                    var ids = orders.Select(o => o.CustomerId).ToList();
                    var customers = Customers.Where(c => ids.Contains(c.Id)).ToList();
                    foreach (var order in orders)
                    {
                        var customer = customers.First(c => c.Id == order.CustomerId);
                    }
                }
            """);
    }

    [Fact]
    public async Task Batched_loop_is_not_reported()
    {
        await VerifyAsync("""
                void Run(List<int> ids)
                {
                    foreach (var batch in ids.Chunk(500))
                    {
                        var customers = Customers.Where(c => batch.Contains(c.Id)).ToList();
                    }
                }
            """);
    }

    [Fact]
    public async Task Building_a_query_without_running_it_is_not_reported()
    {
        await VerifyAsync("""
                IQueryable<Order> Run(List<int> ids)
                {
                    IQueryable<Order> query = Orders;
                    foreach (var id in ids)
                    {
                        query = query.Where(o => o.CustomerId != id);
                    }

                    return query;
                }
            """);
    }

    [Fact]
    public async Task Adding_entities_is_not_reported()
    {
        await VerifyAsync("""
                async Task Run(List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        Orders.Add(order);
                        await Orders.AddAsync(order);
                    }
                }
            """);
    }

    [Fact]
    public async Task Query_inside_a_lambda_is_not_reported()
    {
        await VerifyAsync("""
                void Run(List<Order> orders)
                {
                    foreach (var order in orders)
                    {
                        Func<Customer> load = () => Customers.First(c => c.Id == order.CustomerId);
                    }
                }
            """);
    }

    [Fact]
    public async Task In_memory_list_inside_a_loop_is_not_reported()
    {
        await VerifyAsync("""
                void Run(List<Order> orders, List<Customer> customers)
                {
                    foreach (var order in orders)
                    {
                        var customer = customers.First(c => c.Id == order.CustomerId);
                    }
                }
            """);
    }

    // Configured query methods (warden.query_methods)

    private const string Repository = """
        interface ICustomerRepository
        {
            Customer GetById(int id);
            System.Threading.Tasks.Task<Customer> FindAsync(int id);
        }

        class CustomerRepository : ICustomerRepository
        {
            public Customer GetById(int id) => null;
            public System.Threading.Tasks.Task<Customer> FindAsync(int id) => null;
        }
        """;

    [Fact]
    public async Task Configured_interface_method_is_reported_on_every_implementation()
    {
        await Verify.VerifyAnalyzerWithOptionsAsync(
            Code("""
                void Run(List<Order> orders, CustomerRepository repository)
                {
                    foreach (var order in orders)
                    {
                        var customer = repository.{|WRD1003:GetById(order.CustomerId)|};
                    }
                }
            """),
            "warden.query_methods = ICustomerRepository.GetById",
            Stubs.EntityFrameworkCore,
            Repository);
    }

    [Fact]
    public async Task Configured_wildcard_matches_async_methods()
    {
        await Verify.VerifyAnalyzerWithOptionsAsync(
            Code("""
                async Task Run(List<Order> orders, ICustomerRepository repository)
                {
                    foreach (var order in orders)
                    {
                        var customer = await repository.{|WRD1003:FindAsync(order.CustomerId)|};
                    }
                }
            """),
            "warden.query_methods = *Repository.Find*, Other.Method",
            Stubs.EntityFrameworkCore,
            Repository);
    }

    [Fact]
    public async Task Repository_method_is_not_reported_without_configuration()
    {
        await Verify.VerifyAnalyzerAsync(
            Code("""
                void Run(List<Order> orders, ICustomerRepository repository)
                {
                    foreach (var order in orders)
                    {
                        var customer = repository.GetById(order.CustomerId);
                    }
                }
            """),
            Stubs.EntityFrameworkCore,
            Repository);
    }

    [Fact]
    public async Task Configured_method_that_does_not_use_the_loop_is_not_reported()
    {
        await Verify.VerifyAnalyzerWithOptionsAsync(
            Code("""
                void Run(List<Order> orders, ICustomerRepository repository)
                {
                    foreach (var order in orders)
                    {
                        var admin = repository.GetById(1);
                    }
                }
            """),
            "warden.query_methods = ICustomerRepository.GetById",
            Stubs.EntityFrameworkCore,
            Repository);
    }
}
