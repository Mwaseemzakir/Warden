using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5012: reports an exception's message, stack trace or the exception itself put in an HTTP response.
/// </summary>
/// <example>
/// <code>
/// catch (Exception ex) { return BadRequest(ex.Message); }                       // reported
/// catch (DbUpdateException ex) { return Problem(detail: ex.Message); }          // reported
/// catch (Exception ex) { return StatusCode(500, ex.ToString()); }               // reported
/// catch (OrderNotFoundException ex) { return NotFound(ex.Message); }            // not reported: your own exception
/// </code>
/// </example>
/// <remarks>
/// A message is reported only for exceptions whose messages describe internals: Exception itself, and exceptions from
/// databases, Entity Framework Core, networking, files and security APIs. Exceptions you define are assumed to carry
/// messages written for clients. A stack trace, ToString() and the exception object itself are reported for every
/// exception type. Code that runs only in development is not reported.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ExceptionDetailsReturnedAnalyzer : DiagnosticAnalyzer
{
    /// <summary>Methods on controllers and page models that put their argument in the response.</summary>
    private static readonly ImmutableHashSet<string> ControllerResults = ImmutableHashSet.Create(
        "Ok", "BadRequest", "NotFound", "Conflict", "UnprocessableEntity", "Problem", "ValidationProblem", "StatusCode",
        "Content", "Json", "Accepted", "Created", "CreatedAtAction", "CreatedAtRoute", "Unauthorized");

    /// <summary>Namespaces whose exception messages describe the system: SQL, hosts, paths.</summary>
    private static readonly ImmutableArray<string> RevealingNamespaces = ImmutableArray.Create(
        "System.Data", "Microsoft.Data", "Microsoft.EntityFrameworkCore", "System.Net", "System.IO", "System.Security",
        "Npgsql", "MySql", "MySqlConnector", "Oracle", "MongoDB", "StackExchange.Redis", "Azure", "Amazon");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.ExceptionDetailsReturned);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var exceptionType = compilationContext.Compilation.GetTypeByMetadataName("System.Exception");
            if (exceptionType is null
                || (compilationContext.Compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Http.HttpContext") is null
                    && compilationContext.Compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.ControllerBase") is null))
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeDetail(operationContext, exceptionType),
                OperationKind.PropertyReference,
                OperationKind.Invocation,
                OperationKind.Argument);
        });
    }

    private static void AnalyzeDetail(OperationAnalysisContext context, INamedTypeSymbol exceptionType)
    {
        if (!IsExceptionDetail(context.Operation, exceptionType)
            || !IsInResponse(context.Operation)
            || ConditionalCode.RunsOnlyInDevelopment(context.Operation, context.ContainingSymbol))
        {
            return;
        }

        var syntax = context.Operation is IArgumentOperation argument ? argument.Value.Syntax : context.Operation.Syntax;
        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.ExceptionDetailsReturned,
            syntax.GetLocation(),
            syntax.ToString()));
    }

    /// <summary>
    /// <c>ex.Message</c> on an exception that reveals internals, <c>ex.StackTrace</c> or <c>ex.ToString()</c> on any
    /// exception, or an exception passed whole as an argument, which serializes its stack trace.
    /// </summary>
    private static bool IsExceptionDetail(IOperation operation, INamedTypeSymbol exceptionType)
    {
        switch (operation)
        {
            case IPropertyReferenceOperation { Property.Name: "StackTrace", Instance: { } instance }:
                return instance.Type.IsOrInheritsFrom(exceptionType);

            case IPropertyReferenceOperation { Property.Name: "Message", Instance: { } instance }:
                return instance.Type.IsOrInheritsFrom(exceptionType) && RevealsInternals(instance.Type!, exceptionType);

            case IInvocationOperation { TargetMethod.Name: "ToString", Arguments.Length: 0, Instance: { } instance }:
                return instance.Type.IsOrInheritsFrom(exceptionType);

            case IArgumentOperation argument:
                return argument.Value.SkipImplicitConversions().Type.IsOrInheritsFrom(exceptionType)
                    && argument.Parent is IInvocationOperation or IObjectCreationOperation
                    && IsResponseApi(argument.Parent);

            default:
                return false;
        }
    }

    private static bool RevealsInternals(ITypeSymbol type, INamedTypeSymbol exceptionType)
    {
        if (SymbolEqualityComparer.Default.Equals(type, exceptionType)
            || type.ToDisplayString() is "System.SystemException" or "System.AggregateException")
        {
            return true;
        }

        var name = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        return RevealingNamespaces.Any(prefix => name == prefix || name.StartsWith(prefix + ".", StringComparison.Ordinal));
    }

    /// <summary>
    /// True when the value ends up in a response: an argument of a result method such as BadRequest or Results.Problem,
    /// maybe inside an anonymous object or an interpolated string, or a ProblemDetails Detail or Title.
    /// </summary>
    private static bool IsInResponse(IOperation operation)
    {
        if (operation is IArgumentOperation)
        {
            return true;   // IsExceptionDetail already checked the call.
        }

        for (var parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            switch (parent)
            {
                case IArgumentOperation { Parent: { } call } when IsResponseApi(call):
                    return true;

                case ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: var property } }
                    when property.Name is "Detail" or "Title" && property.ContainingType.Name is "ProblemDetails" or "ValidationProblemDetails":
                    return true;

                case IAnonymousFunctionOperation or ILocalFunctionOperation or IBlockOperation or IVariableDeclaratorOperation:
                    return false;
            }
        }

        return false;
    }

    private static bool IsResponseApi(IOperation call)
    {
        switch (call)
        {
            case IInvocationOperation invocation:
                var method = invocation.TargetMethod;
                var type = method.ContainingType;
                if (AspNetCoreFacts.IsControllerOrPageModel(type))
                {
                    return ControllerResults.Contains(method.Name);
                }

                return type.IsInNamespace("Microsoft.AspNetCore.Http")
                    && (type.Name is "Results" or "TypedResults"
                        || method.Name is "WriteAsync" or "WriteAsJsonAsync");

            case IObjectCreationOperation creation:
                return creation.Type is { } created
                    && created.IsInNamespace("Microsoft.AspNetCore.Mvc")
                    && created.Name.EndsWith("Result", StringComparison.Ordinal);

            default:
                return false;
        }
    }
}
