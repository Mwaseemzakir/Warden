using System;
using System.Linq;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5003: a JSON Web Token check turned off. The demo signs a token that expired an hour ago and validates it
/// with the safe and the unsafe parameters.
/// </summary>
public static class Wrd5003TokenValidationDisabled
{
    public const string Issuer = "https://login.example.com";
    public const string Audience = "orders-api";

    // ---- Reported ----

    public static TokenValidationParameters Unsafe(SecurityKey key) => new()
    {
        IssuerSigningKey = key,
        ValidateIssuer = false, // expect: WRD5003
        ValidateAudience = false, // expect: WRD5003
        ValidateLifetime = false, // expect: WRD5003
        RequireExpirationTime = false, // expect: WRD5003
        RequireSignedTokens = false, // expect: WRD5003
    };

    public static void AddUnsafeJwtBearer(IServiceCollection services, SecurityKey key) =>
        services.AddAuthentication().AddJwtBearer(options =>
        {
            options.TokenValidationParameters.IssuerSigningKey = key;
            options.TokenValidationParameters.ValidateLifetime = false; // expect: WRD5003
        });

    // ---- Not reported ----

    public static TokenValidationParameters Safe(SecurityKey key) => new()
    {
        IssuerSigningKey = key,
        ValidIssuer = Issuer,
        ValidAudience = Audience,
    };

    // Multi-tenant apps replace the built-in issuer and audience checks with their own.
    public static TokenValidationParameters MultiTenant(SecurityKey key) => new()
    {
        IssuerSigningKey = key,
        ValidateIssuer = false,
        IssuerValidator = (issuer, token, parameters) =>
            issuer.StartsWith("https://login.example.com/", StringComparison.Ordinal) ? issuer : throw new SecurityTokenInvalidIssuerException(),
        ValidateAudience = false,
        AudienceValidator = (audiences, token, parameters) => audiences.Contains(Audience),
    };

    // ValidateIssuerSigningKey is false by default; the signature is still checked.
    public static TokenValidationParameters SigningKeyCheck(SecurityKey key) => new()
    {
        IssuerSigningKey = key,
        ValidIssuer = Issuer,
        ValidAudience = Audience,
        ValidateIssuerSigningKey = false,
    };

    // Not a constant: the value comes from the environment.
    public static TokenValidationParameters FromEnvironment(SecurityKey key, bool isDevelopment) => new()
    {
        IssuerSigningKey = key,
        ValidIssuer = Issuer,
        ValidAudience = Audience,
        ValidateLifetime = !isDevelopment,
    };
}
