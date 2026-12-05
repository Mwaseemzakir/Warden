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
}
