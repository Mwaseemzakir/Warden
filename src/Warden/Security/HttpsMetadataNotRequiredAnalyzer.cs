using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5011: reports <c>RequireHttpsMetadata = false</c> on JWT bearer or OpenID Connect options that is not limited
/// to development.
/// </summary>
/// <example>
/// <code>
/// .AddJwtBearer(options =&gt; options.RequireHttpsMetadata = false);                                  // reported
/// .AddJwtBearer(options =&gt; options.RequireHttpsMetadata = !builder.Environment.IsDevelopment());   // not reported
/// </code>
/// </example>
/// <remarks>
/// Not reported: a value decided at run time, an assignment under any condition, a <c>#if</c>, an early return, or a
/// method whose name contains "Development" or "Debug". See <see cref="ConditionalCode"/>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HttpsMetadataNotRequiredAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.HttpsMetadataNotRequired);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeAssignment, OperationKind.SimpleAssignment);
    }

    private static void AnalyzeAssignment(OperationAnalysisContext context)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        if (assignment.Target is not IPropertyReferenceOperation { Property: { Name: "RequireHttpsMetadata" } property }
            || !property.ContainingType.IsInNamespace("Microsoft.AspNetCore.Authentication")
            || assignment.Value.ConstantValue is not { HasValue: true, Value: false }
            || ConditionalCode.RunsOnlyUnderACondition(assignment, context.ContainingSymbol))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.HttpsMetadataNotRequired,
            assignment.Syntax.GetLocation()));
    }
}
