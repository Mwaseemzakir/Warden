using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Warden.Tests.Sample;
using Xunit;

namespace Warden.Tests;

/// <summary>
/// Checks that every rule is complete, as CONTRIBUTING.md asks: an analyzer, a doc page, a README row, a release
/// tracking row and a help link that points at the doc page on the documentation site, which is built from docs/.
/// </summary>
public class RuleCatalogTests
{
    public static IEnumerable<object[]> Rules() =>
        typeof(DiagnosticIds).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => new object[] { (string)field.GetValue(null)! });

    private static readonly IReadOnlyDictionary<string, DiagnosticDescriptor> Descriptors =
        SampleProject.AllAnalyzers().SelectMany(a => a.SupportedDiagnostics).ToDictionary(d => d.Id);

    [Theory]
    [MemberData(nameof(Rules))]
    public void Rule_has_an_analyzer_with_a_working_help_link(string id)
    {
        Assert.True(Descriptors.TryGetValue(id, out var descriptor), $"No analyzer reports {id}.");
        Assert.Equal($"https://mwaseemzakir.github.io/Warden/rules/{id}", descriptor!.HelpLinkUri);
        Assert.True(descriptor.IsEnabledByDefault);
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void Rule_has_a_doc_page(string id)
    {
        var path = Path.Combine(SampleProject.RepositoryRoot, "docs", "rules", id + ".md");
        Assert.True(File.Exists(path), $"Missing {path}");
        Assert.StartsWith($"# {id}: {Descriptors[id].Title}", File.ReadAllText(path));
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void Rule_is_listed_in_the_README(string id)
    {
        var readme = File.ReadAllText(Path.Combine(SampleProject.RepositoryRoot, "README.md"));
        // Full URLs to the documentation site: nuget.org shows this README as the package page, where relative links do not work.
        Assert.Contains($"[{id}](https://mwaseemzakir.github.io/Warden/rules/{id})", readme);
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void Rule_is_in_release_tracking_with_its_category_and_severity(string id)
    {
        var folder = Path.Combine(SampleProject.RepositoryRoot, "src", "Warden");
        var tracking = File.ReadAllText(Path.Combine(folder, "AnalyzerReleases.Shipped.md"))
            + File.ReadAllText(Path.Combine(folder, "AnalyzerReleases.Unshipped.md"));
        var descriptor = Descriptors[id];

        Assert.Contains($"{id} | {descriptor.Category} | {descriptor.DefaultSeverity} |", tracking);
    }

    /// <summary>The doc page's "Code fix" row, which the rules table on the site shows, matches the code fix providers.</summary>
    [Theory]
    [MemberData(nameof(Rules))]
    public void Rule_doc_page_says_whether_it_has_a_code_fix(string id)
    {
        var page = File.ReadAllText(Path.Combine(SampleProject.RepositoryRoot, "docs", "rules", id + ".md"));
        var expected = FixableIds.Contains(id) ? "| Code fix | Yes |" : "| Code fix | No |";
        Assert.Contains(expected, page);
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void Rule_is_a_suggestion_in_adopt_mode(string id)
    {
        var globalConfig = File.ReadAllText(Path.Combine(PackageBuildFolder, "Warden.Adopt.globalconfig"));
        Assert.Contains($"dotnet_diagnostic.{id}.severity = suggestion", globalConfig);
    }

    /// <summary>WardenSecurityAsErrors lists every security rule, and nothing else.</summary>
    [Theory]
    [MemberData(nameof(Rules))]
    public void Security_rule_fails_the_build_with_WardenSecurityAsErrors(string id)
    {
        var targets = File.ReadAllText(Path.Combine(PackageBuildFolder, "Warden.Analyzers.targets"));
        var warningsAsErrors = targets.Substring(targets.IndexOf("<WarningsAsErrors>", System.StringComparison.Ordinal));
        warningsAsErrors = warningsAsErrors.Substring(0, warningsAsErrors.IndexOf("</WarningsAsErrors>", System.StringComparison.Ordinal));
        var listed = warningsAsErrors.Split(';').Contains(id);

        Assert.Equal(Descriptors[id].Category == DiagnosticCategories.Security, listed);
    }

    private static string PackageBuildFolder => Path.Combine(SampleProject.RepositoryRoot, "src", "Warden.Analyzers", "build");

    private static readonly HashSet<string> FixableIds =
        typeof(Warden.Linq.QueryOperatorAfterMaterializationCodeFixProvider).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(Microsoft.CodeAnalysis.CodeFixes.CodeFixProvider).IsAssignableFrom(type))
            .SelectMany(type => ((Microsoft.CodeAnalysis.CodeFixes.CodeFixProvider)System.Activator.CreateInstance(type)!).FixableDiagnosticIds)
            .ToHashSet();
}
