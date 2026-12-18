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
    /// <summary>The lambda or anonymous method in <paramref name="value"/>, through any conversion or delegate creation.</summary>
    public static IAnonymousFunctionOperation? GetLambda(this IOperation value)
    {
        var operation = value.SkipImplicitConversions();
        if (operation is IDelegateCreationOperation delegateCreation)
        {
            operation = delegateCreation.Target;
        }

        return operation as IAnonymousFunctionOperation;
    }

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

    /// <summary>
    /// The value a local variable was declared with, when the declaration is in the same file:
    /// <c>var sql = $"..."; connection.Query(sql);</c> gives the interpolated string.
    /// </summary>
    public static IOperation? GetLocalInitializer(this ILocalReferenceOperation localReference)
    {
        var declarator = localReference.Local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as VariableDeclaratorSyntax;
        if (declarator?.Initializer is not { } initializer
            || localReference.SemanticModel is not { } model
            || initializer.SyntaxTree != model.SyntaxTree)
        {
            return null;
        }

        return model.GetOperation(initializer.Value);
    }

    /// <summary>
    /// The call made on the result of <paramref name="call"/>, as the next link of a chain:
    /// for <c>q.Include(a).Include(b)</c>, the call that consumes <c>Include(a)</c> is <c>Include(b)</c>.
    /// </summary>
    public static IInvocationOperation? GetConsumingCall(this IOperation call)
    {
        var current = call;
        var parent = call.Parent;
        while (parent is IConversionOperation { IsImplicit: true })
        {
            current = parent;
            parent = parent.Parent;
        }

        if (parent is IArgumentOperation argument
            && argument.Parent is IInvocationOperation { TargetMethod.IsExtensionMethod: true } extension
            && extension.Arguments.Length > 0
            && extension.Arguments[0] == argument)
        {
            return extension;
        }

        return parent is IInvocationOperation instanceCall && instanceCall.Instance == current ? instanceCall : null;
    }

    /// <summary>
    /// The body <paramref name="operation"/> runs in: the nearest lambda, anonymous method or local function around it,
    /// or else the whole method.
    /// </summary>
    public static IOperation GetExecutableBody(this IOperation operation)
    {
        var current = operation;
        while (current.Parent is not null)
        {
            if (current.Parent is IAnonymousFunctionOperation or ILocalFunctionOperation)
            {
                return current.Parent;
            }

            current = current.Parent;
        }

        return current;
    }

    /// <summary>
    /// Every operation in <paramref name="body"/> that runs in that body itself, skipping lambdas, anonymous methods
    /// and local functions inside it.
    /// </summary>
    public static System.Collections.Generic.IEnumerable<IOperation> DescendantsInSameBody(this IOperation body)
    {
        var stack = new System.Collections.Generic.Stack<IOperation>();
        foreach (var child in body.ChildOperations)
        {
            stack.Push(child);
        }

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            yield return current;
            if (current is IAnonymousFunctionOperation or ILocalFunctionOperation)
            {
                continue;
            }

            foreach (var child in current.ChildOperations)
            {
                stack.Push(child);
            }
        }
    }

    /// <summary>The symbol a simple reference names: a local, parameter, field or property.</summary>
    public static ISymbol? GetReferencedSymbol(this IOperation operation) =>
        operation.SkipImplicitConversions() switch
        {
            ILocalReferenceOperation local => local.Local,
            IParameterReferenceOperation parameter => parameter.Parameter,
            IFieldReferenceOperation field => field.Field,
            IPropertyReferenceOperation { Arguments.Length: 0 } property => property.Property,
            _ => null,
        };

    /// <summary>True when <paramref name="operation"/> or any operation inside it reads the given local variable.</summary>
    public static bool References(this IOperation operation, ILocalSymbol local)
    {
        return operation.DescendantsAndSelf()
            .OfType<ILocalReferenceOperation>()
            .Any(reference => SymbolEqualityComparer.Default.Equals(reference.Local, local));
    }
}
