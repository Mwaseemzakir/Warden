using System.Collections.Immutable;
using System.Composition;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// Fixes WRD5008 by switching to the local version of the redirect, which throws for a URL outside this site:
/// <c>Redirect(returnUrl)</c> becomes <c>LocalRedirect(returnUrl)</c>, <c>Results.Redirect</c> becomes
/// <c>Results.LocalRedirect</c>, and <c>new RedirectResult(url)</c> becomes <c>new LocalRedirectResult(url)</c>.
/// </summary>
/// <remarks>HttpResponse.Redirect has no local version, so it gets no fix.</remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(OpenRedirectCodeFixProvider))]
[Shared]
public sealed class OpenRedirectCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(DiagnosticIds.OpenRedirect);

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
            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            var name = node switch
            {
                InvocationExpressionSyntax { Expression: IdentifierNameSyntax identifier } => identifier,
                InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: IdentifierNameSyntax member } } => member,
                ObjectCreationExpressionSyntax { Type: IdentifierNameSyntax type } => type,
                ObjectCreationExpressionSyntax { Type: QualifiedNameSyntax { Right: IdentifierNameSyntax right } } => right,
                _ => null,
            };

            if (name is null)
            {
                continue;
            }

            var localName = "Local" + name.Identifier.ValueText;
            var newRoot = root.ReplaceNode(name, name.WithIdentifier(SyntaxFactory.Identifier(localName).WithTriviaFrom(name.Identifier)));
            var fixedDocument = await FixHelpers.KeepIfItCompilesAsync(context.Document, context.Document.WithSyntaxRoot(newRoot), context.CancellationToken)
                .ConfigureAwait(false);
            if (fixedDocument is null)
            {
                continue;
            }

            context.RegisterCodeFix(
                CodeAction.Create(
                    $"Use '{localName}', which accepts only URLs on this site",
                    _ => Task.FromResult(fixedDocument),
                    equivalenceKey: DiagnosticIds.OpenRedirect),
                diagnostic);
        }
    }
}
