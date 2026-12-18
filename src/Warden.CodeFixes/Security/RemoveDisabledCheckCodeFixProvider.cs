using System.Collections.Immutable;
using System.Composition;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// Fixes WRD5003 and WRD5004 by removing the assignment that turns a check off, so the safe default applies:
/// <c>ValidateLifetime = false</c> or a certificate callback that accepts everything.
/// </summary>
/// <remarks>
/// Offered for an assignment in an object initializer or a statement of its own. After the fix, tokens or
/// certificates that were accepted before are rejected, which is the point; the rule's documentation explains what
/// to configure instead when that breaks a real scenario.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RemoveDisabledCheckCodeFixProvider))]
[Shared]
public sealed class RemoveDisabledCheckCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(DiagnosticIds.TokenValidationDisabled, DiagnosticIds.CertificateValidationDisabled);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics)
        {
            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not AssignmentExpressionSyntax assignment)
            {
                continue;
            }

            SyntaxNode? newRoot = assignment.Parent switch
            {
                InitializerExpressionSyntax initializer =>
                    root.ReplaceNode(initializer, initializer.WithExpressions(initializer.Expressions.Remove(assignment))),
                ExpressionStatementSyntax { Parent: BlockSyntax } statement =>
                    root.RemoveNode(statement, SyntaxRemoveOptions.KeepNoTrivia),
                _ => null,
            };

            if (newRoot is null)
            {
                continue;
            }

            var fixedDocument = await FixHelpers.KeepIfItCompilesAsync(context.Document, context.Document.WithSyntaxRoot(newRoot), context.CancellationToken)
                .ConfigureAwait(false);
            if (fixedDocument is null)
            {
                continue;
            }

            var title = diagnostic.Id == DiagnosticIds.TokenValidationDisabled
                ? $"Remove '{assignment}' so the check runs"
                : "Remove the callback so certificates are validated";
            context.RegisterCodeFix(
                CodeAction.Create(title, _ => Task.FromResult(fixedDocument), equivalenceKey: diagnostic.Id),
                diagnostic);
        }
    }
}
