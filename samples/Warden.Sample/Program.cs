using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Warden.Sample.Data;
using Warden.Sample.Performance;
using Warden.Sample.Security;

namespace Warden.Sample;

/// <summary>
/// Runs the examples. The performance examples return the same data as their fixed versions: the cost is in how
/// much they read. The security examples show what an attacker gets.
/// </summary>
public static class Program
{
    public static async Task Main()
    {
        await using var db = ShopContext.CreateSeeded();

        Console.WriteLine("Performance: each flagged method returns the same result as its fix");
        Show("WRD1001 open orders", Ids(Wrd1001QueryOperatorAfterMaterialization.OpenOrders(db)), Ids(Wrd1001QueryOperatorAfterMaterialization.OpenOrdersFixed(db)));
        Show("WRD1001 revenue", Wrd1001QueryOperatorAfterMaterialization.Revenue(db), db.Orders.Sum(o => o.Total));
        Show("WRD1001 second page", Ids(Wrd1001QueryOperatorAfterMaterialization.SecondPage(db)), Ids(db.Orders.OrderBy(o => o.Id).Skip(2).Take(2)));
        Show("WRD1001 async", Ids(await Wrd1001QueryOperatorAfterMaterialization.OrdersForAsync(db, 1)), Ids(db.Orders.Where(o => o.CustomerId == 1)));
        Show("WRD1002 method group", Ids(Wrd1002DelegateOnQueryable.OpenOrdersByMethod(db)), Ids(Wrd1002DelegateOnQueryable.OpenOrdersByLambda(db)));
        Show("WRD1003 names per order", Wrd1003QueryInLoop.CustomerNamePerOrder(db).Count, (await Wrd1003QueryInLoop.CustomerNamePerOrderFixedAsync(db)).Count);
        Show("WRD1003 customers by id", (await Wrd1003QueryInLoop.CustomersByIdAsync(db, [1, 2])).Count, (await Wrd1003QueryInLoop.CustomersByIdFixedAsync(db, [1, 2])).Count);
        await using (var flagged = ShopContext.CreateSeeded())
        await using (var fixedDb = ShopContext.CreateSeeded())
        {
            Show("WRD1004 orders closed", Wrd1004SaveChangesInLoop.CloseOpenOrders(flagged), Wrd1004SaveChangesInLoop.CloseOpenOrdersFixed(fixedDb));
        }

        Console.WriteLine();
        Console.WriteLine("WRD5002: may https://evil.example call the API with the user's cookies?");
        ShowCorsPolicies();

        Console.WriteLine();
        Console.WriteLine("WRD5003: is a token that expired an hour ago accepted?");
        await ShowExpiredTokenAsync();

        Console.WriteLine();
        Console.WriteLine("WRD5005: can someone who read the source code sign in as an admin?");
        await ShowForgedTokenAsync();
    }

    private static void ShowCorsPolicies()
    {
        var services = new ServiceCollection();
        Wrd5002CorsAnyOriginWithCredentials.AnyOriginThenCredentials(services);
        Wrd5002CorsAnyOriginWithCredentials.CredentialsThenAnyOrigin(services);
        Wrd5002CorsAnyOriginWithCredentials.SeparateStatements(services);
        Wrd5002CorsAnyOriginWithCredentials.ListedOrigins(services);
        Wrd5002CorsAnyOriginWithCredentials.CheckedOrigins(services);

        var options = services.BuildServiceProvider().GetRequiredService<IOptions<CorsOptions>>().Value;
        foreach (var name in new[] { "chain", "reversed", "statements", "listed", "checked" })
        {
            var policy = options.GetPolicy(name)!;
            var exposed = policy.IsOriginAllowed("https://evil.example") && policy.SupportsCredentials;
            Console.WriteLine($"  policy '{name}': {(exposed ? "YES, any website can act as the user" : "no")}");
        }

        var built = Wrd5002CorsAnyOriginWithCredentials.BuiltDirectly();
        Console.WriteLine($"  built directly: {(built.IsOriginAllowed("https://evil.example") && built.SupportsCredentials ? "YES, any website can act as the user" : "no")}");
    }

    private static async Task ShowExpiredTokenAsync()
    {
        var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
        var handler = new JsonWebTokenHandler();
        var now = DateTime.UtcNow;
        var expiredToken = handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Wrd5003TokenValidationDisabled.Issuer,
            Audience = Wrd5003TokenValidationDisabled.Audience,
            IssuedAt = now.AddHours(-2),
            NotBefore = now.AddHours(-2),
            Expires = now.AddHours(-1),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });

        var safe = await handler.ValidateTokenAsync(expiredToken, Wrd5003TokenValidationDisabled.Safe(key));
        var weakened = await handler.ValidateTokenAsync(expiredToken, Wrd5003TokenValidationDisabled.Unsafe(key));
        Console.WriteLine($"  safe parameters:   {(safe.IsValid ? "accepted" : $"rejected ({safe.Exception?.GetType().Name})")}");
        Console.WriteLine($"  WRD5003 parameters: {(weakened.IsValid ? "ACCEPTED" : "rejected")}");
    }

    private static async Task ShowForgedTokenAsync()
    {
        // The attacker never sees the server: the key is in the source code, the build logs and the decompiled DLL.
        var parameters = Wrd5005HardCodedSigningKey.HardCoded();
        var handler = new JsonWebTokenHandler();
        var forged = handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Wrd5005HardCodedSigningKey.Issuer,
            Audience = Wrd5005HardCodedSigningKey.Audience,
            Expires = DateTime.UtcNow.AddYears(10),
            Claims = new System.Collections.Generic.Dictionary<string, object> { ["sub"] = "attacker", ["role"] = "admin" },
            SigningCredentials = new SigningCredentials(parameters.IssuerSigningKey, SecurityAlgorithms.HmacSha256),
        });

        var result = await handler.ValidateTokenAsync(forged, parameters);
        Console.WriteLine(result.IsValid
            ? $"  forged token: ACCEPTED as '{result.Claims["sub"]}' with role '{result.Claims["role"]}', valid for 10 years"
            : $"  forged token: rejected ({result.Exception?.GetType().Name})");
    }

    private static string Ids(System.Collections.Generic.IEnumerable<Order> orders) =>
        string.Join(",", orders.Select(o => o.Id).OrderBy(id => id));

    private static void Show<T>(string label, T flagged, T fixedResult) =>
        Console.WriteLine($"  {label,-26} flagged: {flagged,-10} fixed: {fixedResult,-10} {(Equals(flagged, fixedResult) ? "same" : "DIFFERENT")}");
}
