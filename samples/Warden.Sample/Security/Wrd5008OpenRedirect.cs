using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5008: a redirect to a URL taken from the request. An attacker sends a link to your real login page with
/// <c>?returnUrl=https://evil.example/login</c>; after signing in, the user lands on a copy of your site that asks
/// for the password again.
/// </summary>
public static class Wrd5008OpenRedirect
{
    public sealed class AccountController : Controller
    {
        // ---- Reported ----

        public IActionResult AfterLogin(string returnUrl) =>
            Redirect(returnUrl); // expect: WRD5008

        // ---- Not reported ----

        /// <summary>LocalRedirect throws for any URL that leaves the site.</summary>
        public IActionResult AfterLoginFixed(string returnUrl) =>
            LocalRedirect(returnUrl);

        public IActionResult AfterLoginChecked(string returnUrl)
        {
            if (Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            return RedirectToAction("Index", "Home");
        }

        public IActionResult ToHelp() => Redirect("https://help.example.com");
    }

    // ---- Reported ----

    public static void MapGo(WebApplication app) =>
        app.MapGet("/go", (string to) => Results.Redirect(to)); // expect: WRD5008

    // ---- Not reported ----

    public static void MapGoFixed(WebApplication app) =>
        app.MapGet("/go-local", (string to) => Results.LocalRedirect(to));
}
