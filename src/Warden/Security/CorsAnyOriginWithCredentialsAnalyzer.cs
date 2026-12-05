using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5002: reports a CORS policy that accepts every origin through <c>SetIsOriginAllowed(_ =&gt; true)</c>
/// and also calls <c>AllowCredentials()</c>.
/// </summary>
/// <example>
/// <code>
/// policy.SetIsOriginAllowed(_ =&gt; true).AllowCredentials();          // reported
/// policy.WithOrigins("https://app.example.com").AllowCredentials();  // fine
/// </code>
/// </example>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CorsAnyOriginWithCredentialsAnalyzer : DiagnosticAnalyzer
{
    private const string PolicyBuilderTypeName = "Microsoft.AspNetCore.Cors.Infrastructure.CorsPolicyBuilder";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.CorsAnyOriginWithCredentials);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var policyBuilder = compilationContext.Compilation.GetTypeByMetadataName(PolicyBuilderTypeName);
            if (policyBuilder is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, policyBuilder),
                OperationKind.Invocation);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, INamedTypeSymbol policyBuilder)
    {
        var call = (IInvocationOperation)context.Operation;
        if (!IsPolicyCall(call, policyBuilder, "SetIsOriginAllowed")
            || call.Arguments.Length != 1
            || !call.Arguments[0].Value.IsLambdaThatAlwaysReturnsTrue()
            || !AllowsCredentials(call, policyBuilder))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.CorsAnyOriginWithCredentials,
            call.GetMethodNameLocation()));
    }

    /// <summary>
    /// True when the same policy builder calls AllowCredentials: later or earlier in the same fluent chain,
    /// or in another statement on the same variable.
    /// </summary>
    private static bool AllowsCredentials(IInvocationOperation setIsOriginAllowed, INamedTypeSymbol policyBuilder)
    {
        // policy.SetIsOriginAllowed(...).AllowCredentials()
        IOperation current = setIsOriginAllowed;
        while (current.Parent is IInvocationOperation outer && outer.Instance == current)
        {
            if (IsPolicyCall(outer, policyBuilder, "AllowCredentials"))
            {
                return true;
            }

            current = outer;
        }

        // policy.AllowCredentials().SetIsOriginAllowed(...)
        var root = setIsOriginAllowed.Instance;
        while (root is IInvocationOperation inner)
        {
            if (IsPolicyCall(inner, policyBuilder, "AllowCredentials"))
            {
                return true;
            }

            root = inner.Instance;
        }

        // policy.SetIsOriginAllowed(...); policy.AllowCredentials();
        var builderVariable = GetVariable(root);
        if (builderVariable is null)
        {
            return false;
        }

        return setIsOriginAllowed.GetRoot()
            .Descendants()
            .OfType<IInvocationOperation>()
            .Any(call => IsPolicyCall(call, policyBuilder, "AllowCredentials")
                && SymbolEqualityComparer.Default.Equals(GetVariable(GetChainRoot(call)), builderVariable));
    }

    private static IOperation? GetChainRoot(IInvocationOperation call)
    {
        var root = call.Instance;
        while (root is IInvocationOperation inner)
        {
            root = inner.Instance;
        }

        return root;
    }

    private static ISymbol? GetVariable(IOperation? operation) => operation switch
    {
        IParameterReferenceOperation parameter => parameter.Parameter,
        ILocalReferenceOperation local => local.Local,
        _ => null,
    };

    private static bool IsPolicyCall(IInvocationOperation call, INamedTypeSymbol policyBuilder, string name) =>
        call.TargetMethod.Name == name
        && SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType, policyBuilder);
}
