using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Warden.Internal;

namespace Warden.Http;

/// <summary>
/// Fixes WRD2004 by giving the static client a handler that closes connections after two minutes:
/// <c>new HttpClient()</c> becomes
/// <c>new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) })</c>.
/// </summary>
/// <remarks>
/// A new HttpClientHandler is replaced only when it sets nothing, since its settings may not exist on
/// SocketsHttpHandler. A SocketsHttpHandler gets PooledConnectionLifetime added to its initializer.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(StaticHttpClientIgnoresDnsCodeFixProvider))]
[Shared]
public sealed class StaticHttpClientIgnoresDnsCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(DiagnosticIds.StaticHttpClientIgnoresDns);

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
            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not BaseObjectCreationExpressionSyntax client)
            {
                continue;
            }

            var names = new Names(
                TypeName(model, client.SpanStart, "System.Net.Http.SocketsHttpHandler"),
                TypeName(model, client.SpanStart, "System.TimeSpan"));
            var newRoot = Rewrite(root, client, names);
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

            context.RegisterCodeFix(
                CodeAction.Create(
                    "Close connections after two minutes with PooledConnectionLifetime",
                    _ => Task.FromResult(fixedDocument),
                    equivalenceKey: DiagnosticIds.StaticHttpClientIgnoresDns),
                diagnostic);
        }
    }

    private static SyntaxNode? Rewrite(SyntaxNode root, BaseObjectCreationExpressionSyntax client, Names names)
    {
        var arguments = client.ArgumentList?.Arguments ?? default;
        if (arguments.Count == 0)
        {
            var handler = NewSocketsHandler(names);
            var argumentList = SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(handler)));
            var newClient = client.WithArgumentList(argumentList);

            // new HttpClient { ... } has no parentheses: they go right after the type name.
            if (client is ObjectCreationExpressionSyntax { ArgumentList: null } named)
            {
                newClient = named.WithType(named.Type.WithoutTrailingTrivia()).WithArgumentList(argumentList.WithTrailingTrivia(named.Type.GetTrailingTrivia()));
            }

            return root.ReplaceNode(client, newClient);
        }

        switch (arguments[0].Expression)
        {
            // new HttpClientHandler() with nothing set: SocketsHttpHandler does the same, plus the lifetime.
            case ObjectCreationExpressionSyntax { Type: var type, Initializer: null } existing
                when type.ToString().EndsWith("HttpClientHandler", System.StringComparison.Ordinal)
                    && (existing.ArgumentList is null || existing.ArgumentList.Arguments.Count == 0):
                return root.ReplaceNode(existing, NewSocketsHandler(names).WithTriviaFrom(existing));

            // new SocketsHttpHandler { ... } without the lifetime: add it.
            case BaseObjectCreationExpressionSyntax sockets when IsSocketsHandler(sockets):
                var assignment = SyntaxFactory.ParseExpression(Lifetime(names));
                return root.ReplaceNode(sockets, sockets.WithInitializer(AddToInitializer(sockets.Initializer, assignment)));

            default:
                return null;
        }
    }

    private static bool IsSocketsHandler(BaseObjectCreationExpressionSyntax creation) =>
        creation is ObjectCreationExpressionSyntax { Type: var type } && type.ToString().EndsWith("SocketsHttpHandler", System.StringComparison.Ordinal);

    private static ExpressionSyntax NewSocketsHandler(Names names) =>
        SyntaxFactory.ParseExpression($"new {names.SocketsHttpHandler} {{ {Lifetime(names)} }}");

    private static string Lifetime(Names names) => $"PooledConnectionLifetime = {names.TimeSpan}.FromMinutes(2)";

    /// <summary>Adds <paramref name="assignment"/> as the last member, keeping the initializer's layout.</summary>
    private static InitializerExpressionSyntax AddToInitializer(InitializerExpressionSyntax? initializer, ExpressionSyntax assignment)
    {
        if (initializer is null || initializer.Expressions.Count == 0)
        {
            return SyntaxFactory.InitializerExpression(SyntaxKind.ObjectInitializerExpression, SyntaxFactory.SingletonSeparatedList(assignment))
                .WithOpenBraceToken(SyntaxFactory.Token(SyntaxKind.OpenBraceToken).WithLeadingTrivia(SyntaxFactory.Space).WithTrailingTrivia(SyntaxFactory.Space))
                .WithCloseBraceToken(SyntaxFactory.Token(SyntaxKind.CloseBraceToken).WithLeadingTrivia(SyntaxFactory.Space));
        }

        var expressions = initializer.Expressions;
        var last = expressions[expressions.Count - 1];
        var nodes = expressions.ToList();
        var separators = expressions.GetSeparators().ToList();

        if (expressions.SeparatorCount == expressions.Count)
        {
            // { A = 1, } or one member per line: the new member copies the last one's indentation and comma.
            nodes.Add(assignment.WithLeadingTrivia(last.GetLeadingTrivia()));
            separators.Add(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(separators[separators.Count - 1].TrailingTrivia));
        }
        else
        {
            // { A = 1 }: the space before '}' belongs to the last member, so it moves to the new one.
            nodes[nodes.Count - 1] = last.WithoutTrailingTrivia();
            nodes.Add(assignment.WithTrailingTrivia(last.GetTrailingTrivia()));
            separators.Add(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space));
        }

        return initializer.WithExpressions(SyntaxFactory.SeparatedList(nodes, separators));
    }

    /// <summary>The short name when it means <paramref name="metadataName"/> at <paramref name="position"/>, otherwise the full name.</summary>
    private static string TypeName(SemanticModel model, int position, string metadataName)
    {
        var type = model.Compilation.GetTypeByMetadataName(metadataName);
        var shortName = metadataName.Substring(metadataName.LastIndexOf('.') + 1);
        var found = model.LookupNamespacesAndTypes(position, name: shortName);
        return type is not null && found.Length == 1 && SymbolEqualityComparer.Default.Equals(found[0], type)
            ? shortName
            : "global::" + metadataName;
    }

    private sealed class Names
    {
        public Names(string socketsHttpHandler, string timeSpan)
        {
            SocketsHttpHandler = socketsHttpHandler;
            TimeSpan = timeSpan;
        }

        public string SocketsHttpHandler { get; }

        public string TimeSpan { get; }
    }
}
