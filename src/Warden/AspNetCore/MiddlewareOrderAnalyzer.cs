using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.AspNetCore;

/// <summary>
/// WRD2005: reports ASP.NET Core middleware added after middleware it must come before:
/// <c>UseAuthentication</c> or <c>UseCors</c> after <c>UseAuthorization</c> on the same application.
/// </summary>
/// <example>
/// <code>
/// app.UseAuthorization();
/// app.UseAuthentication();   // reported
/// </code>
/// </example>
/// <remarks>
/// Only calls on the same variable, in the same method, are compared. ASP.NET Core's own ASP0001 already reports
/// UseAuthorization in the wrong place relative to UseRouting and UseEndpoints.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MiddlewareOrderAnalyzer : DiagnosticAnalyzer
{
    /// <summary>Middleware that must come before UseAuthorization, and what goes wrong when it comes after.</summary>
    private static readonly ImmutableDictionary<string, string> MustPrecedeAuthorization = ImmutableDictionary.CreateRange(new[]
    {
        new System.Collections.Generic.KeyValuePair<string, string>(
            "UseAuthentication",
            "so the user is not signed in yet when authorization runs and endpoints that need authorization reject every request"),
        new System.Collections.Generic.KeyValuePair<string, string>(
            "UseCors",
            "so a 401 from authorization has no CORS headers and browsers block it, along with every preflight request to those endpoints"),
    });

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.MiddlewareOrder);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (!MustPrecedeAuthorization.TryGetValue(call.TargetMethod.Name, out var consequence)
            || !IsMiddleware(call)
            || GetApplication(call) is not { } application)
        {
            return;
        }

        var authorization = call.GetExecutableBody()
            .DescendantsInSameBody()
            .OfType<IInvocationOperation>()
            .FirstOrDefault(other => other.TargetMethod.Name == "UseAuthorization"
                && IsMiddleware(other)
                && other.GetMethodNameLocation().SourceSpan.Start < call.GetMethodNameLocation().SourceSpan.Start
                && SymbolEqualityComparer.Default.Equals(GetApplication(other), application));
        if (authorization is null)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.MiddlewareOrder,
            call.GetMethodNameLocation(),
            call.TargetMethod.Name,
            "UseAuthorization",
            consequence));
    }

    private static bool IsMiddleware(IInvocationOperation call) =>
        call.TargetMethod.ContainingType.IsInNamespace("Microsoft.AspNetCore.Builder");

    /// <summary>The variable the middleware is added to: <c>app</c> in <c>app.UseAuthorization()</c> and in <c>app.UseRouting().UseAuthorization()</c>.</summary>
    private static ISymbol? GetApplication(IInvocationOperation call)
    {
        var receiver = call.GetReceiver();
        while (receiver is IInvocationOperation inner && IsMiddleware(inner))
        {
            receiver = inner.GetReceiver();
        }

        return receiver?.GetReferencedSymbol();
    }
}
