using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.EntityFrameworkCore;

/// <summary>
/// WRD1004: reports Entity Framework Core <c>SaveChanges</c> or <c>SaveChangesAsync</c> called on every iteration of a
/// <c>foreach</c> loop, which makes one database round trip and one transaction per item.
/// </summary>
/// <example>
/// <code>
/// foreach (var order in orders)
/// {
///     order.IsOpen = false;
///     db.SaveChanges();   // reported
/// }
/// </code>
/// </example>
/// <remarks>
/// To keep false positives low, these are not reported: a call inside an <c>if</c> or <c>switch</c> in the loop
/// (saving every N items), a call inside a <c>try</c> in the loop (each item saved on its own on purpose), a loop over
/// batches (the loop variable is a collection, such as from Chunk), <c>while</c>, <c>do</c> and <c>for</c> loops
/// (often a worker that polls for work), and a call inside a lambda or local function.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SaveChangesInLoopAnalyzer : DiagnosticAnalyzer
{
    private const string DbContextTypeName = "Microsoft.EntityFrameworkCore.DbContext";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.SaveChangesInLoop);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var dbContextType = compilationContext.Compilation.GetTypeByMetadataName(DbContextTypeName);
            if (dbContextType is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, dbContextType),
                OperationKind.Invocation);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, INamedTypeSymbol dbContextType)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod;
        if (method.Name is not ("SaveChanges" or "SaveChangesAsync")
            || !method.ContainingType.IsOrInheritsFrom(dbContextType)
            || !RunsOnEveryIteration(call))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.SaveChangesInLoop,
            call.GetMethodNameLocation(),
            method.Name));
    }

    private static bool RunsOnEveryIteration(IOperation call)
    {
        var child = call;
        for (var parent = call.Parent; parent is not null; child = parent, parent = parent.Parent)
        {
            switch (parent)
            {
                // Code in a lambda or local function may run later, or never.
                case IAnonymousFunctionOperation or ILocalFunctionOperation:
                    return false;

                // if (++count % 100 == 0) db.SaveChanges(); saves in batches on purpose.
                case IConditionalOperation or ISwitchCaseOperation or ISwitchExpressionArmOperation:
                    return false;

                // A try in the loop saves each item on its own, so one failure does not undo the others.
                case ITryOperation:
                    return false;

                case IForEachLoopOperation loop when child == loop.Body:
                    // foreach (var batch in orders.Chunk(500)) saves in batches on purpose.
                    return !loop.Locals.Any(local => local.Type.IsCollection());

                // while, do and for loops are often workers that poll for work and save what they find.
                case ILoopOperation:
                    return false;
            }
        }

        return false;
    }
}
