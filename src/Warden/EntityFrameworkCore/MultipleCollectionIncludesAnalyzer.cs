using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.EntityFrameworkCore;

/// <summary>
/// WRD1006: reports a query that includes two or more collection navigations side by side, which Entity Framework
/// Core loads with one SQL query whose rows multiply (a cartesian explosion).
/// </summary>
/// <example>
/// <code>
/// db.Blogs.Include(b =&gt; b.Posts).Include(b =&gt; b.Contributors).ToList();                 // reported
/// db.Blogs.Include(b =&gt; b.Posts).Include(b =&gt; b.Contributors).AsSplitQuery().ToList();  // not reported
/// db.Blogs.Include(b =&gt; b.Posts).ThenInclude(p =&gt; p.Comments).ToList();                // not reported: one path
/// </code>
/// </example>
/// <remarks>
/// Not reported: a query with AsSplitQuery() or AsSingleQuery() (a deliberate choice), includes written as strings,
/// and any query in a project that calls UseQuerySplittingBehavior, which sets the default for every query.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MultipleCollectionIncludesAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.MultipleCollectionIncludes);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var compilation = compilationContext.Compilation;
            if (compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions") is null)
            {
                return;
            }

            // Searched only when a query would be reported, so most compilations never pay for it.
            var splittingConfigured = new Lazy<bool>(
                () => compilation.SyntaxTrees.Any(tree =>
                    tree.GetText(compilationContext.CancellationToken).ToString().IndexOf("UseQuerySplittingBehavior", StringComparison.Ordinal) >= 0),
                LazyThreadSafetyMode.ExecutionAndPublication);

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, splittingConfigured),
                OperationKind.Invocation);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, Lazy<bool> splittingConfigured)
    {
        var include = (IInvocationOperation)context.Operation;
        if (!IsInclude(include, "Include") || !LoadsCollection(include, out var navigation))
        {
            return;
        }

        // Walk toward the DbSet: count the collection includes before this one, and stop on a splitting choice.
        var earlierCollections = new List<string>();
        var branchHasCollection = false;
        string? branchNavigation = null;
        for (var current = include.GetReceiver(); current is IInvocationOperation call; current = call.GetReceiver())
        {
            if (IsSplittingChoice(call))
            {
                return;
            }

            if (IsInclude(call, "ThenInclude") && LoadsCollection(call, out var thenNavigation))
            {
                branchHasCollection = true;
                branchNavigation ??= thenNavigation;
            }
            else if (IsInclude(call, "Include"))
            {
                if (LoadsCollection(call, out var earlierNavigation) || branchHasCollection)
                {
                    earlierCollections.Add(earlierNavigation ?? branchNavigation!);
                }

                branchHasCollection = false;
                branchNavigation = null;
            }
        }

        // Report only the second collection include, so a query with three is reported once.
        if (earlierCollections.Count != 1)
        {
            return;
        }

        // Walk away from the DbSet: a splitting choice later in the chain counts too.
        for (var consumer = include.GetConsumingCall(); consumer is not null; consumer = consumer.GetConsumingCall())
        {
            if (IsSplittingChoice(consumer))
            {
                return;
            }
        }

        if (splittingConfigured.Value)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.MultipleCollectionIncludes,
            include.GetMethodNameLocation(),
            earlierCollections[0],
            navigation));
    }

    private static bool IsInclude(IInvocationOperation call, string name) =>
        call.TargetMethod.Name == name
        && call.TargetMethod.ContainingType.IsInNamespace("Microsoft.EntityFrameworkCore")
        && call.Arguments.Any(argument => argument.Value.GetLambda() is not null);

    private static bool IsSplittingChoice(IInvocationOperation call) =>
        call.TargetMethod.Name is "AsSplitQuery" or "AsSingleQuery"
        && call.TargetMethod.ContainingType.IsInNamespace("Microsoft.EntityFrameworkCore");

    /// <summary>
    /// True when the include's navigation is a collection: <c>b =&gt; b.Posts</c>, or a filtered include such as
    /// <c>b =&gt; b.Posts.Where(p =&gt; p.IsPublished)</c>.
    /// </summary>
    private static bool LoadsCollection(IInvocationOperation call, out string? navigation)
    {
        navigation = null;
        var typeArguments = call.TargetMethod.TypeArguments;
        if (typeArguments.IsEmpty || !typeArguments[typeArguments.Length - 1].IsCollection())
        {
            return false;
        }

        var lambda = call.Arguments.Select(argument => argument.Value.GetLambda()).FirstOrDefault(found => found is not null);
        navigation = lambda?.Syntax is Microsoft.CodeAnalysis.CSharp.Syntax.LambdaExpressionSyntax { ExpressionBody: { } body }
            ? body.ToString()
            : typeArguments[typeArguments.Length - 1].Name;
        return true;
    }
}
