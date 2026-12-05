using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Linq;

/// <summary>
/// WRD1002: reports a LINQ operator called on an <c>IQueryable</c> that binds to <c>Enumerable</c>, which happens
/// when it is given a delegate (a method group or a <c>Func</c>) instead of a lambda.
/// </summary>
/// <example>
/// <code>
/// db.Orders.Where(IsOpen)                  // reported: loads every order, filters in memory
/// Func&lt;Order, bool&gt; open = o =&gt; o.IsOpen;
/// db.Orders.Where(open)                    // reported
/// db.Orders.Where(o =&gt; o.IsOpen)           // fine: Queryable.Where, runs in the database
/// </code>
/// </example>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DelegateOnQueryableAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.DelegateOnQueryable);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var compilation = compilationContext.Compilation;
            var enumerableType = compilation.GetTypeByMetadataName("System.Linq.Enumerable");
            var queryableType = compilation.GetTypeByMetadataName("System.Linq.Queryable");
            var queryableInterface = compilation.GetTypeByMetadataName("System.Linq.IQueryable");
            if (enumerableType is null || queryableType is null || queryableInterface is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, enumerableType, queryableType, queryableInterface),
                OperationKind.Invocation);
        });
    }

    private static void AnalyzeInvocation(
        OperationAnalysisContext context,
        INamedTypeSymbol enumerableType,
        INamedTypeSymbol queryableType,
        INamedTypeSymbol queryableInterface)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod;

        // Only operators Queryable also has: AsEnumerable, ToList and the like are meant to leave the query.
        if (!SymbolEqualityComparer.Default.Equals(method.ContainingType, enumerableType)
            || call.Arguments.Length == 0
            || queryableType.GetMembers(method.Name).IsEmpty)
        {
            return;
        }

        var sourceArgument = call.Arguments[0].Value;

        // Enumerable.Where(query, predicate), written as a static call, picks Enumerable on purpose.
        if (sourceArgument.Syntax.Parent is ArgumentSyntax)
        {
            return;
        }

        if (!sourceArgument.SkipImplicitConversions().Type.IsOrImplements(queryableInterface))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.DelegateOnQueryable,
            call.GetMethodNameLocation(),
            method.Name));
    }
}
