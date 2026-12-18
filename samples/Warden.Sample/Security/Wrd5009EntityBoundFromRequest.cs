using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Warden.Sample.Data;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5009: an entity that model binding filled from the request body, saved as it is. The client can set every
/// property, not only the ones the form shows: <c>"Total": 0</c>, someone else's <c>CustomerId</c>, or the <c>Id</c>
/// of a row to overwrite (over-posting, or mass assignment).
/// </summary>
public static class Wrd5009EntityBoundFromRequest
{
    /// <summary>Only what the client is allowed to send.</summary>
    public sealed record NewOrder(decimal Total);

    [ApiController]
    [Route("orders")]
    public sealed class OrdersController(ShopContext db) : ControllerBase
    {
        // ---- Reported ----

        [HttpPost]
        public async Task<IActionResult> Create(Order order)
        {
            db.Orders.Add(order); // expect: WRD5009
            await db.SaveChangesAsync();
            return Ok(order.Id);
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Replace(int id, Order order)
        {
            db.Update(order); // expect: WRD5009
            await db.SaveChangesAsync();
            return NoContent();
        }

        // ---- Not reported ----

        /// <summary>The entity is built here, from the fields the client may set.</summary>
        [HttpPost("v2")]
        public async Task<IActionResult> CreateFixed(NewOrder input)
        {
            var order = new Order { Total = input.Total, IsOpen = true, CreatedAt = DateTime.UtcNow };
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            return Ok(order.Id);
        }

        /// <summary>The row is loaded, and only the allowed field is copied onto it.</summary>
        [HttpPut("v2/{id}")]
        public async Task<IActionResult> ReplaceFixed(int id, NewOrder input)
        {
            var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id);
            if (order is null)
            {
                return NotFound();
            }

            order.Total = input.Total;
            await db.SaveChangesAsync();
            return NoContent();
        }
    }
}
