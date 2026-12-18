using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Linq;

/// <summary>
/// WRD1003: reports a database query that runs inside a <c>foreach</c> loop and depends on the loop,
/// so it runs once per item (the N+1 problem).
/// </summary>
/// <example>
/// <code>
/// foreach (var order in orders)
/// {
///     var customer = db.Customers.First(c =&gt; c.Id == order.CustomerId);   // reported
/// }
/// </code>
/// </example>
/// <remarks>
/// To keep false positives low, a query is reported only when it reads the loop variable or a variable declared
/// inside the loop. A loop over batches (a variable that is itself a collection, such as from Chunk) is not reported,
/// and neither is a query inside a lambda in the loop.
/// Methods named in the <c>warden.query_methods</c> option, such as repository methods, count as queries too.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class QueryInLoopAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.QueryInLoop);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var compilation = compilationContext.Compilation;
            var types = new LinqTypes(
                compilation.GetTypeByMetadataName("System.Linq.Enumerable"),
                compilation.GetTypeByMetadataName("System.Linq.Queryable"),
                compilation.GetTypeByMetadataName("System.Linq.IQueryable"));
            if (types.QueryableInterface is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, types),
                OperationKind.Invocation);

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeForEach(operationContext, types),
                OperationKind.Loop);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, LinqTypes types)
    {
        var call = (IInvocationOperation)context.Operation;
        var queryMethods = MethodPatterns.Read(context.Options, call.Syntax.SyntaxTree, MethodPatterns.QueryMethodsKey);
        if (!(RunsQuery(call, types) || queryMethods.Matches(call.TargetMethod)) || !RunsPerIteration(call))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.QueryInLoop,
            call.GetMethodNameLocation(),
            call.TargetMethod.Name));
    }

    /// <summary>An inner <c>foreach</c> over an <c>IQueryable</c> runs the query too.</summary>
    private static void AnalyzeForEach(OperationAnalysisContext context, LinqTypes types)
    {
        if (context.Operation is not IForEachLoopOperation innerLoop)
        {
            return;
        }

        var collection = innerLoop.Collection.SkipImplicitConversions();
        if (!collection.Type.IsOrImplements(types.QueryableInterface) || !RunsPerIteration(collection))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.QueryInLoop,
            collection.Syntax.GetLocation(),
            "foreach"));
    }

    private static bool RunsQuery(IInvocationOperation call, LinqTypes types)
    {
        var receiver = call.GetReceiver();
        if (receiver is null || !receiver.Type.IsOrImplements(types.QueryableInterface))
        {
            return false;
        }

        var method = call.TargetMethod;
        var name = method.Name;

        if (SymbolEqualityComparer.Default.Equals(method.ContainingType, types.Enumerable))
        {
            return LinqFacts.CollectionLoaders.Contains(name);
        }

        if (SymbolEqualityComparer.Default.Equals(method.ContainingType, types.Queryable))
        {
            return LinqFacts.ExecutingQueryableOperators.Contains(name);
        }

        if (name.EndsWith("Async", System.StringComparison.Ordinal))
        {
            name = name.Substring(0, name.Length - "Async".Length);
            return LinqFacts.ExecutingQueryableOperators.Contains(name)
                || LinqFacts.CollectionLoaders.Contains(name)
                || LinqFacts.ProviderQueryMethods.Contains(name);
        }

        return LinqFacts.ProviderQueryMethods.Contains(name);
    }

    /// <summary>
    /// True when <paramref name="query"/> is in the body of a <c>foreach</c> loop and reads that loop's variable,
    /// or a variable declared in its body.
    /// </summary>
    private static bool RunsPerIteration(IOperation query)
    {
        var child = query;
        for (var parent = query.Parent; parent is not null; child = parent, parent = parent.Parent)
        {
            // Code in a lambda or local function may run later, or never: leave it alone.
            if (parent is IAnonymousFunctionOperation or ILocalFunctionOperation)
            {
                return false;
            }

            if (parent is IForEachLoopOperation loop && child == loop.Body && ReadsLoopState(query, loop))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ReadsLoopState(IOperation query, IForEachLoopOperation loop)
    {
        var bodySpan = loop.Body.Syntax.Span;
        var querySpan = query.Syntax.Span;

        foreach (var reference in query.DescendantsAndSelf().OfType<ILocalReferenceOperation>())
        {
            var local = reference.Local;

            if (loop.Locals.Contains(local, SymbolEqualityComparer.Default))
            {
                // foreach (var batch in ids.Chunk(100)) loads in batches on purpose.
                if (!local.Type.IsCollection())
                {
                    return true;
                }

                continue;
            }

            var declaredInLoopBody = local.DeclaringSyntaxReferences.Any(declaration =>
                declaration.SyntaxTree == loop.Syntax.SyntaxTree
                && bodySpan.Contains(declaration.Span)
                && !querySpan.Contains(declaration.Span));
            if (declaredInLoopBody)
            {
                return true;
            }
        }

        return false;
    }

    private sealed class LinqTypes(INamedTypeSymbol? enumerable, INamedTypeSymbol? queryable, INamedTypeSymbol? queryableInterface)
    {
        public INamedTypeSymbol? Enumerable { get; } = enumerable;

        public INamedTypeSymbol? Queryable { get; } = queryable;

        public INamedTypeSymbol? QueryableInterface { get; } = queryableInterface;
    }
}
