using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.EntityFrameworkCore;

/// <summary>
/// WRD2003: reports a filter or sort key in an Entity Framework Core query that uses something with no SQL
/// translation, so the query throws when it runs.
/// </summary>
/// <example>
/// <code>
/// db.Orders.Where(o =&gt; o.IsOverdue());                                          // reported: a method of your own
/// db.Orders.Where(o =&gt; o.DaysOpen &gt; 30);                                        // reported: a computed property
/// db.Users.Where(u =&gt; u.Email.Equals(email, StringComparison.OrdinalIgnoreCase)); // reported
/// db.Orders.Where(o =&gt; o.CreatedAt &lt; Cutoff());                                  // not reported: runs before the query
/// </code>
/// </example>
/// <remarks>
/// Only a member whose value depends on the query's rows is reported. Anything else, such as <c>Cutoff()</c> above, is
/// evaluated before the query is sent and becomes a parameter. Projections (Select) are not checked, because Entity
/// Framework Core runs the last projection in memory. Methods marked [DbFunction] or mapped with HasDbFunction are not
/// reported. The StringComparison overloads are not reported in projects that use the Cosmos DB provider, which
/// translates some of them.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UntranslatableQueryMemberAnalyzer : DiagnosticAnalyzer
{
    /// <summary>Queryable operators whose lambda the database runs: filters and sort keys.</summary>
    private static readonly ImmutableHashSet<string> TranslatedOperators = ImmutableHashSet.Create(
        "Where", "Any", "All", "Count", "LongCount",
        "First", "FirstOrDefault", "Single", "SingleOrDefault", "Last", "LastOrDefault",
        "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending", "SkipWhile", "TakeWhile",
        "AnyAsync", "AllAsync", "CountAsync", "LongCountAsync",
        "FirstAsync", "FirstOrDefaultAsync", "SingleAsync", "SingleOrDefaultAsync", "LastAsync", "LastOrDefaultAsync");

    private static readonly ImmutableHashSet<string> StringComparisonMethods = ImmutableHashSet.Create(
        "Equals", "Compare", "StartsWith", "EndsWith", "Contains", "IndexOf", "Replace");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.UntranslatableQueryMember);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var compilation = compilationContext.Compilation;
            var facts = EntityFrameworkFacts.Create(compilation);
            var expressionType = compilation.GetTypeByMetadataName("System.Linq.Expressions.Expression`1");
            var stringComparison = compilation.GetTypeByMetadataName("System.StringComparison");
            if (facts?.DbSet is null || expressionType is null)
            {
                return;
            }

            var settings = new Settings(
                facts,
                expressionType,
                stringComparison,
                checkStringComparison: !compilation.ReferencedAssemblyNames.Any(assembly => assembly.Name == "Microsoft.EntityFrameworkCore.Cosmos"),
                mappedFunctionNames: new Lazy<ImmutableHashSet<string>>(
                    () => FindMappedFunctionNames(compilation, compilationContext.CancellationToken),
                    LazyThreadSafetyMode.ExecutionAndPublication));

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, settings),
                OperationKind.Invocation);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, Settings settings)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod;
        if (!TranslatedOperators.Contains(method.Name)
            || !(method.ContainingType.ToDisplayString() == "System.Linq.Queryable" || method.ContainingType.IsInNamespace("Microsoft.EntityFrameworkCore"))
            || !settings.Facts.IsQueryFromDbSet(call.GetReceiver()))
        {
            return;
        }

        foreach (var argument in call.Arguments)
        {
            if (!SymbolEqualityComparer.Default.Equals(argument.Parameter?.Type.OriginalDefinition, settings.ExpressionType)
                || argument.Value.GetLambda() is not { } lambda)
            {
                continue;
            }

            var reported = new System.Collections.Generic.List<Microsoft.CodeAnalysis.Text.TextSpan>();
            foreach (var operation in lambda.Body.Descendants())
            {
                // One report per expression: a computed property inside a reported method call is not reported again.
                if (reported.Any(span => span.Contains(operation.Syntax.Span)))
                {
                    continue;
                }

                var hint = GetUntranslatable(operation, lambda, settings, out var name);
                if (hint is not null)
                {
                    reported.Add(operation.Syntax.Span);
                    context.ReportDiagnostic(Diagnostic.Create(
                        DiagnosticDescriptors.UntranslatableQueryMember,
                        operation.Syntax.GetLocation(),
                        name,
                        hint));
                }
            }
        }
    }

    /// <summary>The advice for an operation the database cannot run, or null when it can be translated.</summary>
    private static string? GetUntranslatable(IOperation operation, IAnonymousFunctionOperation query, Settings settings, out string name)
    {
        name = string.Empty;
        switch (operation)
        {
            case IInvocationOperation call when DependsOnRow(call, query):
                var method = call.TargetMethod;
                if (settings.CheckStringComparison
                    && method.ContainingType.SpecialType == SpecialType.System_String
                    && StringComparisonMethods.Contains(method.Name)
                    && method.Parameters.Any(parameter => SymbolEqualityComparer.Default.Equals(parameter.Type, settings.StringComparison)))
                {
                    name = $"string.{method.Name} with StringComparison";
                    return "remove the StringComparison argument and let the database's collation decide whether case matters";
                }

                if (IsOwnMethod(method, settings))
                {
                    name = method.Name;
                    return "write the condition with mapped properties, or map the method to a database function with [DbFunction]";
                }

                return null;

            case IPropertyReferenceOperation { Property: var property } reference
                when DependsOnRow(reference, query) && IsUnmappedProperty(property):
                name = property.Name;
                return "it has no column, so write the condition with the mapped properties it is computed from";

            default:
                return null;
        }
    }

    /// <summary>
    /// A method declared in this project that the model does not map to a database function. Methods that build
    /// expressions or queries are left alone: they are composed into the query, not called by it.
    /// </summary>
    private static bool IsOwnMethod(IMethodSymbol method, Settings settings)
    {
        method = method.ReducedFrom ?? method;
        return method.MethodKind == MethodKind.Ordinary
            && method.Locations.Any(location => location.IsInSource)
            && !settings.Facts.IsDbContext(method.ContainingType)
            && !method.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == "DbFunctionAttribute")
            && !settings.MappedFunctionNames.Value.Contains(method.Name)
            && !(method.ReturnType.Name is "Expression" or "IQueryable" || method.ReturnType.AllInterfaces.Any(i => i.Name == "IQueryable"));
    }

    /// <summary>A property declared in this project with [NotMapped], or computed: no setter, and a getter with a body.</summary>
    private static bool IsUnmappedProperty(IPropertySymbol property)
    {
        if (!property.Locations.Any(location => location.IsInSource) || property.IsStatic)
        {
            return false;
        }

        if (property.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == "NotMappedAttribute"))
        {
            return true;
        }

        if (property.SetMethod is not null)
        {
            return false;
        }

        return property.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax() is PropertyDeclarationSyntax declaration
            && (declaration.ExpressionBody is not null
                || declaration.AccessorList?.Accessors.Any(accessor => accessor.Body is not null || accessor.ExpressionBody is not null) == true));
    }

    /// <summary>
    /// True when <paramref name="operation"/> reads a parameter of the query's lambda, or of a lambda inside it, so it
    /// must run in the database for each row. Anything else is evaluated once, before the query is sent.
    /// </summary>
    private static bool DependsOnRow(IOperation operation, IAnonymousFunctionOperation query)
    {
        var querySpan = query.Syntax.Span;
        return operation.DescendantsAndSelf()
            .OfType<IParameterReferenceOperation>()
            .Any(reference => reference.Parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction } lambda
                && lambda.DeclaringSyntaxReferences.Any(declaration =>
                    declaration.SyntaxTree == query.Syntax.SyntaxTree && querySpan.Contains(declaration.Span)));
    }

    /// <summary>
    /// Names of methods mapped in OnModelCreating, such as <c>modelBuilder.HasDbFunction(typeof(Pricing).GetMethod(nameof(Pricing.Discount)))</c>.
    /// </summary>
    private static ImmutableHashSet<string> FindMappedFunctionNames(Compilation compilation, CancellationToken cancellationToken)
    {
        var names = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        foreach (var tree in compilation.SyntaxTrees)
        {
            if (tree.GetText(cancellationToken).ToString().IndexOf("HasDbFunction", StringComparison.Ordinal) < 0)
            {
                continue;
            }

            var calls = tree.GetRoot(cancellationToken).DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Where(invocation => invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasDbFunction" });
            foreach (var invocation in calls)
            {
                foreach (var token in invocation.ArgumentList.DescendantTokens())
                {
                    if (token.Value is string text)
                    {
                        names.Add(text);
                    }
                    else if (token.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.IdentifierToken))
                    {
                        names.Add(token.ValueText);
                    }
                }
            }
        }

        return names.ToImmutable();
    }

    private sealed class Settings(
        EntityFrameworkFacts facts,
        INamedTypeSymbol expressionType,
        INamedTypeSymbol? stringComparison,
        bool checkStringComparison,
        Lazy<ImmutableHashSet<string>> mappedFunctionNames)
    {
        public EntityFrameworkFacts Facts { get; } = facts;

        public INamedTypeSymbol ExpressionType { get; } = expressionType;

        public INamedTypeSymbol? StringComparison { get; } = stringComparison;

        public bool CheckStringComparison { get; } = checkStringComparison && stringComparison is not null;

        public Lazy<ImmutableHashSet<string>> MappedFunctionNames { get; } = mappedFunctionNames;
    }
}
