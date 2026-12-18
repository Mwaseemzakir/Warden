using Microsoft.CodeAnalysis;

namespace Warden;

/// <summary>
/// The descriptor for every Warden rule, in one place so titles, messages and help links stay consistent.
/// </summary>
internal static class DiagnosticDescriptors
{
    /// <summary>The documentation site, built from docs/ and deployed to GitHub Pages from the production branch.</summary>
    public const string HelpLinkBase = "https://mwaseemzakir.github.io/Warden/rules/";

    public static readonly DiagnosticDescriptor QueryOperatorAfterMaterialization = Create(
        DiagnosticIds.QueryOperatorAfterMaterialization,
        title: "Query operator runs in memory after the query was loaded",
        messageFormat: "'{0}' runs in memory after '{1}' loaded every row of the query; apply '{0}' to the query instead, so the database does the work",
        category: DiagnosticCategories.Performance,
        description: "Calling ToList, ToArray or ToHashSet on an IQueryable runs the query and loads every row it returns. "
            + "Filtering, counting or paging afterwards happens in memory, so the database sends rows the code throws away. "
            + "Apply the operator to the IQueryable first, then load the result.");

    public static readonly DiagnosticDescriptor DelegateOnQueryable = Create(
        DiagnosticIds.DelegateOnQueryable,
        title: "Delegate makes a LINQ operator run in memory",
        messageFormat: "'{0}' is given a delegate, so it runs in memory on every row of the query; pass a lambda or an Expression<Func<...>> so the database can run it",
        category: DiagnosticCategories.Performance,
        description: "Queryable operators take expression trees, which the database provider translates to SQL. "
            + "A method group or a Func<...> variable cannot become an expression tree, so C# picks the Enumerable overload instead: "
            + "the whole query is loaded and the operator runs in memory. The code compiles and looks right.");

    public static readonly DiagnosticDescriptor QueryInLoop = Create(
        DiagnosticIds.QueryInLoop,
        title: "Database query runs inside a loop",
        messageFormat: "'{0}' runs a database query on every iteration of this loop; load what the loop needs with one query before it",
        category: DiagnosticCategories.Performance,
        description: "A query that depends on the loop variable runs once per item: a list of 500 orders makes 501 database round trips "
            + "(the N+1 problem). Load the related data once, before the loop, with Include, a join, or Where(x => ids.Contains(x.Id)).");

    public static readonly DiagnosticDescriptor SaveChangesInLoop = Create(
        DiagnosticIds.SaveChangesInLoop,
        title: "SaveChanges runs inside a loop",
        messageFormat: "'{0}' writes to the database on every iteration of this loop; call it once after the loop so the changes are sent together",
        category: DiagnosticCategories.Performance,
        description: "Each SaveChanges call is a database round trip and its own transaction. Saving 1,000 items one at a time makes 1,000 round trips, "
            + "while one call after the loop sends them in a few batched commands, all or nothing. "
            + "Saving every N items (inside an if) and saving inside a try block in the loop are not reported.");

    public static readonly DiagnosticDescriptor HttpClientCreatedPerUse = Create(
        DiagnosticIds.HttpClientCreatedPerUse,
        title: "HttpClient is created and disposed for each use",
        messageFormat: "This HttpClient is disposed after one use, which throws away its connections and can run out of sockets under load; inject an HttpClient or IHttpClientFactory, or reuse one static instance",
        category: DiagnosticCategories.Performance,
        description: "Every new HttpClient opens new connections, and disposing it leaves each socket waiting minutes before the operating system frees it. "
            + "Under load the machine runs out of sockets and requests fail with SocketException. "
            + "Reuse one client: inject it with IHttpClientFactory (AddHttpClient) or keep a static instance with a SocketsHttpHandler.");

    public static readonly DiagnosticDescriptor MultipleCollectionIncludes = Create(
        DiagnosticIds.MultipleCollectionIncludes,
        title: "Query includes several collections in one SQL query",
        messageFormat: "This query includes '{0}' and '{1}', two collections, in one SQL query, so the database returns every combination of their rows; add AsSplitQuery() to load each collection with its own query",
        category: DiagnosticCategories.Performance,
        description: "A single SQL query joins every included collection. Two sibling collections multiply: a blog with 100 posts and 50 contributors "
            + "comes back as 5,000 rows, each repeating the blog's columns (a cartesian explosion). AsSplitQuery() loads each collection with a separate query. "
            + "Entity Framework Core only logs a warning about this when the query runs.");

    public static readonly DiagnosticDescriptor LoadedToUpdateOrDelete = Create(
        DiagnosticIds.LoadedToUpdateOrDelete,
        title: "Entities are loaded only to be changed or deleted",
        messageFormat: "{0} loads every matching entity into memory only to {1} it, then sends one statement per entity; use '{2}' to do it in one SQL statement",
        category: DiagnosticCategories.Performance,
        description: "Loading entities to set a property or delete them reads every row, tracks every entity, and sends one UPDATE or DELETE per row. "
            + "ExecuteUpdate and ExecuteDelete (Entity Framework Core 7 and later) send one statement and load nothing. "
            + "They bypass the change tracker, so they do not run SaveChanges interceptors or update entities already loaded.");

    public static readonly DiagnosticDescriptor DbContextUsedConcurrently = Create(
        DiagnosticIds.DbContextUsedConcurrently,
        title: "DbContext runs several operations at the same time",
        messageFormat: "'{0}' runs several operations on the same DbContext '{1}' at the same time, which throws InvalidOperationException; await them one after another, or give each its own context from IDbContextFactory",
        category: DiagnosticCategories.Reliability,
        description: "A DbContext is not thread-safe and supports one operation at a time. Starting several async queries on one context and awaiting them "
            + "together with Task.WhenAll throws \"A second operation was started on this context instance before a previous operation completed\", "
            + "often only under load, when the operations really overlap.");

    public static readonly DiagnosticDescriptor DbContextCapturedBySingleton = Create(
        DiagnosticIds.DbContextCapturedBySingleton,
        title: "Singleton takes a DbContext",
        messageFormat: "'{0}' is registered as a singleton but its constructor takes '{1}', so one DbContext is shared by every request and thread; inject IDbContextFactory<{1}> or IServiceScopeFactory and create a context for each operation",
        category: DiagnosticCategories.Reliability,
        description: "AddDbContext registers the context as scoped: one per request. A singleton that takes it in its constructor keeps the first one forever. "
            + "Concurrent requests then share it, which throws, and it caches every entity it ever loaded. A hosted service (AddHostedService) is a singleton too. "
            + "ASP.NET Core checks for this only in development, and not for services created on a background thread.");

    public static readonly DiagnosticDescriptor UntranslatableQueryMember = Create(
        DiagnosticIds.UntranslatableQueryMember,
        title: "Query uses a member that cannot be translated to SQL",
        messageFormat: "'{0}' cannot be translated to SQL, so this query throws InvalidOperationException when it runs; {1}",
        category: DiagnosticCategories.Reliability,
        description: "Entity Framework Core translates a query's filters and sort keys to SQL. Your own methods, computed or [NotMapped] properties, and the "
            + "StringComparison overloads of string methods have no SQL translation, so the query compiles and then throws \"could not be translated\" at run time.");

    public static readonly DiagnosticDescriptor StaticHttpClientIgnoresDns = Create(
        DiagnosticIds.StaticHttpClientIgnoresDns,
        title: "Static HttpClient never sees DNS changes",
        messageFormat: "This static HttpClient keeps its connections open forever, so it keeps calling the old server after a DNS change or failover; give it a SocketsHttpHandler with PooledConnectionLifetime set",
        category: DiagnosticCategories.Reliability,
        description: "A shared HttpClient avoids running out of sockets, but its connections stay open as long as they are used, and DNS is looked up only when a "
            + "connection opens. After a deployment slot swap, a failover or a load balancer change, the client keeps sending requests to the old address. "
            + "PooledConnectionLifetime closes connections after a set time so DNS is looked up again.");

    public static readonly DiagnosticDescriptor MiddlewareOrder = Create(
        DiagnosticIds.MiddlewareOrder,
        title: "Middleware is added in the wrong order",
        messageFormat: "'{0}' is added after '{1}', {2}; add '{0}' before '{1}'",
        category: DiagnosticCategories.Reliability,
        description: "ASP.NET Core runs middleware in the order it is added. Authentication must run before authorization, or every request is anonymous when it is "
            + "authorized. CORS must run before authorization, or browsers get a 401 without CORS headers and block the response.");

    public static readonly DiagnosticDescriptor OpenRedirect = Create(
        DiagnosticIds.OpenRedirect,
        title: "Redirect to a URL from the request",
        messageFormat: "'{0}' redirects to '{1}', which comes from the request, so a link to this site can send users to any website (open redirect); use LocalRedirect, or check the URL with Url.IsLocalUrl first",
        category: DiagnosticCategories.Security,
        description: "A redirect target taken from the request, such as a returnUrl parameter, lets attackers build links on your domain that land on their site, "
            + "a convincing start for phishing, especially after sign-in. LocalRedirect and Url.IsLocalUrl accept only URLs on this site.");

    public static readonly DiagnosticDescriptor EntityBoundFromRequest = Create(
        DiagnosticIds.EntityBoundFromRequest,
        title: "Entity bound from the request is saved",
        messageFormat: "'{0}' is bound from the request and saved with '{1}', so a client can set any of its properties, including ones it should not change; bind a model with only the editable fields and copy them onto the entity",
        category: DiagnosticCategories.Security,
        description: "Model binding fills every public property it finds in the request. When the bound object is an Entity Framework Core entity and is passed to "
            + "Add, Update or Attach, a client can set fields the form never showed, such as an owner ID, a price or an IsAdmin flag (overposting, or mass assignment).");

    public static readonly DiagnosticDescriptor ForwardedHeadersFromAnyone = Create(
        DiagnosticIds.ForwardedHeadersFromAnyone,
        title: "Forwarded headers are accepted from any client",
        messageFormat: "Clearing both KnownProxies and '{0}' makes the app trust X-Forwarded-For and X-Forwarded-Proto from any client, so anyone can fake their IP address and scheme; add your proxy's address instead",
        category: DiagnosticCategories.Security,
        description: "The forwarded headers middleware replaces the client IP address and scheme with values from X-Forwarded-* headers, but only for requests "
            + "from known proxies. With both lists empty, every client is trusted: attackers set their own IP address to get past IP rate limits, allow lists and audit logs.");

    public static readonly DiagnosticDescriptor HttpsMetadataNotRequired = Create(
        DiagnosticIds.HttpsMetadataNotRequired,
        title: "Authentication metadata is allowed over HTTP outside development",
        messageFormat: "'RequireHttpsMetadata = false' lets the app download signing keys over plain HTTP, so anyone on the network can replace them and sign their own tokens; set it only in development",
        category: DiagnosticCategories.Security,
        description: "JWT bearer and OpenID Connect authentication download the identity provider's signing keys from its metadata address. Over HTTP, an attacker on "
            + "the network can serve their own keys, and the app then accepts tokens the attacker signed.");

    public static readonly DiagnosticDescriptor ExceptionDetailsReturned = Create(
        DiagnosticIds.ExceptionDetailsReturned,
        title: "Exception details are returned to the client",
        messageFormat: "'{0}' sends exception details to the client, which can reveal SQL, table names, file paths, server names and internal code; log the exception and return a generic message",
        category: DiagnosticCategories.Security,
        description: "Messages of database, network and file exceptions, and every stack trace, describe how the application works inside. Returned in a response, "
            + "they help attackers plan the next request. Log the exception and send a message written for the client.");

    public static readonly DiagnosticDescriptor ConnectionStringPassword = Create(
        DiagnosticIds.ConnectionStringPassword,
        title: "Connection string password is written in the source code",
        messageFormat: "This connection string contains a password written in the source code, so anyone who can read the code can connect to the database; load it from configuration or a secret store",
        category: DiagnosticCategories.Security,
        description: "A password in the source code is in every clone, fork, build log and decompiled assembly, and it cannot be changed without a release. "
            + "Read the connection string from configuration, user secrets in development, and a secret store or managed identity in production.");

    public static readonly DiagnosticDescriptor HardCodedSigningKey = Create(
        DiagnosticIds.HardCodedSigningKey,
        title: "Token signing key is written in the source code",
        messageFormat: "The key that signs tokens is written in the source code, so anyone who can read the code can create valid tokens for any user; load it from configuration or a secret store",
        category: DiagnosticCategories.Security,
        description: "A SymmetricSecurityKey both signs and checks JSON Web Tokens. Anyone who knows it can sign a token with any user, role and expiry, "
            + "and the application accepts it. A key in the source code is in every clone, build log and decompiled assembly, and it cannot be rotated without a release.");

    public static readonly DiagnosticDescriptor SensitiveDataLoggingEnabled = Create(
        DiagnosticIds.SensitiveDataLoggingEnabled,
        title: "Sensitive data logging is turned on outside development",
        messageFormat: "'EnableSensitiveDataLogging' writes query parameter values and entity data, such as passwords and personal details, to the logs; turn it on only in development",
        category: DiagnosticCategories.Security,
        description: "With sensitive data logging, Entity Framework Core includes the values of query parameters and entity properties in logs and exception messages. "
            + "In production those logs reach log files, monitoring tools and the people who read them. "
            + "Pass a condition, such as EnableSensitiveDataLogging(environment.IsDevelopment()), or call it inside an if.");

    public static readonly DiagnosticDescriptor DeveloperExceptionPageEnabled = Create(
        DiagnosticIds.DeveloperExceptionPageEnabled,
        title: "Developer exception page is turned on outside development",
        messageFormat: "'UseDeveloperExceptionPage' shows stack traces, source code and request details to anyone who triggers an error; turn it on only in development",
        category: DiagnosticCategories.Security,
        description: "The developer exception page shows the exception, stack trace, lines of source code, query string, cookies and headers. "
            + "Outside development it tells attackers how the application works. ASP.NET Core 6 and later turn it on in development by themselves, "
            + "so the call is usually not needed at all; otherwise put it inside if (app.Environment.IsDevelopment()).");

    public static readonly DiagnosticDescriptor SqlBuiltFromStrings = Create(
        DiagnosticIds.SqlBuiltFromStrings,
        title: "SQL is built by inserting values into the string",
        messageFormat: "The SQL passed to '{0}' inserts values into the string, which allows SQL injection; use parameters such as @name and pass the values separately",
        category: DiagnosticCategories.Security,
        description: "When a value is concatenated or interpolated into SQL, a value that contains a quote can end the string and run its own SQL. "
            + "Parameters send the value separately from the SQL text, so it is never run. Numbers, dates, GUIDs and enums are not reported.");

    public static readonly DiagnosticDescriptor CorsAnyOriginWithCredentials = Create(
        DiagnosticIds.CorsAnyOriginWithCredentials,
        title: "CORS policy accepts any origin with credentials",
        messageFormat: "'SetIsOriginAllowed' accepts every origin and 'AllowCredentials' lets them send cookies, so any website can call this API as the signed-in user; list trusted origins with 'WithOrigins'",
        category: DiagnosticCategories.Security,
        description: "Browsers block AllowAnyOrigin with AllowCredentials, but SetIsOriginAllowed(_ => true) gets around that by echoing back "
            + "whatever origin asks. Any website a signed-in user visits can then read and change their data through this API.");

    public static readonly DiagnosticDescriptor TokenValidationDisabled = Create(
        DiagnosticIds.TokenValidationDisabled,
        title: "JSON Web Token check is turned off",
        messageFormat: "'{0} = false' turns off a token check: {1}",
        category: DiagnosticCategories.Security,
        description: "TokenValidationParameters checks who issued a token, who it is for, when it expires and that it is signed. "
            + "Turning a check off lets attackers use tokens that should be rejected.");

    public static readonly DiagnosticDescriptor CertificateValidationDisabled = Create(
        DiagnosticIds.CertificateValidationDisabled,
        title: "TLS certificate validation is turned off",
        messageFormat: "'{0}' accepts every certificate, so anyone who can intercept the connection can read and change its traffic; remove it or check the certificate",
        category: DiagnosticCategories.Security,
        description: "A certificate validation callback that always returns true, or DangerousAcceptAnyServerCertificateValidator, "
            + "makes HTTPS accept any certificate, including one an attacker made. The connection is still encrypted, but to the attacker.");

    private static DiagnosticDescriptor Create(
        string id,
        string title,
        string messageFormat,
        string category,
        string description,
        DiagnosticSeverity severity = DiagnosticSeverity.Warning)
    {
        return new DiagnosticDescriptor(
            id,
            title,
            messageFormat,
            category,
            severity,
            isEnabledByDefault: true,
            description: description,
            helpLinkUri: HelpLinkBase + id);
    }
}
