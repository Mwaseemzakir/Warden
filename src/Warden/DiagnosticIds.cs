namespace Warden;

/// <summary>
/// Every Warden rule ID. IDs are never reused or renumbered once shipped.
/// </summary>
/// <remarks>
/// Ranges:
/// <list type="bullet">
/// <item><description>WRD1xxx: performance (LINQ, Entity Framework Core)</description></item>
/// <item><description>WRD5xxx: security</description></item>
/// </list>
/// </remarks>
public static class DiagnosticIds
{
    /// <summary>A query operator runs in memory after an <c>IQueryable</c> was loaded with ToList, ToArray or ToHashSet.</summary>
    public const string QueryOperatorAfterMaterialization = "WRD1001";

    /// <summary>A LINQ operator on an <c>IQueryable</c> is given a delegate, so it binds to Enumerable and runs in memory.</summary>
    public const string DelegateOnQueryable = "WRD1002";

    /// <summary>A database query runs on every iteration of a foreach loop (N+1 queries).</summary>
    public const string QueryInLoop = "WRD1003";

    /// <summary>SQL passed to Dapper or ADO.NET is built by concatenating or interpolating values.</summary>
    public const string SqlBuiltFromStrings = "WRD5001";

    /// <summary>A CORS policy accepts every origin and also allows credentials.</summary>
    public const string CorsAnyOriginWithCredentials = "WRD5002";

    /// <summary>A JSON Web Token validation check is turned off.</summary>
    public const string TokenValidationDisabled = "WRD5003";

    /// <summary>TLS certificate validation is turned off by a callback that accepts every certificate.</summary>
    public const string CertificateValidationDisabled = "WRD5004";
}
