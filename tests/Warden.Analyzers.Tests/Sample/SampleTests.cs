using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Warden.Linq;
using Xunit;

namespace Warden.Tests.Sample;

/// <summary>
/// Checks samples/Warden.Sample against the real libraries. The unit tests use stubs of EF Core, Dapper and
/// ASP.NET Core; these tests prove the rules also recognize the real types.
/// </summary>
public class SampleTests
{
    [Fact]
    public void Sample_compiles_without_errors()
    {
        var errors = SampleProject.CreateCompilation()
            .GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(SampleProject.Describe)
            .ToList();

        Assert.True(errors.Count == 0, "The sample does not compile:\n" + string.Join("\n", errors));
    }

    [Fact]
    public async Task Every_marked_line_gets_its_warning_and_no_other_line_does()
    {
        var diagnostics = await SampleProject.CreateCompilation()
            .WithAnalyzers(SampleProject.AllAnalyzers())
            .GetAnalyzerDiagnosticsAsync();

        var actual = diagnostics
            .Select(d => (File: Path.GetFileName(d.Location.GetLineSpan().Path), Line: d.Location.GetLineSpan().StartLinePosition.Line + 1, d.Id))
            .ToHashSet();
        var expected = SampleProject.ReadExpectations()
            .Select(e => (e.File, e.Line, e.Id))
            .ToHashSet();

        var missing = expected.Except(actual).OrderBy(e => e.File).ThenBy(e => e.Line).ToList();
        var unexpected = diagnostics
            .Where(d => !expected.Contains((Path.GetFileName(d.Location.GetLineSpan().Path), d.Location.GetLineSpan().StartLinePosition.Line + 1, d.Id)))
            .Select(SampleProject.Describe)
            .ToList();

        Assert.True(
            missing.Count == 0 && unexpected.Count == 0,
            "Missing warnings:\n  " + string.Join("\n  ", missing)
            + "\nUnexpected warnings:\n  " + string.Join("\n  ", unexpected));
    }

    [Fact]
    public void Sample_shows_every_rule()
    {
        var shown = SampleProject.ReadExpectations().Select(e => e.Id).ToHashSet();
        var notShown = SampleProject.AllAnalyzers()
            .SelectMany(a => a.SupportedDiagnostics)
            .Select(d => d.Id)
            .Where(id => !shown.Contains(id))
            .ToList();

        Assert.True(notShown.Count == 0, "Rules with no example in the sample: " + string.Join(", ", notShown));
    }

    /// <summary>
    /// Applies the WRD1001 fix to the sample until none is left, the way "Fix all" would, then checks that the
    /// result compiles and that only the cases marked "(no fix)" are still reported.
    /// </summary>
    [Fact]
    public async Task WRD1001_fix_applies_to_every_fixable_case_and_the_result_compiles()
    {
        var analyzer = new QueryOperatorAfterMaterializationAnalyzer();
        var codeFix = new QueryOperatorAfterMaterializationCodeFixProvider();
        var project = CreateProject();
        var withoutFix = new HashSet<string>();
        var applied = 0;

        for (var pass = 0; pass < 50; pass++)
        {
            var diagnostics = await GetDiagnosticsAsync(project, analyzer);
            var next = await FindFixAsync(project, diagnostics, codeFix, withoutFix);
            if (next is null)
            {
                break;
            }

            var operations = await next.GetOperationsAsync(CancellationToken.None);
            project = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetProject(project.Id)!;
            applied++;
        }

        var expectations = SampleProject.ReadExpectations().Where(e => e.Id == DiagnosticIds.QueryOperatorAfterMaterialization).ToList();
        var remaining = await GetDiagnosticsAsync(project, analyzer);
        var compilation = (await project.GetCompilationAsync())!;
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(SampleProject.Describe).ToList();

        Assert.True(errors.Count == 0, "The fixed sample does not compile:\n" + string.Join("\n", errors));

        // Paging needs two fixes, Skip then Take, so fixes applied can exceed the markers.
        Assert.True(applied >= expectations.Count(e => !e.NoFix), $"Only {applied} fixes were applied.");
        Assert.Equal(expectations.Count(e => e.NoFix), remaining.Length);
        foreach (var diagnostic in remaining)
        {
            var line = diagnostic.Location.SourceTree!.GetText().Lines[diagnostic.Location.GetLineSpan().StartLinePosition.Line].ToString();
            Assert.Contains("(no fix)", line);
        }

        var fixedText = (await project.Documents.Single(d => d.Name == "Wrd1001QueryOperatorAfterMaterialization.cs").GetTextAsync()).ToString();
        Assert.Contains("db.Orders.Where(o => o.IsOpen).ToList(); // expect: WRD1001", fixedText);
        Assert.Contains("db.Orders.Any(o => o.Total > 100m); // expect: WRD1001", fixedText);
        Assert.Contains("db.Orders.Count(o => o.IsOpen); // expect: WRD1001", fixedText);
        Assert.Contains("(await db.Orders.Where(o => o.CustomerId == customerId).ToListAsync());", fixedText);
        Assert.Contains("(await db.Orders.Where(o => o.IsOpen).ToListAsync().ConfigureAwait(false));", fixedText);
    }

    private static Project CreateProject()
    {
        var workspace = new AdhocWorkspace();
        var projectId = ProjectId.CreateNewId();
        var solution = workspace.CurrentSolution.AddProject(ProjectInfo.Create(
            projectId,
            VersionStamp.Create(),
            "Warden.Sample",
            "Warden.Sample",
            LanguageNames.CSharp,
            compilationOptions: SampleProject.CompilationOptions,
            parseOptions: SampleProject.ParseOptions,
            metadataReferences: SampleProject.References));

        foreach (var path in SampleProject.SourceFiles)
        {
            solution = solution.AddDocument(DocumentId.CreateNewId(projectId), Path.GetFileName(path), SourceText.From(File.ReadAllText(path)), filePath: path);
        }

        return solution.GetProject(projectId)!;
    }

    private static async Task<ImmutableArray<Diagnostic>> GetDiagnosticsAsync(Project project, DiagnosticAnalyzer analyzer)
    {
        var compilation = (await project.GetCompilationAsync())!;
        return await compilation.WithAnalyzers(ImmutableArray.Create(analyzer)).GetAnalyzerDiagnosticsAsync();
    }

    /// <summary>The first fix offered for a diagnostic not yet known to have none.</summary>
    private static async Task<CodeAction?> FindFixAsync(
        Project project,
        ImmutableArray<Diagnostic> diagnostics,
        CodeFixProvider codeFix,
        HashSet<string> withoutFix)
    {
        foreach (var diagnostic in diagnostics.OrderBy(d => d.Location.SourceTree!.FilePath).ThenBy(d => d.Location.SourceSpan.Start))
        {
            var key = SampleProject.Describe(diagnostic);
            if (withoutFix.Contains(key))
            {
                continue;
            }

            var document = project.GetDocument(diagnostic.Location.SourceTree)!;
            var actions = new List<CodeAction>();
            await codeFix.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), CancellationToken.None));
            if (actions.Count > 0)
            {
                return actions[0];
            }

            withoutFix.Add(key);
        }

        return null;
    }
}
