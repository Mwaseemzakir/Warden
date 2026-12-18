using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Warden.Internal;

/// <summary>Helpers shared by the code fixes.</summary>
internal static class FixHelpers
{
    private const string HostingNamespace = "Microsoft.Extensions.Hosting";

    /// <summary>
    /// Returns <paramref name="fixedDocument"/> if it has no more compiler errors than <paramref name="original"/>,
    /// otherwise null, so a fix is offered only when its result compiles.
    /// </summary>
    public static async Task<Document?> KeepIfItCompilesAsync(Document original, Document fixedDocument, CancellationToken cancellationToken)
    {
        var before = await original.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var after = await fixedDocument.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (before is null || after is null)
        {
            return null;
        }

        return CountErrors(after, cancellationToken) > CountErrors(before, cancellationToken) ? null : fixedDocument;
    }

    public static int CountErrors(SemanticModel model, CancellationToken cancellationToken) =>
        model.GetDiagnostics(cancellationToken: cancellationToken).Count(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>
    /// An expression for the host environment that can be used at <paramref name="position"/>: a local, parameter, field
    /// or property that is an <c>IHostEnvironment</c>, or has one as its <c>Environment</c> property, such as
    /// <c>app.Environment</c> or <c>builder.Environment</c>. Null when there is none.
    /// </summary>
    public static ExpressionSyntax? FindEnvironment(SemanticModel model, int position)
    {
        var hostEnvironment = model.Compilation.GetTypeByMetadataName(HostingNamespace + ".IHostEnvironment");
        if (hostEnvironment is null)
        {
            return null;
        }

        // Locals and parameters first: they are the closest, and the most likely to be what the code means.
        var candidates = model.LookupSymbols(position)
            .Where(symbol => symbol.Kind is SymbolKind.Local or SymbolKind.Parameter or SymbolKind.Field or SymbolKind.Property)
            .Where(symbol => !symbol.IsStatic || symbol.Kind is SymbolKind.Local or SymbolKind.Parameter)
            .OrderBy(symbol => symbol.Kind is SymbolKind.Local or SymbolKind.Parameter ? 0 : 1);

        foreach (var symbol in candidates)
        {
            var type = symbol switch
            {
                ILocalSymbol local => local.Type,
                IParameterSymbol parameter => parameter.Type,
                IFieldSymbol field => field.Type,
                IPropertySymbol property => property.Type,
                _ => null,
            };

            if (IsHostEnvironment(type, hostEnvironment))
            {
                return SyntaxFactory.IdentifierName(symbol.Name);
            }

            var environment = type?.GetMembers("Environment").OfType<IPropertySymbol>().FirstOrDefault();
            if (environment is not null && IsHostEnvironment(environment.Type, hostEnvironment))
            {
                return SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.IdentifierName(symbol.Name),
                    SyntaxFactory.IdentifierName("Environment"));
            }
        }

        return null;
    }

    /// <summary><c>environment.IsDevelopment()</c>.</summary>
    public static InvocationExpressionSyntax IsDevelopment(ExpressionSyntax environment) =>
        SyntaxFactory.InvocationExpression(
            SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                environment,
                SyntaxFactory.IdentifierName("IsDevelopment")));

    /// <summary>
    /// Applies <paramref name="newRoot"/> and keeps it if it compiles. IsDevelopment is an extension method in
    /// Microsoft.Extensions.Hosting, so when the first try does not compile, it tries again with that using directive.
    /// </summary>
    public static async Task<Document?> ApplyWithHostingUsingAsync(Document document, SyntaxNode newRoot, CancellationToken cancellationToken)
    {
        var fixedDocument = await KeepIfItCompilesAsync(document, document.WithSyntaxRoot(newRoot), cancellationToken).ConfigureAwait(false);
        if (fixedDocument is not null || newRoot is not CompilationUnitSyntax unit || unit.Usings.Any(u => u.Name?.ToString() == HostingNamespace))
        {
            return fixedDocument;
        }

        var directive = SyntaxFactory.ParseCompilationUnit($"using {HostingNamespace};{EndOfLine(unit)}").Usings[0];
        var withUsing = unit.AddUsings(directive);
        return await KeepIfItCompilesAsync(document, document.WithSyntaxRoot(withUsing), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The document's own line ending, so added lines match the rest of the file.</summary>
    public static SyntaxTrivia EndOfLine(SyntaxNode root)
    {
        var endOfLine = root.DescendantTrivia().FirstOrDefault(t => t.IsKind(SyntaxKind.EndOfLineTrivia));
        return endOfLine == default ? SyntaxFactory.CarriageReturnLineFeed : endOfLine;
    }

    private static bool IsHostEnvironment(ITypeSymbol? type, INamedTypeSymbol hostEnvironment) =>
        type is not null
        && (SymbolEqualityComparer.Default.Equals(type, hostEnvironment) || type.AllInterfaces.Contains(hostEnvironment, SymbolEqualityComparer.Default));
}
