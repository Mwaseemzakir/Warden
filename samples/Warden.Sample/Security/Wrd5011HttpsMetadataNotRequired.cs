using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5011: the identity provider's signing keys fetched over plain HTTP. Anyone on the network path can swap in
/// their own keys, and the API then accepts the tokens they sign.
/// </summary>
public static class Wrd5011HttpsMetadataNotRequired
{
    // ---- Reported ----

    public static AuthenticationBuilder Always(AuthenticationBuilder authentication) =>
        authentication.AddJwtBearer(options =>
        {
            options.Authority = "http://login.example.com";
            options.RequireHttpsMetadata = false; // expect: WRD5011
        });

    // ---- Not reported ----

    public static AuthenticationBuilder OutsideDevelopmentOnly(AuthenticationBuilder authentication, IHostEnvironment environment) =>
        authentication.AddJwtBearer(options =>
        {
            options.Authority = "https://login.example.com";
            options.RequireHttpsMetadata = !environment.IsDevelopment();
        });

    public static AuthenticationBuilder InsideCheck(AuthenticationBuilder authentication, IHostEnvironment environment) =>
        authentication.AddJwtBearer(options =>
        {
            options.Authority = environment.IsDevelopment() ? "http://localhost:8080" : "https://login.example.com";
            if (environment.IsDevelopment())
            {
                options.RequireHttpsMetadata = false;
            }
        });
}
