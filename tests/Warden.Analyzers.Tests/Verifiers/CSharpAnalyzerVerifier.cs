using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;

namespace Warden.Tests.Verifiers;

/// <summary>
/// Runs an analyzer against C# source written in diagnostic markup:
/// <c>{|WRD1001:reported code|}</c> marks where a diagnostic is expected.
/// </summary>
public static class CSharpAnalyzerVerifier<TAnalyzer>
    where TAnalyzer : DiagnosticAnalyzer, new()
{
    /// <summary>
    /// Checks that <paramref name="source"/> produces exactly the diagnostics its markup marks.
    /// <paramref name="stubs"/> are extra files, such as <see cref="Stubs"/>, that stand in for library types.
    /// </summary>
    public static Task VerifyAnalyzerAsync(string source, params string[] stubs)
    {
        // The code fix test type with an empty fix provider is a plain analyzer test.
        var test = new CSharpCodeFixTest<TAnalyzer, EmptyCodeFixProvider, DefaultVerifier>
        {
            TestCode = source,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };

        foreach (var stub in stubs)
        {
            test.TestState.Sources.Add(stub);
        }

        return test.RunAsync();
    }

    /// <summary>
    /// Like <see cref="VerifyAnalyzerAsync"/>, with <paramref name="editorConfig"/> lines, such as
    /// <c>warden.query_methods = IOrderRepository.GetById</c>, in an .editorconfig that applies to every file.
    /// </summary>
    public static Task VerifyAnalyzerWithOptionsAsync(string source, string editorConfig, params string[] stubs)
    {
        var test = new CSharpCodeFixTest<TAnalyzer, EmptyCodeFixProvider, DefaultVerifier>
        {
            TestCode = source,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };

        foreach (var stub in stubs)
        {
            test.TestState.Sources.Add(stub);
        }

        test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", "root = true\n\n[*]\n" + editorConfig + "\n"));
        return test.RunAsync();
    }
}
