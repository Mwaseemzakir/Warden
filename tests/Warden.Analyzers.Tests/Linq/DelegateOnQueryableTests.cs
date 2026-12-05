using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Linq.DelegateOnQueryableAnalyzer>;

namespace Warden.Tests.Linq;

public class DelegateOnQueryableTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Linq.Expressions;

        class Order
        {
            public int Id { get; set; }
            public bool IsOpen { get; set; }
        }

        class Queries
        {
            static bool IsOpen(Order o) => o.IsOpen;
            static string Label(Order o) => o.Id.ToString();

        {{body}}
        }
        """;

    // Reported

    [Fact]
    public async Task Method_group_predicate_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                IEnumerable<Order> Open(IQueryable<Order> orders) => orders.{|WRD1002:Where(IsOpen)|};
            """));
    }

    [Fact]
    public async Task Func_variable_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                IEnumerable<Order> Open(IQueryable<Order> orders)
                {
                    Func<Order, bool> isOpen = o => o.IsOpen;
                    return orders.{|WRD1002:Where(isOpen)|};
                }
            """));
    }

    [Fact]
    public async Task Func_parameter_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                int Count(IQueryable<Order> orders, Func<Order, bool> filter) => orders.{|WRD1002:Count(filter)|};
            """));
    }

    [Fact]
    public async Task Method_group_projection_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                IEnumerable<string> Labels(IQueryable<Order> orders) => orders.{|WRD1002:Select(Label)|};
            """));
    }

    [Fact]
    public async Task Delegate_after_a_translated_operator_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                IEnumerable<Order> Open(IQueryable<Order> orders) => orders.OrderBy(o => o.Id).{|WRD1002:Where(IsOpen)|};
            """));
    }

    // Not reported

    [Fact]
    public async Task Lambda_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                IQueryable<Order> Open(IQueryable<Order> orders) => orders.Where(o => o.IsOpen);
            """));
    }

    [Fact]
    public async Task Expression_variable_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                IQueryable<Order> Open(IQueryable<Order> orders)
                {
                    Expression<Func<Order, bool>> isOpen = o => o.IsOpen;
                    return orders.Where(isOpen);
                }
            """));
    }

    [Fact]
    public async Task In_memory_collection_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                IEnumerable<Order> Open(List<Order> orders) => orders.Where(IsOpen);
            """));
    }

    [Fact]
    public async Task AsEnumerable_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                IEnumerable<Order> Open(IQueryable<Order> orders) => orders.AsEnumerable().Where(IsOpen);
            """));
    }

    [Fact]
    public async Task Methods_Queryable_does_not_have_are_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                List<Order> All(IQueryable<Order> orders) => orders.ToList();
                Dictionary<int, Order> ById(IQueryable<Order> orders) => orders.ToDictionary(o => o.Id);
            """));
    }

    [Fact]
    public async Task Explicit_static_call_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                IEnumerable<Order> Open(IQueryable<Order> orders) => Enumerable.Where(orders, IsOpen);
            """));
    }
}
