using System;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Warden.Sample.Data;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5012: an exception's details sent back in the response. Stack traces and database errors name tables,
/// columns, file paths, library versions and sometimes connection details: a map of the system for an attacker.
/// </summary>
public static class Wrd5012ExceptionDetailsReturned
{
    /// <summary>An exception of your own, whose message is written for the client.</summary>
    public sealed class OrderRuleException(string message) : Exception(message);

    [ApiController]
    [Route("orders")]
    public sealed class OrdersController(ShopContext db, ILogger<OrdersController> logger, IHostEnvironment environment) : ControllerBase
    {
        // ---- Reported ----

        [HttpPost("close")]
        public IActionResult Close()
        {
            try
            {
                return Ok(db.SaveChanges());
            }
            catch (DbUpdateException ex)
            {
                return StatusCode(500, ex.Message); // expect: WRD5012
            }
        }

        [HttpPost("import")]
        public IActionResult Import()
        {
            try
            {
                return Ok(db.SaveChanges());
            }
            catch (Exception ex)
            {
                return Problem(ex.ToString()); // expect: WRD5012
            }
        }

        // ---- Not reported ----

        /// <summary>The details go to the log; the client gets an id to quote.</summary>
        [HttpPost("v2/close")]
        public IActionResult CloseFixed()
        {
            try
            {
                return Ok(db.SaveChanges());
            }
            catch (DbUpdateException ex)
            {
                logger.LogError(ex, "Closing orders failed");
                return Problem("The orders could not be saved.", statusCode: 500);
            }
        }

        [HttpPost("v2/import")]
        public IActionResult ImportInDevelopment()
        {
            try
            {
                return Ok(db.SaveChanges());
            }
            catch (Exception ex) when (environment.IsDevelopment())
            {
                return Problem(ex.ToString());
            }
        }

        [HttpPost("v2/check")]
        public IActionResult Check()
        {
            try
            {
                throw new OrderRuleException("An order needs at least one line.");
            }
            catch (OrderRuleException ex)
            {
                return BadRequest(ex.Message);
            }
        }
    }

    // ---- Reported ----

    public static IResult Minimal(Func<int> save)
    {
        try
        {
            return Results.Ok(save());
        }
        catch (Exception ex)
        {
            return Results.Problem(ex.StackTrace); // expect: WRD5012
        }
    }
}
