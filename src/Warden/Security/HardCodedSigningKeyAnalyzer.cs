using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5005: reports a <c>SymmetricSecurityKey</c>, the key that signs and checks JSON Web Tokens, made from bytes
/// written in the source code.
/// </summary>
/// <example>
/// <code>
/// new SymmetricSecurityKey(Encoding.UTF8.GetBytes("my-super-secret-key-1234567890"))   // reported
/// new SymmetricSecurityKey(Convert.FromBase64String(SigningKeyConstant))               // reported
/// new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!))          // not reported
/// </code>
/// </example>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HardCodedSigningKeyAnalyzer : DiagnosticAnalyzer
{
    private const string KeyTypeName = "Microsoft.IdentityModel.Tokens.SymmetricSecurityKey";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.HardCodedSigningKey);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var compilation = compilationContext.Compilation;
            var keyType = compilation.GetTypeByMetadataName(KeyTypeName);
            if (keyType is null)
            {
                return;
            }

            var types = new KnownTypes(
                compilation.GetTypeByMetadataName("System.Text.Encoding"),
                compilation.GetTypeByMetadataName("System.Convert"));

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeCreation(operationContext, keyType, types),
                OperationKind.ObjectCreation);
        });
    }

    private static void AnalyzeCreation(OperationAnalysisContext context, INamedTypeSymbol keyType, KnownTypes types)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (!SymbolEqualityComparer.Default.Equals(creation.Type, keyType)
            || creation.Arguments.Length == 0
            || !IsWrittenInSource(creation.Arguments[0].Value, types))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.HardCodedSigningKey,
            creation.Syntax.GetLocation()));
    }

    /// <summary>True when the key bytes come straight from a constant: a string literal, a const, or a byte array of constants.</summary>
    private static bool IsWrittenInSource(IOperation value, KnownTypes types)
    {
        value = value.SkipImplicitConversions();

        if (value is IArrayCreationOperation { Initializer.ElementValues: { Length: > 0 } elements })
        {
            return elements.All(element => element.ConstantValue.HasValue);
        }

        if (value is not IInvocationOperation call)
        {
            return false;
        }

        var method = call.TargetMethod;

        // "secret"u8.ToArray()
        if (method.Name == "ToArray" && call.Instance?.SkipImplicitConversions() is IUtf8StringOperation)
        {
            return true;
        }

        // Encoding.UTF8.GetBytes("secret"), Encoding.ASCII.GetBytes(SecretConstant)
        var fromText = (method.Name == "GetBytes" && method.ContainingType.IsOrInheritsFrom(types.Encoding))
            || (method.Name is "FromBase64String" or "FromHexString"
                && SymbolEqualityComparer.Default.Equals(method.ContainingType, types.Convert));

        return fromText
            && call.Arguments.Length == 1
            && call.Arguments[0].Value.ConstantValue is { HasValue: true, Value: string };
    }

    private sealed class KnownTypes(INamedTypeSymbol? encoding, INamedTypeSymbol? convert)
    {
        public INamedTypeSymbol? Encoding { get; } = encoding;

        public INamedTypeSymbol? Convert { get; } = convert;
    }
}
