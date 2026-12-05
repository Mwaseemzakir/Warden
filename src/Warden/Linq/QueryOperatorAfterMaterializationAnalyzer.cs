using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Linq;

/// <summary>
/// WRD1001: reports a filtering, paging or aggregating LINQ operator that runs on the result of
/// ToList, ToArray or ToHashSet (or their async versions) called on an <c>IQueryable</c>.
/// </summary>
/// <example>
/// <code>
/// db.Orders.ToList().Where(o => o.IsOpen)      // reported: loads every order
/// db.Orders.Where(o => o.IsOpen).ToList()      // fine: filters in the database
/// </code>
/// </example>
[DiagnosticAnalyzer(Microsoft.CodeAnalysis.LanguageNames.CSharp)]
public sealed class QueryOperatorAfterMaterializationAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.QueryOperatorAfterMaterialization);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var enumerableType = compilationContext.Compilation.GetTypeByMetadataName("System.Linq.Enumerable");
            var queryableInterface = compilationContext.Compilation.GetTypeByMetadataName("System.Linq.IQueryable");
            if (enumerableType is null || queryableInterface is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, enumerableType, queryableInterface),
                OperationKind.Invocation);
        });
    }

    private static void AnalyzeInvocation(
        OperationAnalysisContext context,
        INamedTypeSymbol enumerableType,
        INamedTypeSymbol queryableInterface)
    {
        var operatorCall = (IInvocationOperation)context.Operation;
        var operatorMethod = operatorCall.TargetMethod;

        if (!LinqFacts.IsReducingOperator(operatorMethod.Name)
            || !SymbolEqualityComparer.Default.Equals(operatorMethod.ContainingType, enumerableType)
            || operatorCall.Arguments.Length == 0)
        {
            return;
        }

        // Enumerable operators are extension methods: argument 0 is the sequence they run on.
        var source = operatorCall.Arguments[0].Value.SkipImplicitConversions();

        var materializerCall = GetSyncMaterializer(source, enumerableType)
            ?? GetAwaitedAsyncMaterializer(source);
        if (materializerCall is null)
        {
            return;
        }

        var query = materializerCall.GetReceiver();
        if (query is null || !query.Type.IsOrImplements(queryableInterface))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.QueryOperatorAfterMaterialization,
            GetLocation(materializerCall, operatorCall),
            operatorMethod.Name,
            materializerCall.TargetMethod.Name));
    }

    /// <summary>Matches <c>query.ToList()</c>, <c>query.ToArray()</c> and <c>query.ToHashSet()</c>.</summary>
    private static IInvocationOperation? GetSyncMaterializer(IOperation source, INamedTypeSymbol enumerableType)
    {
        return source is IInvocationOperation invocation
            && LinqFacts.Materializers.Contains(invocation.TargetMethod.Name)
            && SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingType, enumerableType)
                ? invocation
                : null;
    }

    /// <summary>Matches <c>await query.ToListAsync()</c>, with or without <c>.ConfigureAwait(...)</c>.</summary>
    private static IInvocationOperation? GetAwaitedAsyncMaterializer(IOperation source)
    {
        if (source is not IAwaitOperation awaitOperation)
        {
            return null;
        }

        var awaited = awaitOperation.Operation.SkipImplicitConversions();
        if (awaited is IInvocationOperation { TargetMethod.Name: "ConfigureAwait", Instance: { } task })
        {
            awaited = task.SkipImplicitConversions();
        }

        return awaited is IInvocationOperation invocation
            && LinqFacts.AsyncMaterializers.Contains(invocation.TargetMethod.Name)
                ? invocation
                : null;
    }

    /// <summary>
    /// Underlines from the materializer's name to the end of the operator call:
    /// <c>db.Orders.[|ToList().Where(o => o.IsOpen)|]</c>.
    /// </summary>
    private static Location GetLocation(IInvocationOperation materializerCall, IInvocationOperation operatorCall)
    {
        var start = materializerCall.GetMethodNameLocation().SourceSpan.Start;
        var end = operatorCall.Syntax.Span.End;
        return Location.Create(operatorCall.Syntax.SyntaxTree, Microsoft.CodeAnalysis.Text.TextSpan.FromBounds(start, end));
    }
}
