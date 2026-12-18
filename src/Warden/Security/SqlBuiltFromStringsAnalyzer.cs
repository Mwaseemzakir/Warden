using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5001: reports SQL passed to Dapper or ADO.NET that is built by concatenating or interpolating values.
/// </summary>
/// <example>
/// <code>
/// connection.Query&lt;User&gt;($"SELECT * FROM Users WHERE Name = '{name}'");     // reported
/// command.CommandText = "DELETE FROM Users WHERE Name = '" + name + "'";       // reported
/// connection.Query&lt;User&gt;("SELECT * FROM Users WHERE Name = @name", new { name });   // fine
/// </code>
/// </example>
/// <remarks>
/// Entity Framework Core's raw SQL methods (FromSqlRaw, ExecuteSqlRaw) are not covered here:
/// EF Core ships its own analyzer for them.
/// Values that cannot carry SQL (numbers, dates, GUIDs, enums, constants) are not reported.
/// Methods named in the <c>warden.sql_methods</c> option, such as your own SQL helpers, are checked too.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SqlBuiltFromStringsAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.SqlBuiltFromStrings);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var commandInterface = compilationContext.Compilation.GetTypeByMetadataName("System.Data.IDbCommand");

            compilationContext.RegisterOperationAction(
                operationContext =>
                {
                    var call = (IInvocationOperation)operationContext.Operation;
                    var sqlMethods = MethodPatterns.Read(operationContext.Options, call.Syntax.SyntaxTree, MethodPatterns.SqlMethodsKey);
                    AnalyzeArguments(operationContext, call.TargetMethod, call.Arguments, call.TargetMethod.Name, commandInterface, sqlMethods);
                },
                OperationKind.Invocation);

            compilationContext.RegisterOperationAction(
                operationContext =>
                {
                    var creation = (IObjectCreationOperation)operationContext.Operation;
                    if (creation.Constructor is { } constructor)
                    {
                        AnalyzeArguments(operationContext, constructor, creation.Arguments, constructor.ContainingType.Name, commandInterface, sqlMethods: null);
                    }
                },
                OperationKind.ObjectCreation);

            if (commandInterface is not null)
            {
                compilationContext.RegisterOperationAction(
                    operationContext => AnalyzeCommandText(operationContext, commandInterface),
                    OperationKind.SimpleAssignment);
            }
        });
    }

    private static void AnalyzeArguments(
        OperationAnalysisContext context,
        IMethodSymbol method,
        ImmutableArray<IArgumentOperation> arguments,
        string apiName,
        INamedTypeSymbol? commandInterface,
        MethodPatterns? sqlMethods)
    {
        foreach (var argument in arguments)
        {
            if (argument.Parameter is { } parameter
                && parameter.Type.SpecialType == SpecialType.System_String
                && (TakesSql(method, parameter, commandInterface) || IsConfiguredSqlParameter(method, parameter, sqlMethods))
                && InsertsValues(argument.Value))
            {
                Report(context, argument.Value, apiName);
            }
        }
    }

    /// <summary>Matches <c>command.CommandText = ...</c> on any ADO.NET command.</summary>
    private static void AnalyzeCommandText(OperationAnalysisContext context, INamedTypeSymbol commandInterface)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        if (assignment.Target is IPropertyReferenceOperation { Property.Name: "CommandText" } property
            && property.Property.ContainingType.IsOrImplements(commandInterface)
            && InsertsValues(assignment.Value))
        {
            Report(context, assignment.Value, "CommandText");
        }
    }

    private static bool TakesSql(IMethodSymbol method, IParameterSymbol parameter, INamedTypeSymbol? commandInterface)
    {
        // Dapper: connection.Query(sql, ...), Execute(sql, ...), new CommandDefinition(commandText, ...)
        if (method.IsInNamespace("Dapper"))
        {
            return parameter.Name is "sql" or "commandText";
        }

        // ADO.NET: new SqlCommand(cmdText, ...), new NpgsqlCommand(cmdText, ...) and so on.
        return method.MethodKind == MethodKind.Constructor
            && method.ContainingType.IsOrImplements(commandInterface)
            && parameter.Name is "cmdText" or "commandText";
    }

    /// <summary>
    /// A method named in the <c>warden.sql_methods</c> option: its parameter named sql, query, commandText or cmdText,
    /// or else its first string parameter, takes SQL.
    /// </summary>
    private static bool IsConfiguredSqlParameter(IMethodSymbol method, IParameterSymbol parameter, MethodPatterns? sqlMethods)
    {
        if (sqlMethods is null || sqlMethods.IsEmpty || !sqlMethods.Matches(method))
        {
            return false;
        }

        var parameters = (method.ReducedFrom ?? method).Parameters;
        var named = parameters.FirstOrDefault(p => p.Type.SpecialType == SpecialType.System_String
            && p.Name is "sql" or "query" or "commandText" or "cmdText");
        var sqlParameter = named ?? parameters.FirstOrDefault(p => p.Type.SpecialType == SpecialType.System_String
            && !(method.IsExtensionMethod && p.Ordinal == 0));
        return sqlParameter is not null && sqlParameter.Ordinal == parameter.Ordinal;
    }

    private static void Report(OperationAnalysisContext context, IOperation value, string apiName)
    {
        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.SqlBuiltFromStrings,
            value.Syntax.GetLocation(),
            apiName));
    }

    /// <summary>
    /// True when <paramref name="value"/> builds a string from a value that could carry SQL. Follows one local
    /// variable to its initializer: <c>var sql = $"..."; connection.Query(sql);</c>
    /// </summary>
    private static bool InsertsValues(IOperation value)
    {
        var operation = value.SkipImplicitConversions();
        if (operation.ConstantValue.HasValue)
        {
            return false;
        }

        if (operation is ILocalReferenceOperation localReference)
        {
            var initializer = localReference.GetLocalInitializer();
            return initializer is not null && BuildsFromUnsafeValues(initializer.SkipImplicitConversions());
        }

        return BuildsFromUnsafeValues(operation);
    }

    private static bool BuildsFromUnsafeValues(IOperation operation)
    {
        return GetInsertedValues(operation).Any(IsUnsafeValue);
    }

    /// <summary>The values inserted by an interpolated string, a <c>+</c> chain, or string.Format and string.Concat.</summary>
    private static IEnumerable<IOperation> GetInsertedValues(IOperation operation)
    {
        switch (operation)
        {
            case IInterpolatedStringOperation interpolated:
                return interpolated.Parts.OfType<IInterpolationOperation>().Select(part => part.Expression);

            case IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_String } binary:
                return new[] { binary.LeftOperand, binary.RightOperand };

            case IInvocationOperation
            {
                TargetMethod: { ContainingType.SpecialType: SpecialType.System_String, Name: "Format" or "Concat" },
            } invocation:
                return invocation.Arguments
                    .Where(argument => argument.Parameter?.Type is { SpecialType: SpecialType.System_Object or SpecialType.System_String } or IArrayTypeSymbol)
                    .SelectMany(argument => argument.Value is IArrayCreationOperation { Initializer: { } elements }
                        ? elements.ElementValues.AsEnumerable()
                        : new[] { argument.Value });

            default:
                return Enumerable.Empty<IOperation>();
        }
    }

    private static bool IsUnsafeValue(IOperation value)
    {
        var operation = value.SkipImplicitConversions();
        if (operation.ConstantValue.HasValue)
        {
            return false;
        }

        // "a" + b + "c" nests: look inside.
        if (operation is IBinaryOperation or IInterpolatedStringOperation)
        {
            return BuildsFromUnsafeValues(operation);
        }

        return !operation.Type.IsSafeToFormatIntoSql();
    }
}
