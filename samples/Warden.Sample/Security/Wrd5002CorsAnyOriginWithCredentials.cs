using System;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5002: a CORS policy that accepts every origin and allows credentials, so any website can call the API as
/// the signed-in user. The demo builds each policy and asks it whether https://evil.example may send cookies.
/// </summary>
public static class Wrd5002CorsAnyOriginWithCredentials
{
    // ---- Reported ----

    public static void AnyOriginThenCredentials(IServiceCollection services) =>
        services.AddCors(options => options.AddPolicy("chain", policy => policy
            .SetIsOriginAllowed(_ => true) // expect: WRD5002
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));

    public static void CredentialsThenAnyOrigin(IServiceCollection services) =>
        services.AddCors(options => options.AddPolicy("reversed", policy =>
            policy.AllowCredentials().SetIsOriginAllowed(origin => true))); // expect: WRD5002

    public static void SeparateStatements(IServiceCollection services) =>
        services.AddCors(options => options.AddPolicy("statements", policy =>
        {
            policy.SetIsOriginAllowed(origin => { return true; }); // expect: WRD5002
            policy.AllowAnyMethod();
            policy.AllowCredentials();
        }));

    public static CorsPolicy BuiltDirectly() =>
        new CorsPolicyBuilder().SetIsOriginAllowed(_ => true).AllowCredentials().Build(); // expect: WRD5002

    // ---- Not reported ----

    public static void ListedOrigins(IServiceCollection services) =>
        services.AddCors(options => options.AddPolicy("listed", policy => policy
            .WithOrigins("https://app.example.com")
            .AllowCredentials()));

    public static void CheckedOrigins(IServiceCollection services) =>
        services.AddCors(options => options.AddPolicy("checked", policy => policy
            .SetIsOriginAllowed(origin => new Uri(origin).Host.EndsWith(".example.com", StringComparison.OrdinalIgnoreCase))
            .AllowCredentials()));

    // A public API without cookies may accept any origin.
    public static void AnyOriginWithoutCredentials(IServiceCollection services) =>
        services.AddCors(options => options.AddPolicy("public", policy => policy.SetIsOriginAllowed(_ => true).AllowAnyMethod()));
}
