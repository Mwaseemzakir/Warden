using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using Warden.Internal;

namespace Warden.EntityFrameworkCore;

/// <summary>
/// WRD1007: reports entities loaded from the database only to be deleted, or only to have properties set and be
/// saved, where <c>ExecuteDelete</c> or <c>ExecuteUpdate</c> does the same in one SQL statement.
/// </summary>
/// <example>
/// <code>
/// db.Orders.RemoveRange(db.Orders.Where(o =&gt; o.IsCancelled));     // reported: use ExecuteDelete
///
/// foreach (var order in db.Orders.Where(o =&gt; o.IsOpen))           // reported: use ExecuteUpdate
/// {
///     order.IsOpen = false;
/// }
/// db.SaveChanges();
/// </code>
/// </example>
/// <remarks>
/// Reported only when the project can use ExecuteUpdate and ExecuteDelete (Entity Framework Core 7 and later). A loop is
/// reported only when its body does nothing but set the loop variable's own properties to values that need no method call,
/// and SaveChanges follows it in the same block. A loaded list that is used anywhere else is not reported.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LoadedToUpdateOrDeleteAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.LoadedToUpdateOrDelete);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var facts = EntityFrameworkFacts.Create(compilationContext.Compilation);
            if (facts is null || !EntityFrameworkFacts.HasBulkOperations(compilationContext.Compilation))
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeRemoveRange(operationContext, facts),
                OperationKind.Invocation);

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeLoop(operationContext, facts),
                OperationKind.Loop);
        });
    }

    /// <summary><c>db.Orders.RemoveRange(db.Orders.Where(...))</c> and <c>db.RemoveRange(query.ToList())</c>.</summary>
    private static void AnalyzeRemoveRange(OperationAnalysisContext context, EntityFrameworkFacts facts)
    {
        var call = (IInvocationOperation)context.Operation;
        if (call.TargetMethod.Name != "RemoveRange"
            || !(facts.IsDbContext(call.TargetMethod.ContainingType) || facts.IsDbSet(call.TargetMethod.ContainingType))
            || call.Arguments.Length == 0)
        {
            return;
        }

        var entities = call.Arguments[call.Arguments.Length - 1].Value.SkipImplicitConversions();
        if (entities is IArrayCreationOperation or IParameterReferenceOperation || !LoadsFromQuery(entities, facts, followLocal: true))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.LoadedToUpdateOrDelete,
            call.GetMethodNameLocation(),
            "'RemoveRange'",
            "delete",
            "ExecuteDelete"));
    }

    private static void AnalyzeLoop(OperationAnalysisContext context, EntityFrameworkFacts facts)
    {
        if (context.Operation is not IForEachLoopOperation loop
            || loop.Locals.Length != 1
            || loop.Syntax is not ForEachStatementSyntax syntax
            || !LoadsFromQuery(loop.Collection.SkipImplicitConversions(), facts, followLocal: true)
            || !OnlySetsPropertiesOf(loop.Body, loop.Locals[0])
            || !IsSavedAfter(loop, facts))
        {
            return;
        }

        var header = Location.Create(syntax.SyntaxTree, TextSpan.FromBounds(syntax.ForEachKeyword.SpanStart, syntax.CloseParenToken.Span.End));
        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.LoadedToUpdateOrDelete,
            header,
            "This loop",
            "change",
            "ExecuteUpdate"));
    }

    /// <summary>
    /// A query from a <c>DbSet</c>, the list loaded from one (<c>ToList</c>, <c>await ToListAsync</c>), or a local variable
    /// holding either that is used nowhere else.
    /// </summary>
    private static bool LoadsFromQuery(IOperation operation, EntityFrameworkFacts facts, bool followLocal)
    {
        switch (operation)
        {
            case ILocalReferenceOperation local when followLocal:
                return local.GetLocalInitializer() is { } initializer
                    && IsUsedOnlyOnce(local)
                    && LoadsFromQuery(initializer.SkipImplicitConversions(), facts, followLocal: false);

            case IAwaitOperation awaited:
                return LoadsFromQuery(awaited.Operation.SkipImplicitConversions(), facts, followLocal: false);

            case IInvocationOperation { TargetMethod.Name: "ToList" or "ToArray" or "ToListAsync" or "ToArrayAsync" or "AsEnumerable" } load:
                return facts.IsQueryFromDbSet(load.GetReceiver(), followLocal: false);

            default:
                return operation.Type is not null
                    && operation.Type.AllInterfaces.Any(i => i.Name == "IQueryable")
                    && facts.IsQueryFromDbSet(operation, followLocal: false);
        }
    }

    /// <summary>True when the local is read only by <paramref name="reference"/>: the loaded list is not used for anything else.</summary>
    private static bool IsUsedOnlyOnce(ILocalReferenceOperation reference)
    {
        var body = reference.GetRoot();
        return body.Descendants()
            .OfType<ILocalReferenceOperation>()
            .Count(other => SymbolEqualityComparer.Default.Equals(other.Local, reference.Local)) == 1;
    }

    /// <summary>
    /// True when every statement in the loop sets a property of the loop variable, such as <c>order.IsOpen = false</c>
    /// or <c>order.Total *= 1.1m</c>, to a value with no method call in it.
    /// </summary>
    private static bool OnlySetsPropertiesOf(IOperation body, ILocalSymbol item)
    {
        var statements = body is IBlockOperation block ? block.Operations : ImmutableArray.Create(body);
        if (statements.IsEmpty)
        {
            return false;
        }

        foreach (var statement in statements)
        {
            if (statement is not IExpressionStatementOperation { Operation: var expression })
            {
                return false;
            }

            var (target, value) = expression switch
            {
                ISimpleAssignmentOperation simple => (simple.Target, simple.Value),
                ICompoundAssignmentOperation compound => (compound.Target, compound.Value),
                IIncrementOrDecrementOperation increment => (increment.Target, null),
                _ => (null, null),
            };

            if (target is not IPropertyReferenceOperation { Instance: ILocalReferenceOperation instance, Property: var property }
                || !SymbolEqualityComparer.Default.Equals(instance.Local, item)
                || !IsColumnType(property.Type)
                || (value is not null && value.DescendantsAndSelf().Any(op => op is IInvocationOperation or IObjectCreationOperation or IAnonymousFunctionOperation or IAwaitOperation)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A scalar a column can hold: not a navigation to another entity or a collection.</summary>
    private static bool IsColumnType(ITypeSymbol type) =>
        type.IsValueType
        || type.SpecialType == SpecialType.System_String
        || type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte };

    private static bool IsSavedAfter(IForEachLoopOperation loop, EntityFrameworkFacts facts)
    {
        if (loop.Parent is not IBlockOperation block)
        {
            return false;
        }

        var index = block.Operations.IndexOf(loop);
        return block.Operations
            .Skip(index + 1)
            .SelectMany(statement => statement.DescendantsAndSelf())
            .OfType<IInvocationOperation>()
            .Any(facts.IsSaveChanges);
    }
}
