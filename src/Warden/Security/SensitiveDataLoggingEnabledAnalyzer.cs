using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5006: reports Entity Framework Core <c>EnableSensitiveDataLogging()</c> that is not limited to development.
/// </summary>
/// <example>
/// <code>
/// options.UseSqlServer(connectionString).EnableSensitiveDataLogging();                  // reported
/// options.EnableSensitiveDataLogging(builder.Environment.IsDevelopment());               // not reported
/// if (builder.Environment.IsDevelopment()) { options.EnableSensitiveDataLogging(); }     // not reported
/// </code>
/// </example>
/// <remarks>
/// Not reported: a call with a non-constant argument (the caller decides), a call under any condition, a <c>#if</c>,
/// an early return, or in a method whose name contains "Development" or "Debug". See <see cref="ConditionalCode"/>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SensitiveDataLoggingEnabledAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.SensitiveDataLoggingEnabled);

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
        if (method.Name != "EnableSensitiveDataLogging"
            || !method.ContainingType.IsInNamespace("Microsoft.EntityFrameworkCore")
            || !AlwaysTurnsOn(call)
            || ConditionalCode.RunsOnlyUnderACondition(call, context.ContainingSymbol))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.SensitiveDataLoggingEnabled,
            call.GetMethodNameLocation()));
    }

    /// <summary><c>EnableSensitiveDataLogging()</c> and <c>EnableSensitiveDataLogging(true)</c>, not a value decided at run time.</summary>
    private static bool AlwaysTurnsOn(IInvocationOperation call) =>
        call.Arguments
            .Where(argument => argument.Parameter?.Type.SpecialType == SpecialType.System_Boolean)
            .All(argument => argument.ArgumentKind == ArgumentKind.DefaultValue
                || argument.Value.ConstantValue is { HasValue: true, Value: true });
}
