using System;
using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5013: reports a connection string with a password written in the source code.
/// </summary>
/// <example>
/// <code>
/// options.UseSqlServer("Server=db;Database=Shop;User Id=app;Password=Sup3rS3cret!");   // reported
/// new SqlConnection($"Server={host};Database=Shop;Password=Sup3rS3cret!");             // reported
/// options.UseSqlServer(builder.Configuration.GetConnectionString("Shop"));             // not reported
/// </code>
/// </example>
/// <remarks>
/// Checked: arguments to a parameter named connectionString, and assignments to a ConnectionString property. A password
/// that comes from a variable (<c>Password={password}</c>), an empty password and placeholders such as
/// <c>Password=&lt;your-password&gt;</c> are not reported, and neither is code that runs only under a condition, such
/// as a local development default inside <c>if (env.IsDevelopment())</c>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ConnectionStringPasswordAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The marker that stands for a value not known at compile time.</summary>
    private const string Hole = "\u0001";

    private static readonly Regex PasswordPattern = new(
        @"(?:^|;)\s*(?:password|pwd)\s*=\s*(?<value>""[^""]*""|'[^']*'|[^;]*)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.ConnectionStringPassword);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeArgument, OperationKind.Argument);
        context.RegisterOperationAction(AnalyzeAssignment, OperationKind.SimpleAssignment);
    }

    private static void AnalyzeArgument(OperationAnalysisContext context)
    {
        var argument = (IArgumentOperation)context.Operation;
        if (argument.ArgumentKind != ArgumentKind.DefaultValue
            && argument.Parameter is { Type.SpecialType: SpecialType.System_String } parameter
            && string.Equals(parameter.Name, "connectionString", StringComparison.OrdinalIgnoreCase))
        {
            Analyze(context, argument.Value);
        }
    }

    private static void AnalyzeAssignment(OperationAnalysisContext context)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        if (assignment.Target is IPropertyReferenceOperation { Property: { Name: "ConnectionString", Type.SpecialType: SpecialType.System_String } })
        {
            Analyze(context, assignment.Value);
        }
    }

    private static void Analyze(OperationAnalysisContext context, IOperation value)
    {
        var text = Render(value.SkipImplicitConversions());
        if (text is null || !HasWrittenPassword(text) || ConditionalCode.RunsOnlyUnderACondition(value, context.ContainingSymbol))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(DiagnosticDescriptors.ConnectionStringPassword, value.Syntax.GetLocation()));
    }

    /// <summary>
    /// The text of a string known at compile time, with a marker for each part that is not: a constant gives its value,
    /// <c>$"Server={host};Password=x"</c> gives "Server=\u0001;Password=x". Null when nothing is known.
    /// </summary>
    private static string? Render(IOperation operation)
    {
        if (operation.ConstantValue is { HasValue: true, Value: string constant })
        {
            return constant;
        }

        switch (operation)
        {
            case IInterpolatedStringOperation interpolated:
                var builder = new StringBuilder();
                foreach (var part in interpolated.Parts)
                {
                    builder.Append(part is IInterpolatedStringTextOperation { Text.ConstantValue: { HasValue: true, Value: string literal } }
                        ? literal
                        : part is IInterpolationOperation { Expression.ConstantValue: { HasValue: true, Value: var value } }
                            ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)
                            : Hole);
                }

                return builder.ToString();

            case IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_String } binary:
                var left = Render(binary.LeftOperand.SkipImplicitConversions());
                var right = Render(binary.RightOperand.SkipImplicitConversions());
                return left is null && right is null ? null : (left ?? Hole) + (right ?? Hole);

            default:
                return null;
        }
    }

    /// <summary>A Password or Pwd key whose whole value is written in the code and is not a placeholder.</summary>
    private static bool HasWrittenPassword(string connectionString)
    {
        foreach (Match match in PasswordPattern.Matches(connectionString))
        {
            var value = match.Groups["value"].Value.Trim().Trim('"', '\'');
            if (value.Length > 0
                && value.IndexOf(Hole, StringComparison.Ordinal) < 0
                && !IsPlaceholder(value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><c>&lt;password&gt;</c>, <c>{0}</c>, <c>${DB_PASSWORD}</c>, <c>%DB_PASSWORD%</c>, <c>***</c> and similar.</summary>
    private static bool IsPlaceholder(string value) =>
        value[0] is '<' or '{' or '$' or '%' or '*' or '[';
}
