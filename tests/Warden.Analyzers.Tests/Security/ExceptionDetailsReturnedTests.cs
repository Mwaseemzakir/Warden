using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.ExceptionDetailsReturnedAnalyzer>;

namespace Warden.Tests.Security;

public class ExceptionDetailsReturnedTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Threading.Tasks;
        using Microsoft.AspNetCore.Builder;
        using Microsoft.AspNetCore.Http;
        using Microsoft.AspNetCore.Mvc;
        using Microsoft.AspNetCore.Routing;
        using Microsoft.Extensions.Hosting;

        class OrderNotFoundException : Exception
        {
            public OrderNotFoundException(int id) : base($"Order {id} was not found.") { }
        }

        {{body}}
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.AspNetCoreWeb, Stubs.AspNetCoreBuilder);

    // Reported

    [Fact]
    public async Task Message_of_Exception_is_reported()
    {
        await VerifyAsync("""
            class OrdersController : ControllerBase
            {
                public IActionResult Get()
                {
                    try { return Ok(null); }
                    catch (Exception ex) { return BadRequest({|WRD5012:ex.Message|}); }
                }
            }
            """);
    }

    [Fact]
    public async Task Message_of_a_data_exception_in_Problem_is_reported()
    {
        await VerifyAsync("""
            class OrdersController : ControllerBase
            {
                public IActionResult Get()
                {
                    try { return Ok(null); }
                    catch (System.Data.Common.DbException ex) { return Problem(detail: {|WRD5012:ex.Message|}); }
                }
            }
            """);
    }

    [Fact]
    public async Task Exception_passed_whole_is_reported()
    {
        await VerifyAsync("""
            class OrdersController : ControllerBase
            {
                public IActionResult Get()
                {
                    try { return Ok(null); }
                    catch (InvalidOperationException ex) { return StatusCode(500, {|WRD5012:ex|}); }
                }
            }
            """);
    }

    [Fact]
    public async Task Stack_trace_of_any_exception_is_reported()
    {
        await VerifyAsync("""
            class OrdersController : ControllerBase
            {
                public IActionResult Get(int id)
                {
                    try { return Ok(null); }
                    catch (OrderNotFoundException ex) { return NotFound(new { error = ex.Message, trace = {|WRD5012:ex.StackTrace|} }); }
                }
            }
            """);
    }

    [Fact]
    public async Task ToString_in_an_interpolated_string_is_reported()
    {
        await VerifyAsync("""
            static class Endpoints
            {
                public static void Map(IEndpointRouteBuilder app) =>
                    app.MapGet("/orders", () =>
                    {
                        try { return Results.Ok(); }
                        catch (ArgumentException ex) { return Results.Problem($"Failed: {{|WRD5012:ex.ToString()|}}"); }
                    });
            }
            """);
    }

    [Fact]
    public async Task ProblemDetails_Detail_is_reported()
    {
        await VerifyAsync("""
            static class Errors
            {
                public static ProblemDetails From(Exception ex) => new() { Title = "Error", Detail = {|WRD5012:ex.Message|} };
            }
            """);
    }

    [Fact]
    public async Task Inner_exception_message_is_reported()
    {
        await VerifyAsync("""
            class OrdersController : ControllerBase
            {
                public IActionResult Get()
                {
                    try { return Ok(null); }
                    catch (OrderNotFoundException ex) { return BadRequest({|WRD5012:ex.InnerException.Message|}); }
                }
            }
            """);
    }

    // Not reported

    [Fact]
    public async Task Message_of_your_own_exception_is_not_reported()
    {
        await VerifyAsync("""
            class OrdersController : ControllerBase
            {
                public IActionResult Get(int id)
                {
                    try { return Ok(null); }
                    catch (OrderNotFoundException ex) { return NotFound(ex.Message); }
                }
            }
            """);
    }

    [Fact]
    public async Task Details_only_in_development_are_not_reported()
    {
        await VerifyAsync("""
            class OrdersController(IHostEnvironment environment) : ControllerBase
            {
                public IActionResult Get()
                {
                    try { return Ok(null); }
                    catch (Exception ex)
                    {
                        if (environment.IsDevelopment())
                        {
                            return Problem(detail: ex.ToString());
                        }

                        return Problem(detail: "Something went wrong.");
                    }
                }
            }
            """);
    }

    [Fact]
    public async Task Logged_message_is_not_reported()
    {
        await VerifyAsync("""
            class OrdersController : ControllerBase
            {
                public IActionResult Get()
                {
                    try { return Ok(null); }
                    catch (Exception ex)
                    {
                        Console.WriteLine(ex.ToString());
                        return Problem(detail: "Something went wrong.");
                    }
                }
            }
            """);
    }
}
