using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5005: the key that signs JSON Web Tokens written in the source code. Program shows a token forged with it.
/// </summary>
public static class Wrd5005HardCodedSigningKey
{
    public const string Issuer = "https://shop.example";
    public const string Audience = "shop-api";

    private const string SigningKey = "warden-sample-signing-key-0123456789abcdef";

    // ---- Reported ----

    public static TokenValidationParameters HardCoded() => new()
    {
        ValidIssuer = Issuer,
        ValidAudience = Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), // expect: WRD5005
    };

    public static SymmetricSecurityKey FromBase64() =>
        new(Convert.FromBase64String("d2FyZGVuLXNhbXBsZS1zaWduaW5nLWtleS0wMTIzNDU2Nzg5")); // expect: WRD5005

    public static SymmetricSecurityKey FromUtf8Literal() =>
        new("warden-sample-signing-key-0123456789abcdef"u8.ToArray()); // expect: WRD5005

    // ---- Not reported ----

    public static TokenValidationParameters FromConfiguration(IConfiguration configuration) => new()
    {
        ValidIssuer = Issuer,
        ValidAudience = Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:SigningKey"]!)),
    };

    public static SymmetricSecurityKey Generated() => new(RandomNumberGenerator.GetBytes(32));
}
