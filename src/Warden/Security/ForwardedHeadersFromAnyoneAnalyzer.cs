using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5010: reports <c>ForwardedHeadersOptions</c> with both <c>KnownProxies</c> and <c>KnownNetworks</c>
/// (<c>KnownIPNetworks</c> in .NET 10) cleared, which makes the app trust X-Forwarded-* headers from any client.
/// </summary>
/// <example>
/// <code>
/// builder.Services.Configure&lt;ForwardedHeadersOptions&gt;(options =&gt;
/// {
///     options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
///     options.KnownNetworks.Clear();
///     options.KnownProxies.Clear();     // reported
/// });
/// </code>
/// </example>
/// <remarks>
/// Not reported when the same code adds an address back to either list, or clears only one of them: the other list
/// still holds the loopback address, so only a proxy on the same machine is trusted.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ForwardedHeadersFromAnyoneAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> NetworkLists = ImmutableHashSet.Create("KnownNetworks", "KnownIPNetworks");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.ForwardedHeadersFromAnyone);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (call.TargetMethod.Name != "Clear" || GetList(call) is not { Property.Name: "KnownProxies" } proxies)
        {
            return;
        }

        var options = proxies.Instance?.GetReferencedSymbol();
        var listCalls = call.GetExecutableBody()
            .DescendantsInSameBody()
            .OfType<IInvocationOperation>()
            .Select(other => (Call: other, List: GetList(other)))
            .Where(pair => pair.List is not null
                && SymbolEqualityComparer.Default.Equals(pair.List.Instance?.GetReferencedSymbol(), options))
            .ToList();

        var networks = listCalls.FirstOrDefault(pair => pair.Call.TargetMethod.Name == "Clear" && NetworkLists.Contains(pair.List!.Property.Name));
        var addsBack = listCalls.Any(pair => pair.Call.TargetMethod.Name is "Add" or "Insert");
        if (networks.List is null || addsBack)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.ForwardedHeadersFromAnyone,
            call.Syntax.GetLocation(),
            networks.List.Property.Name));
    }

    /// <summary>The ForwardedHeadersOptions list a call is made on: <c>options.KnownProxies</c> in <c>options.KnownProxies.Clear()</c>.</summary>
    private static IPropertyReferenceOperation? GetList(IInvocationOperation call) =>
        call.Instance?.SkipImplicitConversions() is IPropertyReferenceOperation
        {
            Property: { Name: "KnownProxies" or "KnownNetworks" or "KnownIPNetworks", ContainingType.Name: "ForwardedHeadersOptions" },
        } list
            ? list
            : null;
}
