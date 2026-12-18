using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.EntityFrameworkCore.UntranslatableQueryMemberAnalyzer>;

namespace Warden.Tests.EntityFrameworkCore;

public class UntranslatableQueryMemberTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.ComponentModel.DataAnnotations.Schema;
        using System.Linq;
        using System.Threading.Tasks;
        using Microsoft.EntityFrameworkCore;

        class Order
        {
            public int Id { get; set; }
            public DateTime CreatedAt { get; set; }
            public DateTime? ClosedAt { get; set; }
            public string Email { get; set; }
            public List<Line> Lines { get; set; }

            public int DaysOpen => (DateTime.UtcNow - CreatedAt).Days;
            public bool IsClosed { get { return ClosedAt != null; } }
            [NotMapped] public string Label { get; set; }

            public bool IsOverdue() => DaysOpen > 30;
        }

        class Line { public decimal Price { get; set; } }

        static class OrderRules
        {
            public static bool IsBig(Line line) => line.Price > 1000;
            [DbFunction] public static int Score(int id) => throw new NotSupportedException();
            public static int Mapped(int id) => throw new NotSupportedException();
        }

        abstract class Shop
        {
            public abstract DbSet<Order> Orders { get; }

            static DateTime Cutoff() => DateTime.UtcNow.AddDays(-30);

        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.EntityFrameworkCore, Stubs.EntityFrameworkCoreContext);

    // Reported

    [Fact]
    public async Task Own_method_on_the_entity_is_reported()
    {
        await VerifyAsync("""
                List<Order> Overdue() => Orders.Where(o => {|WRD2003:o.IsOverdue()|}).ToList();
            """);
    }

    [Fact]
    public async Task Computed_property_is_reported()
    {
        await VerifyAsync("""
                List<Order> Old() => Orders.Where(o => {|WRD2003:o.DaysOpen|} > 30).ToList();
            """);
    }

    [Fact]
    public async Task Property_with_a_getter_body_is_reported()
    {
        await VerifyAsync("""
                List<Order> Closed() => Orders.Where(o => {|WRD2003:o.IsClosed|}).ToList();
            """);
    }

    [Fact]
    public async Task NotMapped_property_is_reported()
    {
        await VerifyAsync("""
                List<Order> Sorted() => Orders.OrderBy(o => {|WRD2003:o.Label|}).ToList();
            """);
    }

    [Fact]
    public async Task StringComparison_overload_is_reported()
    {
        await VerifyAsync("""
                Task<Order> FindAsync(string email) =>
                    Orders.FirstOrDefaultAsync(o => {|WRD2003:o.Email.Equals(email, StringComparison.OrdinalIgnoreCase)|});
            """);
    }

    [Fact]
    public async Task Own_method_inside_a_nested_lambda_is_reported()
    {
        await VerifyAsync("""
                int CountBig() => Orders.Count(o => o.Lines.Any(l => {|WRD2003:OrderRules.IsBig(l)|}));
            """);
    }

    [Fact]
    public async Task Query_in_a_variable_is_reported()
    {
        await VerifyAsync("""
                List<Order> Overdue()
                {
                    var recent = Orders.Where(o => o.Id > 100);
                    return recent.Where(o => {|WRD2003:o.IsOverdue()|}).ToList();
                }
            """);
    }

    // Not reported

    [Fact]
    public async Task Method_that_does_not_read_the_row_is_not_reported()
    {
        await VerifyAsync("""
                List<Order> Old() => Orders.Where(o => o.CreatedAt < Cutoff()).ToList();
            """);
    }

    [Fact]
    public async Task Mapped_properties_and_string_methods_are_not_reported()
    {
        await VerifyAsync("""
                List<Order> Find(string email) => Orders
                    .Where(o => o.Email.ToLower() == email.ToLower() && o.Email.StartsWith("a") && o.ClosedAt == null)
                    .ToList();
            """);
    }

    [Fact]
    public async Task Projection_is_not_reported()
    {
        await VerifyAsync("""
                List<int> Ages() => Orders.Select(o => o.DaysOpen).ToList();
            """);
    }

    [Fact]
    public async Task DbFunction_is_not_reported()
    {
        await VerifyAsync("""
                List<Order> Top() => Orders.Where(o => OrderRules.Score(o.Id) > 10).ToList();
            """);
    }

    [Fact]
    public async Task Method_mapped_with_HasDbFunction_is_not_reported()
    {
        await VerifyAsync("""
                List<Order> Top() => Orders.Where(o => OrderRules.Mapped(o.Id) > 10).ToList();

                static void OnModelCreating(dynamic modelBuilder) =>
                    modelBuilder.HasDbFunction(typeof(OrderRules).GetMethod(nameof(OrderRules.Mapped)));
            """);
    }

    [Fact]
    public async Task In_memory_query_is_not_reported()
    {
        await VerifyAsync("""
                List<Order> Overdue(List<Order> orders) => orders.Where(o => o.IsOverdue()).ToList();
            """);
    }

    [Fact]
    public async Task Query_after_AsEnumerable_is_not_reported()
    {
        await VerifyAsync("""
                List<Order> Overdue() => Orders.AsEnumerable().Where(o => o.IsOverdue()).ToList();
            """);
    }
}
