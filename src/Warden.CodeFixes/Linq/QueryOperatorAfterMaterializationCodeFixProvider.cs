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

namespace Warden.Linq;

/// <summary>
/// Fixes WRD1001 by applying the operator to the <c>IQueryable</c> instead of the loaded list:
/// <list type="bullet">
/// <item><description><c>q.ToList().Where(p)</c> becomes <c>q.Where(p).ToList()</c></description></item>
/// <item><description><c>q.ToList().Where(p).ToList()</c> becomes <c>q.Where(p).ToList()</c></description></item>
/// <item><description><c>q.ToList().Count(p)</c> becomes <c>q.Count(p)</c></description></item>
/// <item><description><c>(await q.ToListAsync()).Where(p)</c> becomes <c>(await q.Where(p).ToListAsync())</c></description></item>
/// </list>
/// The fix is offered only when the rewritten code still compiles. A method group, a statement lambda or
/// any other code an expression tree cannot hold makes it fail, and no fix is offered.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(QueryOperatorAfterMaterializationCodeFixProvider))]
[Shared]
public sealed class QueryOperatorAfterMaterializationCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(DiagnosticIds.QueryOperatorAfterMaterialization);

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
            // A new annotation for each rewrite. Annotations stay in the document after a fix is applied, so a
            // shared one would find an earlier fix's node and check the wrong call.
            var rewrittenOperator = new SyntaxAnnotation();

            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not InvocationExpressionSyntax operatorCall
                || !TryRewrite(operatorCall, rewrittenOperator, out var target, out var replacement, out var title))
            {
                continue;
            }

            var fixedDocument = await TryApplyAsync(context.Document, root, target, replacement, rewrittenOperator, context.CancellationToken)
                .ConfigureAwait(false);
            if (fixedDocument is null)
            {
                continue;
            }

            context.RegisterCodeFix(
                CodeAction.Create(
                    title,
                    _ => Task.FromResult(fixedDocument),
                    equivalenceKey: DiagnosticIds.QueryOperatorAfterMaterialization),
                diagnostic);
        }
    }

    /// <summary>
    /// Builds the replacement for <paramref name="operatorCall"/>, which has the shape
    /// <c>query.ToList().Op(args)</c> or <c>(await query.ToListAsync()).Op(args)</c>.
    /// </summary>
    private static bool TryRewrite(
        InvocationExpressionSyntax operatorCall,
        SyntaxAnnotation rewrittenOperator,
        out SyntaxNode target,
        out ExpressionSyntax replacement,
        out string title)
    {
        target = operatorCall;
        replacement = operatorCall;
        title = string.Empty;

        if (operatorCall.Expression is not MemberAccessExpressionSyntax operatorAccess)
        {
            return false;
        }

        var operatorName = operatorAccess.Name.Identifier.ValueText;
        var loadedSource = operatorAccess.Expression;
        var unwrapped = SkipParentheses(loadedSource);

        var isAwaited = false;
        if (unwrapped is AwaitExpressionSyntax awaitExpression)
        {
            isAwaited = true;
            unwrapped = SkipParentheses(awaitExpression.Expression);
            if (unwrapped is InvocationExpressionSyntax
                {
                    Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } configureAwait,
                })
            {
                unwrapped = SkipParentheses(configureAwait.Expression);
            }
        }

        if (unwrapped is not InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax materializerAccess,
            } materializerCall)
        {
            return false;
        }

        var materializerName = materializerAccess.Name.Identifier.ValueText;
        var query = materializerAccess.Expression;

        // query.Op(args). The operator takes over the line break that followed the materializer,
        // so a multi-line chain keeps one call per line.
        var operatorOnQuery = operatorCall
            .WithExpression(operatorAccess.WithExpression(query))
            .WithTrailingTrivia(isAwaited ? SyntaxTriviaList.Empty : materializerCall.GetTrailingTrivia())
            .WithAdditionalAnnotations(rewrittenOperator);

        if (LinqFacts.ScalarOperators.Contains(operatorName))
        {
            // A single value needs no loading. The async version needs AnyAsync, CountAsync and so on,
            // which belong to the query provider, so only the sync form is fixed.
            if (isAwaited)
            {
                return false;
            }

            replacement = operatorOnQuery.WithTriviaFrom(operatorCall);
            title = $"Run '{operatorName}' in the query instead of after '{materializerName}'";
            return true;
        }

        title = $"Move '{operatorName}' before '{materializerName}'";

        // query.ToList().Where(p).ToList() becomes query.Where(p).ToList(), not query.Where(p).ToList().ToList().
        if (!isAwaited
            && operatorCall.Parent is MemberAccessExpressionSyntax outerAccess
            && outerAccess.Expression == operatorCall
            && LinqFacts.Materializers.Contains(outerAccess.Name.Identifier.ValueText)
            && outerAccess.Parent is InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0 } outerMaterializerCall)
        {
            target = outerMaterializerCall;
            replacement = outerMaterializerCall.WithExpression(outerAccess.WithExpression(operatorOnQuery));
            return true;
        }

        // query.Op(args).ToList(), keeping any await, ConfigureAwait and parentheses around it.
        var materializerOnOperator = materializerCall.WithExpression(materializerAccess.WithExpression(operatorOnQuery));
        if (!isAwaited)
        {
            materializerOnOperator = materializerOnOperator.WithTrailingTrivia(SyntaxTriviaList.Empty);
        }

        replacement = loadedSource.ReplaceNode(materializerCall, materializerOnOperator).WithTriviaFrom(operatorCall);
        return true;
    }

    /// <summary>
    /// Applies the rewrite and keeps it only if it adds no compiler errors and the operator now runs in the
    /// query. A statement lambda fails to compile. A method group compiles but binds to Enumerable again,
    /// because <c>IQueryable&lt;T&gt;</c> is also an <c>IEnumerable&lt;T&gt;</c>, so it would still load every row.
    /// </summary>
    private static async Task<Document?> TryApplyAsync(
        Document document,
        SyntaxNode root,
        SyntaxNode target,
        ExpressionSyntax replacement,
        SyntaxAnnotation rewrittenOperator,
        CancellationToken cancellationToken)
    {
        var originalModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (originalModel is null)
        {
            return null;
        }

        var fixedRoot = root.ReplaceNode(target, replacement);
        var fixedDocument = document.WithSyntaxRoot(fixedRoot);
        var fixedModel = await fixedDocument.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (fixedModel is null)
        {
            return null;
        }

        // The semantic model answers only for nodes of its own tree, which is the document's copy of fixedRoot.
        var rewrittenCall = fixedModel.SyntaxTree.GetRoot(cancellationToken).GetAnnotatedNodes(rewrittenOperator).SingleOrDefault();
        if (rewrittenCall is null
            || fixedModel.GetSymbolInfo(rewrittenCall, cancellationToken).Symbol is not IMethodSymbol operatorMethod
            || SymbolEqualityComparer.Default.Equals(
                operatorMethod.ContainingType,
                fixedModel.Compilation.GetTypeByMetadataName("System.Linq.Enumerable")))
        {
            return null;
        }

        var errorsBefore = CountErrors(originalModel, cancellationToken);
        var errorsAfter = CountErrors(fixedModel, cancellationToken);
        return errorsAfter > errorsBefore ? null : fixedDocument;
    }

    private static int CountErrors(SemanticModel model, CancellationToken cancellationToken) =>
        model.GetDiagnostics(cancellationToken: cancellationToken).Count(d => d.Severity == DiagnosticSeverity.Error);

    private static ExpressionSyntax SkipParentheses(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        return expression;
    }
}
