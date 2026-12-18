using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.EntityBoundFromRequestAnalyzer>;

namespace Warden.Tests.Security;

public class EntityBoundFromRequestTests
{
    private static string Code(string body) => $$"""
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Microsoft.AspNetCore.Builder;
        using Microsoft.AspNetCore.Http;
        using Microsoft.AspNetCore.Mvc;
        using Microsoft.AspNetCore.Mvc.RazorPages;
        using Microsoft.AspNetCore.Routing;
        using Microsoft.EntityFrameworkCore;

        class Order { public int Id { get; set; } public decimal Total { get; set; } public string OwnerId { get; set; } }
        class OrderInput { public decimal Total { get; set; } }

        abstract class Shop : DbContext
        {
            public abstract DbSet<Order> Orders { get; }
        }

        {{body}}
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.AspNetCoreWeb, Stubs.EntityFrameworkCore, Stubs.EntityFrameworkCoreContext);

    // Reported

    [Fact]
    public async Task Action_parameter_passed_to_Update_is_reported()
    {
        await VerifyAsync("""
            class OrdersController(Shop db) : ControllerBase
            {
                public async Task<IActionResult> Put(int id, Order order)
                {
                    db.Orders.Update({|WRD5009:order|});
                    await db.SaveChangesAsync();
                    return NoContent();
                }
            }
            """);
    }

    [Fact]
    public async Task Action_parameter_passed_to_context_Add_is_reported()
    {
        await VerifyAsync("""
            class OrdersController(Shop db) : ControllerBase
            {
                public IActionResult Post([FromBody] Order order)
                {
                    db.Add({|WRD5009:order|});
                    db.SaveChanges();
                    return NoContent();
                }
            }
            """);
    }

    [Fact]
    public async Task Entry_state_set_to_modified_is_reported()
    {
        await VerifyAsync("""
            class OrdersController(Shop db) : ControllerBase
            {
                public IActionResult Put(Order order)
                {
                    db.Entry({|WRD5009:order|}).State = EntityState.Modified;
                    db.SaveChanges();
                    return NoContent();
                }
            }
            """);
    }

    [Fact]
    public async Task Minimal_api_parameter_is_reported()
    {
        await VerifyAsync("""
            static class Endpoints
            {
                public static void Map(IEndpointRouteBuilder app) =>
                    app.MapPost("/orders", async (Order order, Shop db) =>
                    {
                        db.Orders.Add({|WRD5009:order|});
                        await db.SaveChangesAsync();
                    });
            }
            """);
    }

    [Fact]
    public async Task BindProperty_is_reported()
    {
        await VerifyAsync("""
            class EditModel(Shop db) : PageModel
            {
                [BindProperty]
                public Order Order { get; set; }

                public IActionResult OnPost()
                {
                    db.Attach({|WRD5009:Order|});
                    db.SaveChanges();
                    return Page();
                }
            }
            """);
    }

    // Not reported

    [Fact]
    public async Task Input_model_copied_onto_an_entity_is_not_reported()
    {
        await VerifyAsync("""
            class OrdersController(Shop db) : ControllerBase
            {
                public IActionResult Post(OrderInput input)
                {
                    var order = new Order { Total = input.Total };
                    db.Orders.Add(order);
                    db.SaveChanges();
                    return NoContent();
                }
            }
            """);
    }

    [Fact]
    public async Task Entity_loaded_from_the_database_is_not_reported()
    {
        await VerifyAsync("""
            class OrdersController(Shop db) : ControllerBase
            {
                public IActionResult Put(int id, OrderInput input)
                {
                    var order = db.Orders.Find(id);
                    order.Total = input.Total;
                    db.Update(order);
                    db.SaveChanges();
                    return NoContent();
                }
            }
            """);
    }

    [Fact]
    public async Task Parameter_of_a_non_action_method_is_not_reported()
    {
        await VerifyAsync("""
            class OrderService(Shop db)
            {
                public void Save(Order order)
                {
                    db.Orders.Update(order);
                    db.SaveChanges();
                }
            }
            """);
    }

    [Fact]
    public async Task Private_controller_method_is_not_reported()
    {
        await VerifyAsync("""
            class OrdersController(Shop db) : ControllerBase
            {
                private void Save(Order order) => db.Orders.Update(order);
            }
            """);
    }
}
