using Microsoft.CodeAnalysis;

namespace Warden;

/// <summary>
/// The descriptor for every Warden rule, in one place so titles, messages and help links stay consistent.
/// </summary>
internal static class DiagnosticDescriptors
{
    private const string HelpLinkBase = "https://github.com/Mwaseemzakir/Warden/blob/main/docs/rules/";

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
            helpLinkUri: HelpLinkBase + id + ".md");
    }
}
