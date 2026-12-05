using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Warden.Security;

/// <summary>
/// WRD5003: reports a JSON Web Token check turned off on <c>TokenValidationParameters</c>, such as
/// <c>ValidateLifetime = false</c>.
/// </summary>
/// <remarks>
/// <c>ValidateIssuer = false</c> and <c>ValidateAudience = false</c> are not reported when the same initializer sets
/// <c>IssuerValidator</c> or <c>AudienceValidator</c>: multi-tenant apps replace the built-in check with their own.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TokenValidationDisabledAnalyzer : DiagnosticAnalyzer
{
    private const string ParametersTypeName = "Microsoft.IdentityModel.Tokens.TokenValidationParameters";

    /// <summary>Each check and what turning it off lets through.</summary>
    private static readonly ImmutableDictionary<string, string> Consequences = ImmutableDictionary.CreateRange(new[]
    {
        Pair("ValidateIssuer", "tokens from any issuer are accepted"),
        Pair("ValidateAudience", "tokens issued for other applications are accepted"),
        Pair("ValidateLifetime", "expired tokens are accepted"),
        Pair("RequireExpirationTime", "tokens that never expire are accepted"),
        Pair("RequireSignedTokens", "unsigned tokens, which anyone can create, are accepted"),
    });

    /// <summary>A custom validator that replaces a check, so turning the built-in one off is intended.</summary>
    private static readonly ImmutableDictionary<string, string> Replacements = ImmutableDictionary.CreateRange(new[]
    {
        Pair("ValidateIssuer", "IssuerValidator"),
        Pair("ValidateAudience", "AudienceValidator"),
    });

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.TokenValidationDisabled);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var parametersType = compilationContext.Compilation.GetTypeByMetadataName(ParametersTypeName);
            if (parametersType is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeAssignment(operationContext, parametersType),
                OperationKind.SimpleAssignment);
        });
    }

    private static void AnalyzeAssignment(OperationAnalysisContext context, INamedTypeSymbol parametersType)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        if (assignment.Target is not IPropertyReferenceOperation { Property: var property }
            || !SymbolEqualityComparer.Default.Equals(property.ContainingType, parametersType)
            || !Consequences.TryGetValue(property.Name, out var consequence)
            || assignment.Value.ConstantValue is not { HasValue: true, Value: false }
            || IsReplacedByCustomValidator(assignment, property.Name))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.TokenValidationDisabled,
            assignment.Syntax.GetLocation(),
            property.Name,
            consequence));
    }

    private static bool IsReplacedByCustomValidator(ISimpleAssignmentOperation assignment, string propertyName)
    {
        return Replacements.TryGetValue(propertyName, out var validatorName)
            && assignment.Parent is IObjectOrCollectionInitializerOperation initializer
            && initializer.Initializers
                .OfType<ISimpleAssignmentOperation>()
                .Any(other => other.Target is IPropertyReferenceOperation { Property.Name: var name } && name == validatorName);
    }

    private static System.Collections.Generic.KeyValuePair<string, string> Pair(string key, string value) => new(key, value);
}
