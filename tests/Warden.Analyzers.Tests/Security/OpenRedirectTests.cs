using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.OpenRedirectAnalyzer>;

namespace Warden.Tests.Security;

public class OpenRedirectTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using Microsoft.AspNetCore.Builder;
        using Microsoft.AspNetCore.Http;
        using Microsoft.AspNetCore.Mvc;
        using Microsoft.AspNetCore.Mvc.RazorPages;
        using Microsoft.AspNetCore.Routing;

        {{body}}
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.AspNetCoreWeb);

    // Reported

    [Fact]
    public async Task Controller_redirect_to_a_parameter_is_reported()
    {
        await VerifyAsync("""
            class AccountController : Controller
            {
                public IActionResult Login(string returnUrl) => {|WRD5008:Redirect(returnUrl)|};
            }
            """);
    }

    [Fact]
    public async Task Permanent_redirect_is_reported()
    {
        await VerifyAsync("""
            class LinkController : ControllerBase
            {
                public IActionResult Go(string to) => {|WRD5008:RedirectPermanent(to)|};
            }
            """);
    }

    [Fact]
    public async Task Redirect_to_the_query_string_is_reported()
    {
        await VerifyAsync("""
            class AccountController : ControllerBase
            {
                public IActionResult Done() => {|WRD5008:Redirect(Request.Query["next"])|};
            }
            """);
    }

    [Fact]
    public async Task RedirectResult_is_reported()
    {
        await VerifyAsync("""
            class AccountController : ControllerBase
            {
                public IActionResult Login(string returnUrl) => {|WRD5008:new RedirectResult(returnUrl)|};
            }
            """);
    }

    [Fact]
    public async Task Page_handler_is_reported()
    {
        await VerifyAsync("""
            class LoginModel : PageModel
            {
                public IActionResult OnPost(string returnUrl) => {|WRD5008:Redirect(returnUrl)|};
            }
            """);
    }

    [Fact]
    public async Task Minimal_api_is_reported()
    {
        await VerifyAsync("""
            static class Endpoints
            {
                public static void Map(IEndpointRouteBuilder app) =>
                    app.MapGet("/login", (string returnUrl) => Results.{|WRD5008:Redirect(returnUrl)|});
            }
            """);
    }

    [Fact]
    public async Task Check_after_the_redirect_does_not_count()
    {
        await VerifyAsync("""
            class AccountController : ControllerBase
            {
                public IActionResult Login(string returnUrl)
                {
                    var result = {|WRD5008:Redirect(returnUrl)|};
                    if (returnUrl == null) { return BadRequest(null); }
                    return result;
                }
            }
            """);
    }

    // Not reported

    [Fact]
    public async Task LocalRedirect_is_not_reported()
    {
        await VerifyAsync("""
            class AccountController : ControllerBase
            {
                public IActionResult Login(string returnUrl) => LocalRedirect(returnUrl);
            }
            """);
    }

    [Fact]
    public async Task IsLocalUrl_check_is_not_reported()
    {
        await VerifyAsync("""
            class AccountController : ControllerBase
            {
                public IActionResult Login(string returnUrl)
                {
                    if (!Url.IsLocalUrl(returnUrl))
                    {
                        return BadRequest(null);
                    }

                    return Redirect(returnUrl);
                }
            }
            """);
    }

    [Fact]
    public async Task Allow_list_check_is_not_reported()
    {
        await VerifyAsync("""
            class LinkController : ControllerBase
            {
                private static readonly HashSet<string> Partners = new() { "https://partner.example" };

                public IActionResult Go(string to) => Partners.Contains(to) ? Redirect(to) : BadRequest(null);
            }
            """);
    }

    [Fact]
    public async Task Constant_url_is_not_reported()
    {
        await VerifyAsync("""
            class HomeController : ControllerBase
            {
                public IActionResult Docs() => Redirect("https://docs.example.com");
            }
            """);
    }

    [Fact]
    public async Task Private_helper_parameter_is_not_reported()
    {
        await VerifyAsync("""
            class HomeController : ControllerBase
            {
                private IActionResult Go(string url) => Redirect(url);
            }
            """);
    }

    [Fact]
    public async Task Injected_service_value_is_not_reported()
    {
        await VerifyAsync("""
            static class Endpoints
            {
                public static void Map(IEndpointRouteBuilder app) =>
                    app.MapGet("/home", ([FromServices] string homeUrl) => Results.Redirect(homeUrl));
            }
            """);
    }
}
