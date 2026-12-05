using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Warden.Linq;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpCodeFixVerifier<
    Warden.Linq.QueryOperatorAfterMaterializationAnalyzer,
    Warden.Linq.QueryOperatorAfterMaterializationCodeFixProvider>;

namespace Warden.Tests.Linq;

public class QueryOperatorAfterMaterializationTests
{
    // Stands in for Entity Framework Core's async extensions so the tests need no EF Core reference.
    private const string AsyncExtensions = """

        static class QueryableAsyncExtensions
        {
            public static Task<List<T>> ToListAsync<T>(this IQueryable<T> source) => Task.FromResult(source.ToList());
        }
        """;

    private static string Code(string body) => $$"""
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;

        class Order
        {
            public int Id { get; set; }
            public bool IsOpen { get; set; }
            public decimal Total { get; set; }
        }

        class Queries
        {
        {{body}}
        }
        {{AsyncExtensions}}
        """;

    // Reported, with a fix

    [Theory]
    [InlineData("ToList")]
    [InlineData("ToArray")]
    [InlineData("ToHashSet")]
    public async Task Where_after_materializer_moves_before_it(string materializer)
    {
        var source = Code($$"""
                IEnumerable<Order> Open(IQueryable<Order> orders) => orders.{|WRD1001:{{materializer}}().Where(o => o.IsOpen)|};
            """);
        var fixedSource = Code($$"""
                IEnumerable<Order> Open(IQueryable<Order> orders) => orders.Where(o => o.IsOpen).{{materializer}}();
            """);

        await Verify.VerifyCodeFixAsync(source, fixedSource);
    }

    [Fact]
    public async Task Where_then_ToList_keeps_a_single_ToList()
    {
        var source = Code("""
                List<Order> Open(IQueryable<Order> orders) => orders.{|WRD1001:ToList().Where(o => o.IsOpen)|}.ToList();
            """);
        var fixedSource = Code("""
                List<Order> Open(IQueryable<Order> orders) => orders.Where(o => o.IsOpen).ToList();
            """);

        await Verify.VerifyCodeFixAsync(source, fixedSource);
    }

    [Theory]
    [InlineData("Any(o => o.IsOpen)", "bool")]
    [InlineData("Count()", "int")]
    [InlineData("Count(o => o.IsOpen)", "int")]
    [InlineData("FirstOrDefault(o => o.Id == 7)", "Order")]
    [InlineData("Sum(o => o.Total)", "decimal")]
    public async Task Scalar_operator_runs_in_the_query(string operatorCall, string returnType)
    {
        var source = Code($$"""
                {{returnType}} Get(IQueryable<Order> orders) => orders.{|WRD1001:ToList().{{operatorCall}}|};
            """);
        var fixedSource = Code($$"""
                {{returnType}} Get(IQueryable<Order> orders) => orders.{{operatorCall}};
            """);

        await Verify.VerifyCodeFixAsync(source, fixedSource);
    }

    [Fact]
    public async Task Paging_after_materializer_moves_both_operators()
    {
        var source = Code("""
                IEnumerable<Order> Page(IQueryable<Order> orders) => orders.{|WRD1001:ToList().Skip(20)|}.Take(10);
            """);
        var fixedSource = Code("""
                IEnumerable<Order> Page(IQueryable<Order> orders) => orders.Skip(20).Take(10).ToList();
            """);

        await Verify.VerifyCodeFixAsync(source, fixedSource, iterations: 2);
    }

    [Fact]
    public async Task Multi_line_chain_keeps_its_layout()
    {
        var source = Code("""
                IEnumerable<Order> Open(IQueryable<Order> orders)
                {
                    return orders
                        .{|WRD1001:ToList()
                        .Where(o => o.IsOpen)|};
                }
            """);
        var fixedSource = Code("""
                IEnumerable<Order> Open(IQueryable<Order> orders)
                {
                    return orders
                        .Where(o => o.IsOpen)
                        .ToList();
                }
            """);

        await Verify.VerifyCodeFixAsync(source, fixedSource);
    }

    [Fact]
    public async Task Awaited_ToListAsync_then_Where_moves_inside_the_await()
    {
        var source = Code("""
                async Task<IEnumerable<Order>> Open(IQueryable<Order> orders) => (await orders.{|WRD1001:ToListAsync()).Where(o => o.IsOpen)|};
            """);
        var fixedSource = Code("""
                async Task<IEnumerable<Order>> Open(IQueryable<Order> orders) => (await orders.Where(o => o.IsOpen).ToListAsync());
            """);

        await Verify.VerifyCodeFixAsync(source, fixedSource);
    }

    [Fact]
    public async Task Awaited_with_ConfigureAwait_is_fixed()
    {
        var source = Code("""
                async Task<IEnumerable<Order>> Open(IQueryable<Order> orders) => (await orders.{|WRD1001:ToListAsync().ConfigureAwait(false)).Where(o => o.IsOpen)|};
            """);
        var fixedSource = Code("""
                async Task<IEnumerable<Order>> Open(IQueryable<Order> orders) => (await orders.Where(o => o.IsOpen).ToListAsync().ConfigureAwait(false));
            """);

        await Verify.VerifyCodeFixAsync(source, fixedSource);
    }

    // Reported, without a fix

    [Fact]
    public async Task Awaited_scalar_operator_is_reported_without_a_fix()
    {
        // The fix would need AnyAsync, which belongs to the query provider (EF Core), not to System.Linq.
        await Verify.VerifyNoCodeFixAsync(Code("""
                async Task<bool> HasOpen(IQueryable<Order> orders) => (await orders.{|WRD1001:ToListAsync()).Any(o => o.IsOpen)|};
            """));
    }

    [Fact]
    public async Task Method_group_predicate_is_reported_without_a_fix()
    {
        // Queryable.Where needs an expression tree, and a method group cannot become one.
        await Verify.VerifyNoCodeFixAsync(Code("""
                static bool IsOpen(Order o) => o.IsOpen;
                IEnumerable<Order> Open(IQueryable<Order> orders) => orders.{|WRD1001:ToList().Where(IsOpen)|};
            """));
    }

    [Fact]
    public async Task Fixable_and_unfixable_cases_in_one_file()
    {
        var source = Code("""
                static bool IsOpen(Order o) => o.IsOpen;
                List<Order> Open(IQueryable<Order> orders) => orders.{|WRD1001:ToList().Where(o => o.IsOpen)|}.ToList();
                IEnumerable<Order> OpenByMethod(IQueryable<Order> orders) => orders.{|WRD1001:ToList().Where(IsOpen)|};
            """);
        var fixedSource = Code("""
                static bool IsOpen(Order o) => o.IsOpen;
                List<Order> Open(IQueryable<Order> orders) => orders.Where(o => o.IsOpen).ToList();
                IEnumerable<Order> OpenByMethod(IQueryable<Order> orders) => orders.{|WRD1001:ToList().Where(IsOpen)|};
            """);

        await Verify.VerifyCodeFixAsync(source, fixedSource);
    }

    [Fact]
    public async Task Second_fix_in_a_document_checks_its_own_rewrite()
    {
        // Regression: the fix marked its rewrite with one shared annotation. When a host applied a fix and kept the
        // syntax tree (no re-parse), the next check found the earlier fix's call, which binds to Queryable, and
        // offered a fix for a method group that would still load every row.
        var source = Code("""
                static bool IsOpen(Order o) => o.IsOpen;
                List<Order> Open(IQueryable<Order> orders) => orders.ToList().Where(o => o.IsOpen).ToList();
                IEnumerable<Order> OpenByMethod(IQueryable<Order> orders) => orders.ToList().Where(IsOpen);
            """);
        var references = await ReferenceAssemblies.Net.Net80.ResolveAsync(LanguageNames.CSharp, CancellationToken.None);
        var project = new AdhocWorkspace().CurrentSolution
            .AddProject("Test", "Test", LanguageNames.CSharp)
            .WithMetadataReferences(references)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .AddDocument("Test.cs", source).Project;

        // Apply the first fix and keep the resulting tree, as such a host would.
        var first = (await GetDiagnosticsAsync(project)).OrderBy(d => d.Location.SourceSpan.Start).First();
        var firstFix = Assert.Single(await GetFixesAsync(project, first));
        project = (await firstFix.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single().ChangedSolution.GetProject(project.Id)!;

        var methodGroup = Assert.Single(await GetDiagnosticsAsync(project));
        Assert.Empty(await GetFixesAsync(project, methodGroup));
    }

    private static async Task<ImmutableArray<Diagnostic>> GetDiagnosticsAsync(Project project)
    {
        var compilation = (await project.GetCompilationAsync())!;
        return await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new QueryOperatorAfterMaterializationAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }

    private static async Task<List<CodeAction>> GetFixesAsync(Project project, Diagnostic diagnostic)
    {
        var actions = new List<CodeAction>();
        var document = project.GetDocument(diagnostic.Location.SourceTree)!;
        await new QueryOperatorAfterMaterializationCodeFixProvider().RegisterCodeFixesAsync(
            new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), CancellationToken.None));
        return actions;
    }

    [Fact]
    public async Task Statement_lambda_is_reported_without_a_fix()
    {
        await Verify.VerifyNoCodeFixAsync(Code("""
                IEnumerable<Order> Open(IQueryable<Order> orders) => orders.{|WRD1001:ToList().Where(o => { return o.IsOpen; })|};
            """));
    }

    // Not reported

    [Fact]
    public async Task In_memory_list_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                IEnumerable<Order> Open(List<Order> orders) => orders.ToList().Where(o => o.IsOpen);
            """));
    }

    [Fact]
    public async Task Operator_before_materializer_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                List<Order> Open(IQueryable<Order> orders) => orders.Where(o => o.IsOpen).ToList();
            """));
    }

    [Fact]
    public async Task AsEnumerable_is_not_reported()
    {
        // AsEnumerable is the documented way to switch to in-memory evaluation on purpose.
        await Verify.VerifyAnalyzerAsync(Code("""
                IEnumerable<Order> Open(IQueryable<Order> orders) => orders.AsEnumerable().Where(o => o.IsOpen);
            """));
    }

    [Fact]
    public async Task Projection_after_materializer_is_not_reported()
    {
        // Select often calls code the database cannot translate, so it is left alone.
        await Verify.VerifyAnalyzerAsync(Code("""
                IEnumerable<string> Labels(IQueryable<Order> orders) => orders.ToList().Select(o => o.Id.ToString("D6"));
            """));
    }

    [Fact]
    public async Task Materializer_stored_in_a_variable_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                int Count(IQueryable<Order> orders)
                {
                    var all = orders.ToList();
                    return all.Count(o => o.IsOpen);
                }
            """));
    }

    [Fact]
    public void Analyzer_reports_only_its_own_rule()
    {
        var analyzer = new QueryOperatorAfterMaterializationAnalyzer();

        var descriptor = Assert.Single(analyzer.SupportedDiagnostics);
        Assert.Equal(DiagnosticIds.QueryOperatorAfterMaterialization, descriptor.Id);
        Assert.EndsWith("/docs/rules/WRD1001.md", descriptor.HelpLinkUri);
    }
}
