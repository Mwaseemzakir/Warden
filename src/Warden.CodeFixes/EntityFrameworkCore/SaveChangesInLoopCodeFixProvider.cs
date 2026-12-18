using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Warden.Internal;

namespace Warden.EntityFrameworkCore;

/// <summary>
/// Fixes WRD1004 by moving the <c>SaveChanges</c> statement from the loop's body to just after the loop, so all the
/// changes are sent together in one transaction.
/// </summary>
/// <remarks>
/// Offered only when the call is a statement of its own directly in the loop's body, the loop has no <c>return</c>
/// (which would skip the save after the move), and the moved statement still compiles: it cannot use a variable
/// declared in the loop.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SaveChangesInLoopCodeFixProvider))]
[Shared]
public sealed class SaveChangesInLoopCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(DiagnosticIds.SaveChangesInLoop);

    public override FixAllProvider? GetFixAllProvider() => null;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics)
        {
            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not InvocationExpressionSyntax call
                || GetStatement(call) is not { Parent: BlockSyntax { Parent: CommonForEachStatementSyntax loop } body } statement
                || loop.Parent is not BlockSyntax
                || ContainsReturn(body))
            {
                continue;
            }

            var fixedDocument = await MoveAfterLoopAsync(context.Document, root, statement, body, loop, context.CancellationToken).ConfigureAwait(false);
            if (fixedDocument is null)
            {
                continue;
            }

            var name = call.Expression is MemberAccessExpressionSyntax access ? access.Name.Identifier.ValueText : "SaveChanges";
            context.RegisterCodeFix(
                CodeAction.Create(
                    $"Call '{name}' once after the loop",
                    _ => Task.FromResult(fixedDocument),
                    equivalenceKey: DiagnosticIds.SaveChangesInLoop),
                diagnostic);
        }
    }

    /// <summary>The statement <c>db.SaveChanges();</c> or <c>await db.SaveChangesAsync(...);</c> that is only this call.</summary>
    private static ExpressionStatementSyntax? GetStatement(InvocationExpressionSyntax call)
    {
        SyntaxNode current = call;
        while (current.Parent is AwaitExpressionSyntax or ParenthesizedExpressionSyntax
            || (current.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } && current.Parent.Parent is InvocationExpressionSyntax))
        {
            current = current.Parent is MemberAccessExpressionSyntax ? current.Parent.Parent! : current.Parent;
        }

        return current.Parent as ExpressionStatementSyntax;
    }

    private static bool ContainsReturn(BlockSyntax body) =>
        body.DescendantNodes(node => node is not (LambdaExpressionSyntax or AnonymousMethodExpressionSyntax or LocalFunctionStatementSyntax))
            .Any(node => node is ReturnStatementSyntax or YieldStatementSyntax);

    private static async Task<Document?> MoveAfterLoopAsync(
        Document document,
        SyntaxNode root,
        ExpressionStatementSyntax statement,
        BlockSyntax body,
        CommonForEachStatementSyntax loop,
        CancellationToken cancellationToken)
    {
        var endOfLine = FixHelpers.EndOfLine(root);

        var indentation = loop.GetLeadingTrivia().LastOrDefault(t => t.IsKind(SyntaxKind.WhitespaceTrivia));
        var leading = SyntaxFactory.TriviaList(endOfLine);
        if (indentation != default)
        {
            leading = leading.Add(indentation);
        }

        var moved = statement.WithLeadingTrivia(leading).WithTrailingTrivia(endOfLine);
        var loopWithout = loop.ReplaceNode(body, body.WithStatements(body.Statements.Remove(statement)));
        var newRoot = root.ReplaceNode(loop, new SyntaxNode[] { loopWithout, moved });

        return await FixHelpers.KeepIfItCompilesAsync(document, document.WithSyntaxRoot(newRoot), cancellationToken).ConfigureAwait(false);
    }
}
