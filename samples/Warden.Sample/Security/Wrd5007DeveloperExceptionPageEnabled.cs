using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5007: the developer exception page turned on in every environment.
/// </summary>
public static class Wrd5007DeveloperExceptionPageEnabled
{
    // ---- Reported ----

    public static void Always(WebApplication app) =>
        app.UseDeveloperExceptionPage(); // expect: WRD5007

    public static void AfterUnrelatedCheck(WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseDeveloperExceptionPage(); // expect: WRD5007
    }

    // ---- Not reported ----

    public static void OnlyInDevelopment(WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }
        else
        {
            app.UseExceptionHandler("/error");
            app.UseHsts();
        }
    }

    public static void AfterEarlyReturn(WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return;
        }

        app.UseDeveloperExceptionPage();
    }

    /// <summary>
    /// ASP.NET Core 6 and later turn the developer exception page on in development by themselves, so the usual fix
    /// is to delete the call and keep only the production handler.
    /// </summary>
    public static void ProductionHandlerOnly(WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/error");
        }
    }
}
