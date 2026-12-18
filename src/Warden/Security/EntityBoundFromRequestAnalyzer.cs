using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5009: reports an object bound from the request that is passed straight to Entity Framework Core's Add, Update or
/// Attach, so a client can set any property of the entity (overposting, or mass assignment).
/// </summary>
/// <example>
/// <code>
/// [HttpPut("{id}")]
/// public async Task&lt;IActionResult&gt; Update(int id, Order order)
/// {
///     db.Orders.Update(order);                        // reported
///     await db.SaveChangesAsync();
///     return NoContent();
/// }
/// </code>
/// </example>
/// <remarks>
/// The object must be a parameter of a controller action, a Razor Pages handler or a minimal API handler, or a
/// [BindProperty] property, not one marked [FromServices]. Being passed to Add, Update or Attach is what shows it is an
/// entity. <c>db.Entry(order).State = EntityState.Modified</c> is reported too.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EntityBoundFromRequestAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> SaveMethods = ImmutableHashSet.Create(
        "Add", "AddAsync", "AddRange", "AddRangeAsync", "Update", "UpdateRange", "Attach", "AttachRange");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.EntityBoundFromRequest);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var facts = EntityFrameworkFacts.Create(compilationContext.Compilation);
            if (facts is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, facts),
                OperationKind.Invocation);

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeStateAssignment(operationContext, facts),
                OperationKind.SimpleAssignment);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, EntityFrameworkFacts facts)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod;
        if (!SaveMethods.Contains(method.Name)
            || !(facts.IsDbContext(method.ContainingType) || facts.IsDbSet(method.ContainingType)))
        {
            return;
        }

        foreach (var argument in call.Arguments)
        {
            if (argument.Parameter?.Type.Name != "CancellationToken"
                && IsBoundEntity(argument.Value, out var name))
            {
                Report(context, argument.Value, name, method.Name);
            }
        }
    }

    /// <summary><c>db.Entry(order).State = EntityState.Modified</c> or <c>EntityState.Added</c>.</summary>
    private static void AnalyzeStateAssignment(OperationAnalysisContext context, EntityFrameworkFacts facts)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        if (assignment.Target is not IPropertyReferenceOperation
            {
                Property.Name: "State",
                Instance: IInvocationOperation { TargetMethod.Name: "Entry", Arguments.Length: 1 } entry,
            }
            || !facts.IsDbContext(entry.TargetMethod.ContainingType)
            || assignment.Value.SkipImplicitConversions() is not IFieldReferenceOperation { Field.Name: "Modified" or "Added" }
            || !IsBoundEntity(entry.Arguments[0].Value, out var name))
        {
            return;
        }

        Report(context, entry.Arguments[0].Value, name, "Entry(...).State");
    }

    private static bool IsBoundEntity(IOperation value, out string name)
    {
        var operation = value.SkipImplicitConversions();
        name = operation.Syntax.ToString();
        return operation switch
        {
            IParameterReferenceOperation reference =>
                reference.Parameter.Type is { TypeKind: TypeKind.Class, SpecialType: SpecialType.None }
                && AspNetCoreFacts.IsBoundFromRequest(reference.Parameter, reference),
            IPropertyReferenceOperation { Instance: null or IInstanceReferenceOperation } property =>
                property.Property.Type is { TypeKind: TypeKind.Class, SpecialType: SpecialType.None }
                && AspNetCoreFacts.IsBoundFromRequest(property.Property),
            _ => false,
        };
    }

    private static void Report(OperationAnalysisContext context, IOperation value, string name, string method) =>
        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.EntityBoundFromRequest,
            value.Syntax.GetLocation(),
            name,
            method));
}
