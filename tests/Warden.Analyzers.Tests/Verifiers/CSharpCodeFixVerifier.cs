using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;

namespace Warden.Tests.Verifiers;

/// <summary>
/// Runs an analyzer and its code fix against C# source written in diagnostic markup:
/// <c>{|WRD1001:reported code|}</c> marks where a diagnostic is expected.
/// </summary>
public static class CSharpCodeFixVerifier<TAnalyzer, TCodeFix>
    where TAnalyzer : DiagnosticAnalyzer, new()
    where TCodeFix : CodeFixProvider, new()
{
    /// <summary>Checks that <paramref name="source"/> produces exactly the diagnostics its markup marks.</summary>
    public static Task VerifyAnalyzerAsync(string source)
    {
        var test = new Test { TestCode = source };
        return test.RunAsync();
    }

    /// <summary>Checks the diagnostics in <paramref name="source"/> and that the code fix turns it into <paramref name="fixedSource"/>.</summary>
    public static Task VerifyCodeFixAsync(string source, string fixedSource, int iterations = 1)
    {
        var test = new Test
        {
            TestCode = source,
            FixedCode = fixedSource,
            NumberOfIncrementalIterations = iterations,
            NumberOfFixAllIterations = iterations,
        };

        // Diagnostics marked in the fixed code are the ones the fix must leave behind.
        test.FixedState.MarkupHandling = MarkupMode.Allow;
        return test.RunAsync();
    }

    /// <summary>Checks the diagnostics in <paramref name="source"/> and that no code fix is offered for them.</summary>
    public static Task VerifyNoCodeFixAsync(string source)
    {
        var test = new Test
        {
            TestCode = source,
            FixedCode = source,
        };
        return test.RunAsync();
    }

    private sealed class Test : CSharpCodeFixTest<TAnalyzer, TCodeFix, DefaultVerifier>
    {
        public Test()
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80;
        }
    }
}
