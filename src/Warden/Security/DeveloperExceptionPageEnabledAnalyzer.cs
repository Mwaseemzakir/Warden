using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5007: reports <c>UseDeveloperExceptionPage()</c> that is not limited to development.
/// </summary>
/// <example>
/// <code>
/// app.UseDeveloperExceptionPage();                                              // reported
/// if (app.Environment.IsDevelopment()) { app.UseDeveloperExceptionPage(); }     // not reported
/// </code>
/// </example>
/// <remarks>
/// Not reported: a call under any condition, a <c>#if</c>, an early return, or in a method whose name contains
/// "Development" or "Debug", such as <c>Startup.ConfigureDevelopment</c>. See <see cref="ConditionalCode"/>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DeveloperExceptionPageEnabledAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.DeveloperExceptionPageEnabled);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod;
        if (method.Name != "UseDeveloperExceptionPage"
            || !method.ContainingType.IsInNamespace("Microsoft.AspNetCore.Builder")
            || ConditionalCode.RunsOnlyUnderACondition(call, context.ContainingSymbol))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.DeveloperExceptionPageEnabled,
            call.GetMethodNameLocation()));
    }
}
