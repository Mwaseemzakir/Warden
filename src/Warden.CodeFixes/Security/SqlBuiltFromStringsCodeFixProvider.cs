using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Text;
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
/// Fixes WRD5001 for Dapper by turning each inserted value into a parameter:
/// <c>db.Query&lt;User&gt;($"SELECT * FROM Users WHERE Name = '{name}'")</c> becomes
/// <c>db.Query&lt;User&gt;("SELECT * FROM Users WHERE Name = @name", new { name })</c>.
/// </summary>
/// <remarks>
/// Offered only for an interpolated string passed straight to a Dapper method that is not given parameters yet, when
/// every inserted value is a variable or a property (<c>name</c>, <c>user.Email</c>) and stands alone or between single
/// quotes, which are removed. A value inside a longer quoted string, such as <c>'%{term}%'</c>, gets no fix: the
/// pattern has to move into the parameter's value, which changes the query. Constants, such as table names, stay in
/// the string.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SqlBuiltFromStringsCodeFixProvider))]
[Shared]
public sealed class SqlBuiltFromStringsCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        ImmutableArray.Create(DiagnosticIds.SqlBuiltFromStrings);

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
            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not InterpolatedStringExpressionSyntax sql
                || sql.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax arguments } sqlArgument
                || arguments.Parent is not (InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax)
                || model.GetSymbolInfo(arguments.Parent, context.CancellationToken).Symbol is not IMethodSymbol method
                || !method.ContainingNamespace.ToDisplayString().StartsWith("Dapper", System.StringComparison.Ordinal)
                || GetParametersParameter(method) is not { } parametersParameter
                || IsGiven(arguments, method, parametersParameter, model, context.CancellationToken)
                || !TryParameterize(sql, model, context.CancellationToken, out var newSql, out var values))
            {
                continue;
            }

            var parametersArgument = SyntaxFactory.Argument(
                    SyntaxFactory.NameColon(parametersParameter.Name),
                    default,
                    SyntaxFactory.AnonymousObjectCreationExpression(
                        SyntaxFactory.SeparatedList(values.Select(value => SyntaxFactory.AnonymousObjectMemberDeclarator(value.WithoutTrivia())))))
                .NormalizeWhitespace();

            // Positional right after the SQL when nothing follows it, so the result reads like hand-written Dapper code;
            // named after other arguments.
            if (arguments.Arguments.Last() == sqlArgument)
            {
                parametersArgument = parametersArgument.WithNameColon(null);
            }

            var newArguments = arguments.ReplaceNode(sql, newSql.WithTriviaFrom(sql));
            var withSeparators = newArguments.Arguments.GetWithSeparators()
                .Add(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space))
                .Add(parametersArgument);
            newArguments = newArguments.WithArguments(SyntaxFactory.SeparatedList<ArgumentSyntax>(withSeparators));

            var fixedDocument = await FixHelpers.KeepIfItCompilesAsync(
                context.Document,
                context.Document.WithSyntaxRoot(root.ReplaceNode(arguments, newArguments)),
                context.CancellationToken).ConfigureAwait(false);
            if (fixedDocument is null)
            {
                continue;
            }

            context.RegisterCodeFix(
                CodeAction.Create(
                    "Pass the values as parameters",
                    _ => Task.FromResult(fixedDocument),
                    equivalenceKey: DiagnosticIds.SqlBuiltFromStrings),
                diagnostic);
        }
    }

    /// <summary>Dapper's <c>param</c> parameter, or <c>parameters</c> on CommandDefinition.</summary>
    private static IParameterSymbol? GetParametersParameter(IMethodSymbol method) =>
        (method.ReducedFrom ?? method).Parameters.FirstOrDefault(p => p.Name is "param" or "parameters" && p.Type.SpecialType == SpecialType.System_Object);

    private static bool IsGiven(ArgumentListSyntax arguments, IMethodSymbol method, IParameterSymbol parameter, SemanticModel model, CancellationToken cancellationToken)
    {
        if (model.GetOperation(arguments.Parent!, cancellationToken) is not { } operation)
        {
            return true;
        }

        var argumentOperations = operation switch
        {
            Microsoft.CodeAnalysis.Operations.IInvocationOperation invocation => invocation.Arguments,
            Microsoft.CodeAnalysis.Operations.IObjectCreationOperation creation => creation.Arguments,
            _ => ImmutableArray<Microsoft.CodeAnalysis.Operations.IArgumentOperation>.Empty,
        };

        return argumentOperations.Any(argument => argument.Parameter?.Name == parameter.Name
            && argument.ArgumentKind != Microsoft.CodeAnalysis.Operations.ArgumentKind.DefaultValue);
    }

    /// <summary>
    /// Rewrites the interpolated string with <c>@name</c> for each value, and returns the values to pass.
    /// </summary>
    private static bool TryParameterize(
        InterpolatedStringExpressionSyntax sql,
        SemanticModel model,
        CancellationToken cancellationToken,
        out ExpressionSyntax newSql,
        out List<ExpressionSyntax> values)
    {
        newSql = sql;
        values = new List<ExpressionSyntax>();
        var start = sql.StringStartToken.Kind();
        if (start is not (SyntaxKind.InterpolatedStringStartToken or SyntaxKind.InterpolatedVerbatimStringStartToken))
        {
            return false;   // Raw string literals ($""") are left alone.
        }

        var isVerbatim = start == SyntaxKind.InterpolatedVerbatimStringStartToken;
        var contents = sql.Contents.ToList();
        var pieces = new List<string>();      // the text, with constants left as holes "{...}"
        var keepsHoles = false;
        var names = new Dictionary<string, string>();   // parameter name -> expression text

        for (var i = 0; i < contents.Count; i++)
        {
            switch (contents[i])
            {
                case InterpolatedStringTextSyntax text:
                    pieces.Add(text.TextToken.Text);
                    break;

                case InterpolationSyntax hole when model.GetConstantValue(hole.Expression, cancellationToken).HasValue:
                    pieces.Add(hole.ToString());
                    keepsHoles = true;
                    break;

                case InterpolationSyntax hole:
                    if (hole.AlignmentClause is not null || hole.FormatClause is not null || ParameterName(hole.Expression) is not { } name)
                    {
                        return false;
                    }

                    var expression = hole.Expression.ToString();
                    if (names.TryGetValue(name, out var existing))
                    {
                        if (existing != expression)
                        {
                            return false;   // Two different values would get the same name.
                        }
                    }
                    else
                    {
                        names.Add(name, expression);
                        values.Add(hole.Expression);
                    }

                    // '{name}' becomes @name: the quotes belonged to the SQL string literal, which the parameter replaces.
                    var before = pieces.Count > 0 ? pieces[pieces.Count - 1] : string.Empty;
                    var after = i + 1 < contents.Count && contents[i + 1] is InterpolatedStringTextSyntax next ? next.TextToken.Text : string.Empty;
                    var quoted = before.EndsWith("'", System.StringComparison.Ordinal) && after.StartsWith("'", System.StringComparison.Ordinal);
                    if (quoted)
                    {
                        pieces[pieces.Count - 1] = before.Substring(0, before.Length - 1);
                        pieces.Add("@" + name);
                        if (i + 1 < contents.Count)
                        {
                            contents[i + 1] = SyntaxFactory.InterpolatedStringText(SyntaxFactory.Token(
                                default,
                                SyntaxKind.InterpolatedStringTextToken,
                                after.Substring(1),
                                after.Substring(1),
                                default));
                        }
                    }
                    else if (InsideSqlString(pieces))
                    {
                        return false;   // '%{term}%': the value is part of a longer SQL string.
                    }
                    else
                    {
                        pieces.Add("@" + name);
                    }

                    break;
            }
        }

        if (values.Count == 0)
        {
            return false;
        }

        var body = string.Concat(pieces);
        var prefix = isVerbatim ? "@" : string.Empty;
        newSql = keepsHoles
            ? SyntaxFactory.ParseExpression((isVerbatim ? "$@\"" : "$\"") + body + "\"")
            : SyntaxFactory.ParseExpression(prefix + "\"" + body.Replace("{{", "{").Replace("}}", "}") + "\"");
        return !newSql.ContainsDiagnostics;
    }

    /// <summary><c>name</c> for <c>name</c>, <c>Email</c> for <c>user.Email</c>; null for anything else.</summary>
    private static string? ParameterName(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        MemberAccessExpressionSyntax { Name: IdentifierNameSyntax name } access when access.Expression is IdentifierNameSyntax or MemberAccessExpressionSyntax or ThisExpressionSyntax
            => name.Identifier.ValueText,
        _ => null,
    };

    /// <summary>True when the SQL so far has an odd number of single quotes: the next value would land inside a string.</summary>
    private static bool InsideSqlString(List<string> pieces)
    {
        var quotes = 0;
        foreach (var piece in pieces)
        {
            quotes += piece.Count(c => c == '\'');
        }

        return quotes % 2 == 1;
    }
}
