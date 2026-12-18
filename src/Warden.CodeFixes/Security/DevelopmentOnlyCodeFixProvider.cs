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

namespace Warden.Security;

/// <summary>
/// Fixes the rules about settings that belong only in development, using the host environment already in scope
/// (<c>app.Environment</c>, <c>builder.Environment</c>, or an <c>IHostEnvironment</c>):
/// <list type="bullet">
/// <item><description>WRD5006: <c>EnableSensitiveDataLogging()</c> becomes <c>EnableSensitiveDataLogging(builder.Environment.IsDevelopment())</c></description></item>
/// <item><description>WRD5007: <c>app.UseDeveloperExceptionPage();</c> moves inside <c>if (app.Environment.IsDevelopment())</c></description></item>
/// <item><description>WRD5011: <c>RequireHttpsMetadata = false</c> becomes <c>RequireHttpsMetadata = !builder.Environment.IsDevelopment()</c></description></item>
/// </list>
/// No fix is offered when no environment is in scope.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(DevelopmentOnlyCodeFixProvider))]
[Shared]
public sealed class DevelopmentOnlyCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create(
        DiagnosticIds.SensitiveDataLoggingEnabled,
        DiagnosticIds.DeveloperExceptionPageEnabled,
        DiagnosticIds.HttpsMetadataNotRequired);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics)
        {
            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            var environment = FixHelpers.FindEnvironment(model, node.SpanStart);
            if (environment is null)
            {
                continue;
            }

            var newRoot = diagnostic.Id switch
            {
                DiagnosticIds.SensitiveDataLoggingEnabled => PassCondition(root, node, environment),
                DiagnosticIds.DeveloperExceptionPageEnabled => WrapInCondition(root, node, environment),
                DiagnosticIds.HttpsMetadataNotRequired => RequireOutsideDevelopment(root, node, environment),
                _ => null,
            };

            if (newRoot is null)
            {
                continue;
            }

            var fixedDocument = await FixHelpers.ApplyWithHostingUsingAsync(context.Document, newRoot, context.CancellationToken).ConfigureAwait(false);
            if (fixedDocument is null)
            {
                continue;
            }

            var title = diagnostic.Id == DiagnosticIds.HttpsMetadataNotRequired
                ? "Allow HTTP metadata only in development"
                : "Turn it on only in development";
            context.RegisterCodeFix(
                CodeAction.Create(title, _ => Task.FromResult(fixedDocument), equivalenceKey: diagnostic.Id),
                diagnostic);
        }
    }

    /// <summary><c>EnableSensitiveDataLogging()</c> or <c>(true)</c> becomes <c>EnableSensitiveDataLogging(env.IsDevelopment())</c>.</summary>
    private static SyntaxNode? PassCondition(SyntaxNode root, SyntaxNode node, ExpressionSyntax environment)
    {
        if (node is not InvocationExpressionSyntax call)
        {
            return null;
        }

        var argument = SyntaxFactory.Argument(FixHelpers.IsDevelopment(environment));
        var arguments = call.ArgumentList.WithArguments(SyntaxFactory.SingletonSeparatedList(argument));
        return root.ReplaceNode(call.ArgumentList, arguments);
    }

    /// <summary><c>app.UseDeveloperExceptionPage();</c> moves inside <c>if (env.IsDevelopment()) { ... }</c>.</summary>
    private static SyntaxNode? WrapInCondition(SyntaxNode root, SyntaxNode node, ExpressionSyntax environment)
    {
        if (node is not InvocationExpressionSyntax call
            || call.Parent is not ExpressionStatementSyntax { Parent: BlockSyntax } statement)
        {
            return null;
        }

        var newLine = FixHelpers.EndOfLine(root).ToString();
        var indentation = statement.GetLeadingTrivia().LastOrDefault(t => t.IsKind(SyntaxKind.WhitespaceTrivia)).ToString();

        var text = $"if ({FixHelpers.IsDevelopment(environment).NormalizeWhitespace()}){newLine}"
            + $"{indentation}{{{newLine}"
            + $"{indentation}    {statement.WithoutTrivia()}{newLine}"
            + $"{indentation}}}";
        var wrapped = SyntaxFactory.ParseStatement(text)
            .WithLeadingTrivia(statement.GetLeadingTrivia())
            .WithTrailingTrivia(statement.GetTrailingTrivia());
        return root.ReplaceNode(statement, wrapped);
    }

    /// <summary><c>RequireHttpsMetadata = false</c> becomes <c>RequireHttpsMetadata = !env.IsDevelopment()</c>.</summary>
    private static SyntaxNode? RequireOutsideDevelopment(SyntaxNode root, SyntaxNode node, ExpressionSyntax environment)
    {
        if (node is not AssignmentExpressionSyntax assignment)
        {
            return null;
        }

        var value = SyntaxFactory.PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, FixHelpers.IsDevelopment(environment))
            .WithTriviaFrom(assignment.Right);
        return root.ReplaceNode(assignment.Right, value);
    }
}
