namespace Warden;

/// <summary>
/// Every Warden rule ID. IDs are never reused or renumbered once shipped.
/// </summary>
/// <remarks>
/// Ranges:
/// <list type="bullet">
/// <item><description>WRD1xxx: performance (LINQ, Entity Framework Core, HttpClient)</description></item>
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

    /// <summary>Entity Framework Core <c>SaveChanges</c> runs on every iteration of a foreach loop.</summary>
    public const string SaveChangesInLoop = "WRD1004";

    /// <summary>An <c>HttpClient</c> is created and disposed for each use, which wastes connections and can exhaust sockets.</summary>
    public const string HttpClientCreatedPerUse = "WRD1005";

    /// <summary>SQL passed to Dapper or ADO.NET is built by concatenating or interpolating values.</summary>
    public const string SqlBuiltFromStrings = "WRD5001";

    /// <summary>A CORS policy accepts every origin and also allows credentials.</summary>
    public const string CorsAnyOriginWithCredentials = "WRD5002";

    /// <summary>A JSON Web Token validation check is turned off.</summary>
    public const string TokenValidationDisabled = "WRD5003";

    /// <summary>TLS certificate validation is turned off by a callback that accepts every certificate.</summary>
    public const string CertificateValidationDisabled = "WRD5004";

    /// <summary>The key that signs JSON Web Tokens is written in the source code.</summary>
    public const string HardCodedSigningKey = "WRD5005";

    /// <summary>Entity Framework Core sensitive data logging is turned on outside a development-only check.</summary>
    public const string SensitiveDataLoggingEnabled = "WRD5006";

    /// <summary>The developer exception page is turned on outside a development-only check.</summary>
    public const string DeveloperExceptionPageEnabled = "WRD5007";
}
