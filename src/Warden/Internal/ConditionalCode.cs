using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Warden.Internal;

/// <summary>
/// Decides whether code runs only under some condition, for rules about settings that are fine in development and
/// dangerous in production.
/// </summary>
/// <remarks>
/// Any condition counts, not only <c>IsDevelopment()</c>: a check of a configuration flag or a custom environment
/// name is just as deliberate, and reporting it would be a false positive.
/// </remarks>
internal static class ConditionalCode
{
    /// <summary>
    /// True when <paramref name="operation"/> runs only under a condition: inside an <c>if</c>, a <c>switch</c> or a
    /// <c>#if</c>, after an <c>if (...) return;</c> in the same or an outer block, or in a method whose name says it
    /// is for development, such as <c>Startup.ConfigureDevelopment</c>.
    /// </summary>
    public static bool RunsOnlyUnderACondition(IOperation operation, ISymbol containingSymbol)
    {
        if (IsDevelopmentOnlyName(containingSymbol.Name) || IsInsideIfDirective(operation.Syntax))
        {
            return true;
        }

        var child = operation;
        for (var parent = operation.Parent; parent is not null; child = parent, parent = parent.Parent)
        {
            switch (parent)
            {
                case IConditionalOperation conditional when child != conditional.Condition:
                case ISwitchCaseOperation:
                case ISwitchExpressionArmOperation:
                    return true;

                case IBlockOperation block when FollowsAnEarlyExit(block, child):
                    return true;
            }
        }

        return false;
    }

    /// <summary>Startup's <c>ConfigureDevelopment</c> and <c>ConfigureDevelopmentServices</c> run only in development.</summary>
    private static bool IsDevelopmentOnlyName(string name) =>
        name.IndexOf("Development", StringComparison.Ordinal) >= 0
        || name.IndexOf("Debug", StringComparison.Ordinal) >= 0;

    /// <summary>
    /// True when <paramref name="statement"/> comes after an <c>if</c> without an <c>else</c> that returns or throws,
    /// such as <c>if (!env.IsDevelopment()) return;</c>.
    /// </summary>
    private static bool FollowsAnEarlyExit(IBlockOperation block, IOperation statement)
    {
        foreach (var earlier in block.Operations)
        {
            if (earlier == statement)
            {
                return false;
            }

            if (earlier is IConditionalOperation { WhenFalse: null } conditional && AlwaysExits(conditional.WhenTrue))
            {
                return true;
            }
        }

        return false;
    }

    private static bool AlwaysExits(IOperation operation)
    {
        while (operation is IBlockOperation { Operations.Length: > 0 } block)
        {
            operation = block.Operations[block.Operations.Length - 1];
        }

        return operation is IReturnOperation or IThrowOperation
            || operation is IExpressionStatementOperation { Operation: IThrowOperation };
    }

    /// <summary>True when <paramref name="node"/> is between an <c>#if</c> and its <c>#endif</c>.</summary>
    private static bool IsInsideIfDirective(SyntaxNode node)
    {
        if (node.SyntaxTree.GetRoot() is not CSharpSyntaxNode root || !root.ContainsDirectives)
        {
            return false;
        }

        var depth = 0;
        for (DirectiveTriviaSyntax? directive = root.GetFirstDirective();
             directive is not null && directive.SpanStart < node.SpanStart;
             directive = directive.GetNextDirective())
        {
            if (directive.IsKind(SyntaxKind.IfDirectiveTrivia))
            {
                depth++;
            }
            else if (directive.IsKind(SyntaxKind.EndIfDirectiveTrivia))
            {
                depth--;
            }
        }

        return depth > 0;
    }
}
