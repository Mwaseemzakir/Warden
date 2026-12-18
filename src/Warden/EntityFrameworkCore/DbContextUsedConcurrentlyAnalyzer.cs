using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.EntityFrameworkCore;

/// <summary>
/// WRD2001: reports <c>Task.WhenAll</c> or <c>Task.WhenAny</c> over several async operations on the same
/// <c>DbContext</c>, which throws because a context runs one operation at a time.
/// </summary>
/// <example>
/// <code>
/// await Task.WhenAll(db.Orders.ToListAsync(), db.Customers.ToListAsync());     // reported
///
/// var orders = db.Orders.ToListAsync();
/// var customers = db.Customers.ToListAsync();
/// await Task.WhenAll(orders, customers);                                       // reported
///
/// await Task.WhenAll(ids.Select(id =&gt; db.Orders.FindAsync(id).AsTask()));      // reported
/// </code>
/// </example>
/// <remarks>
/// Not reported: operations on different contexts, such as one each from IDbContextFactory, including a context
/// created inside the lambda passed to Select.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DbContextUsedConcurrentlyAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.DbContextUsedConcurrently);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var facts = EntityFrameworkFacts.Create(compilationContext.Compilation);
            var taskType = compilationContext.Compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
            if (facts is null || taskType is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, facts, taskType),
                OperationKind.Invocation);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, EntityFrameworkFacts facts, INamedTypeSymbol taskType)
    {
        var call = (IInvocationOperation)context.Operation;
        if (call.TargetMethod.Name is not ("WhenAll" or "WhenAny")
            || !SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType, taskType))
        {
            return;
        }

        var contexts = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        foreach (var task in GetTasks(call))
        {
            var shared = GetSharedContext(task, facts);
            if (shared is null)
            {
                continue;
            }

            // The same context twice, or once in a Select that starts one operation per item.
            if (!contexts.Add(shared.Value.Context) || shared.Value.PerItem)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.DbContextUsedConcurrently,
                    call.GetMethodNameLocation(),
                    "Task." + call.TargetMethod.Name,
                    shared.Value.Context.Name));
                return;
            }
        }
    }

    /// <summary>The tasks passed in: <c>WhenAll(a, b)</c>, <c>WhenAll(new[] { a, b })</c>, or <c>WhenAll(items.Select(...))</c>.</summary>
    private static IEnumerable<IOperation> GetTasks(IInvocationOperation call)
    {
        foreach (var argument in call.Arguments)
        {
            var value = argument.Value.SkipImplicitConversions();
            if (value is IArrayCreationOperation { Initializer: { } initializer })
            {
                foreach (var element in initializer.ElementValues)
                {
                    yield return element;
                }
            }
            else if (value.Type is INamedTypeSymbol { Name: "ReadOnlySpan" or "Span" } span && span.IsInNamespace("System"))
            {
                // .NET 9 and later bind WhenAll(a, b) to WhenAll(params ReadOnlySpan<Task>): the argument is a collection
                // expression, an operation Roslyn 4.8 has no interface for, whose children are the elements.
                foreach (var element in value.ChildOperations)
                {
                    yield return element.SkipImplicitConversions();
                }
            }
            else
            {
                yield return value;
            }
        }
    }

    private static (ISymbol Context, bool PerItem)? GetSharedContext(IOperation task, EntityFrameworkFacts facts)
    {
        var operation = UnwrapTask(task.SkipImplicitConversions());
        if (operation is ILocalReferenceOperation local && local.GetLocalInitializer() is { } initializer)
        {
            operation = UnwrapTask(initializer.SkipImplicitConversions());
        }

        // items.Select(item => db.Orders.FindAsync(item)): one operation per item, all on the same context.
        if (operation is IInvocationOperation { TargetMethod.Name: "Select", Arguments.Length: 2 } select
            && select.Arguments[1].Value.GetLambda() is { } lambda)
        {
            foreach (var call in lambda.Body.DescendantsInSameBody().OfType<IInvocationOperation>())
            {
                if (IsAsyncOperation(call)
                    && facts.GetContextSymbol(call) is { } symbol
                    && !IsDeclaredInside(symbol, lambda))
                {
                    return (symbol, true);
                }
            }

            return null;
        }

        return operation is IInvocationOperation invocation
            && IsAsyncOperation(invocation)
            && facts.GetContextSymbol(invocation) is { } context
                ? (context, false)
                : null;
    }

    /// <summary>Skips <c>.AsTask()</c> and <c>.ConfigureAwait(...)</c> around an operation.</summary>
    private static IOperation UnwrapTask(IOperation operation)
    {
        while (operation is IInvocationOperation { TargetMethod.Name: "AsTask" or "ConfigureAwait" } wrapper
            && wrapper.GetReceiver() is { } inner)
        {
            operation = inner;
        }

        return operation;
    }

    private static bool IsAsyncOperation(IInvocationOperation call) =>
        call.TargetMethod.Name.EndsWith("Async", StringComparison.Ordinal);

    private static bool IsDeclaredInside(ISymbol symbol, IAnonymousFunctionOperation lambda) =>
        symbol is ILocalSymbol or IParameterSymbol
        && symbol.DeclaringSyntaxReferences.Any(reference =>
            reference.SyntaxTree == lambda.Syntax.SyntaxTree && lambda.Syntax.Span.Contains(reference.Span));
}
