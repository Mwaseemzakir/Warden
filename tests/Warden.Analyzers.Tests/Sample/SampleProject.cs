using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Warden.Tests.Sample;

/// <summary>
/// Loads samples/Warden.Sample as a compilation against the real libraries it uses (EF Core, Dapper, SqlClient,
/// ASP.NET Core, JWT). The test project references the sample, so those assemblies are in the test host.
/// </summary>
internal static class SampleProject
{
    /// <summary>Matches <c>// expect: WRD1001</c> and <c>// expect: WRD1001 (no fix)</c>.</summary>
    private static readonly Regex ExpectMarker = new(@"//\s*expect:\s*(?<id>WRD\d{4})(?<noFix>\s*\(no fix\))?", RegexOptions.Compiled);

    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    public static string Directory { get; } = Path.Combine(RepositoryRoot, "samples", "Warden.Sample");

    public static CSharpParseOptions ParseOptions { get; } = new(LanguageVersion.Latest);

    public static CSharpCompilationOptions CompilationOptions { get; } = new(
        OutputKind.ConsoleApplication,
        nullableContextOptions: NullableContextOptions.Enable);

    public static ImmutableArray<MetadataReference> References { get; } = LoadReferences();

    public static IEnumerable<string> SourceFiles =>
        System.IO.Directory.EnumerateFiles(Directory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .OrderBy(path => path, StringComparer.Ordinal);

    public static CSharpCompilation CreateCompilation()
    {
        var trees = SourceFiles.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), ParseOptions, path));
        return CSharpCompilation.Create("Warden.Sample", trees, References, CompilationOptions);
    }

    /// <summary>Every <c>// expect:</c> marker in the sample.</summary>
    public static IReadOnlyList<Expectation> ReadExpectations()
    {
        var expectations = new List<Expectation>();
        foreach (var path in SourceFiles)
        {
            var lines = File.ReadAllLines(path);
            for (var i = 0; i < lines.Length; i++)
            {
                var match = ExpectMarker.Match(lines[i]);
                if (match.Success)
                {
                    expectations.Add(new Expectation(Path.GetFileName(path), i + 1, match.Groups["id"].Value, match.Groups["noFix"].Success));
                }
            }
        }

        return expectations;
    }

    /// <summary>One instance of every analyzer in the Warden assembly.</summary>
    public static ImmutableArray<DiagnosticAnalyzer> AllAnalyzers() =>
        typeof(DiagnosticIds).Assembly.GetTypes()
            .Where(type => !type.IsAbstract
                && typeof(DiagnosticAnalyzer).IsAssignableFrom(type)
                && type.IsDefined(typeof(DiagnosticAnalyzerAttribute), inherit: false))
            .Select(type => (DiagnosticAnalyzer)Activator.CreateInstance(type)!)
            .ToImmutableArray();

    public static string Describe(Diagnostic diagnostic)
    {
        var span = diagnostic.Location.GetLineSpan();
        return $"{Path.GetFileName(span.Path)}({span.StartLinePosition.Line + 1}): {diagnostic.Id} {diagnostic.GetMessage()}";
    }

    private static ImmutableArray<MetadataReference> LoadReferences()
    {
        // The test host's trusted platform assemblies: the .NET and ASP.NET Core frameworks plus every package the
        // sample references. The sample's own assembly is left out, since its source is compiled here.
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        return paths
            .Where(path => !string.Equals(Path.GetFileNameWithoutExtension(path), "Warden.Sample", StringComparison.OrdinalIgnoreCase))
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToImmutableArray();
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Warden.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Warden.sln not found above " + AppContext.BaseDirectory);
    }
}

/// <summary>A <c>// expect: WRDxxxx</c> marker: the warning that line must get.</summary>
internal sealed record Expectation(string File, int Line, string Id, bool NoFix)
{
    public override string ToString() => $"{File}({Line}): {Id}{(NoFix ? " (no fix)" : string.Empty)}";
}
