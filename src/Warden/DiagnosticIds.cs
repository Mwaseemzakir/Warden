namespace Warden;

/// <summary>
/// Every Warden rule ID. IDs are never reused or renumbered once shipped.
/// </summary>
/// <remarks>
/// Ranges:
/// <list type="bullet">
/// <item><description>WRD1xxx: performance (LINQ, Entity Framework Core, HttpClient)</description></item>
/// <item><description>WRD2xxx: reliability (code that compiles and then throws or misbehaves at run time)</description></item>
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

    /// <summary>A query includes two or more collection navigations in one SQL query, which multiplies the rows returned.</summary>
    public const string MultipleCollectionIncludes = "WRD1006";

    /// <summary>Entities are loaded only to be changed or deleted one by one, where ExecuteUpdate or ExecuteDelete does it in one statement.</summary>
    public const string LoadedToUpdateOrDelete = "WRD1007";

    /// <summary>Several operations run on one DbContext at the same time, which it does not support.</summary>
    public const string DbContextUsedConcurrently = "WRD2001";

    /// <summary>A singleton takes a DbContext in its constructor, so one context is shared by every request.</summary>
    public const string DbContextCapturedBySingleton = "WRD2002";

    /// <summary>A query uses a method or property that Entity Framework Core cannot translate to SQL, so it throws when it runs.</summary>
    public const string UntranslatableQueryMember = "WRD2003";

    /// <summary>A static HttpClient keeps its connections forever, so it never sees DNS changes.</summary>
    public const string StaticHttpClientIgnoresDns = "WRD2004";

    /// <summary>ASP.NET Core middleware is added in an order that stops it from working.</summary>
    public const string MiddlewareOrder = "WRD2005";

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

    /// <summary>A redirect goes to a URL taken from the request without checking that it is local (open redirect).</summary>
    public const string OpenRedirect = "WRD5008";

    /// <summary>An Entity Framework Core entity is bound from the request and saved, so clients can set any of its properties.</summary>
    public const string EntityBoundFromRequest = "WRD5009";

    /// <summary>Forwarded headers are accepted from any client, so anyone can fake their IP address and scheme.</summary>
    public const string ForwardedHeadersFromAnyone = "WRD5010";

    /// <summary>Authentication metadata is allowed over plain HTTP outside a development-only check.</summary>
    public const string HttpsMetadataNotRequired = "WRD5011";

    /// <summary>An exception's message or stack trace is sent to the client.</summary>
    public const string ExceptionDetailsReturned = "WRD5012";

    /// <summary>A connection string with a password is written in the source code.</summary>
    public const string ConnectionStringPassword = "WRD5013";
}
