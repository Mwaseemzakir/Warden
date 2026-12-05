using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5004: reports a TLS certificate validation callback that accepts every certificate.
/// </summary>
/// <example>
/// <code>
/// handler.ServerCertificateCustomValidationCallback = (message, cert, chain, errors) =&gt; true;                    // reported
/// handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator; // reported
/// ServicePointManager.ServerCertificateValidationCallback += (sender, cert, chain, errors) =&gt; true;                // reported
/// </code>
/// </example>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CertificateValidationDisabledAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> CallbackProperties = ImmutableHashSet.Create(
        "ServerCertificateCustomValidationCallback",   // HttpClientHandler
        "RemoteCertificateValidationCallback",         // SslClientAuthenticationOptions, SocketsHttpHandler.SslOptions
        "ServerCertificateValidationCallback");        // ServicePointManager, HttpWebRequest

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.CertificateValidationDisabled);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeAssignment, OperationKind.SimpleAssignment, OperationKind.CompoundAssignment);
    }

    private static void AnalyzeAssignment(OperationAnalysisContext context)
    {
        var assignment = (IAssignmentOperation)context.Operation;
        if (assignment.Target is not IPropertyReferenceOperation { Property: var property }
            || !CallbackProperties.Contains(property.Name)
            || !property.ContainingType.IsInNamespace("System.Net")
            || !AcceptsEveryCertificate(assignment.Value))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.CertificateValidationDisabled,
            assignment.Syntax.GetLocation(),
            property.Name));
    }

    private static bool AcceptsEveryCertificate(IOperation value)
    {
        if (value.IsLambdaThatAlwaysReturnsTrue())
        {
            return true;
        }

        return value.SkipImplicitConversions() is IPropertyReferenceOperation
        {
            Property.Name: "DangerousAcceptAnyServerCertificateValidator",
        };
    }
}
