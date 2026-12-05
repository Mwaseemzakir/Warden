using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Warden.Internal;

/// <summary>Helpers for reading <see cref="IOperation"/> trees, shared by every rule.</summary>
internal static class OperationExtensions
{
    /// <summary>Skips conversions the compiler added, such as <c>IQueryable&lt;T&gt;</c> to <c>IEnumerable&lt;T&gt;</c>.</summary>
    public static IOperation SkipImplicitConversions(this IOperation operation)
    {
        while (operation is IConversionOperation { IsImplicit: true } conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }

    /// <summary>
    /// The object a method is called on: the instance, or the first argument of an extension method.
    /// </summary>
    public static IOperation? GetReceiver(this IInvocationOperation invocation)
    {
        var receiver = invocation.Instance
            ?? (invocation.TargetMethod.IsExtensionMethod && invocation.Arguments.Length > 0
                ? invocation.Arguments[0].Value
                : null);

        return receiver?.SkipImplicitConversions();
    }

    /// <summary>
    /// The location from the method name to the end of the call: <c>db.Orders.[|Where(IsOpen)|]</c>.
    /// </summary>
    public static Location GetMethodNameLocation(this IInvocationOperation invocation)
    {
        var syntax = invocation.Syntax;
        var start = syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax memberAccess }
            ? memberAccess.Name.SpanStart
            : syntax.SpanStart;

        return Location.Create(syntax.SyntaxTree, TextSpan.FromBounds(start, syntax.Span.End));
    }

    /// <summary>
    /// True when <paramref name="value"/> is a lambda or anonymous method whose only statement is <c>return true</c>,
    /// such as <c>_ =&gt; true</c> or <c>(a, b, c, d) =&gt; { return true; }</c>.
    /// </summary>
    public static bool IsLambdaThatAlwaysReturnsTrue(this IOperation value)
    {
        var operation = value.SkipImplicitConversions();
        if (operation is IDelegateCreationOperation delegateCreation)
        {
            operation = delegateCreation.Target;
        }

        return operation is IAnonymousFunctionOperation { Body.Operations: { Length: 1 } statements }
            && statements[0] is IReturnOperation { ReturnedValue: { } returned }
            && returned.SkipImplicitConversions().ConstantValue is { HasValue: true, Value: true };
    }

    /// <summary>The outermost operation that contains <paramref name="operation"/>: the whole method or initializer body.</summary>
    public static IOperation GetRoot(this IOperation operation)
    {
        while (operation.Parent is not null)
        {
            operation = operation.Parent;
        }

        return operation;
    }

    /// <summary>True when <paramref name="operation"/> or any operation inside it reads the given local variable.</summary>
    public static bool References(this IOperation operation, ILocalSymbol local)
    {
        return operation.DescendantsAndSelf()
            .OfType<ILocalReferenceOperation>()
            .Any(reference => SymbolEqualityComparer.Default.Equals(reference.Local, local));
    }
}
