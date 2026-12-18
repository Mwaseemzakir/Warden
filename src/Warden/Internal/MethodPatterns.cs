using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Warden.Internal;

/// <summary>
/// A list of methods named in <c>.editorconfig</c>, such as
/// <c>warden.query_methods = IOrderRepository.GetById, *Repository.Find*</c>.
/// </summary>
/// <remarks>
/// Each entry is <c>Method</c>, <c>Type.Method</c> or <c>Namespace.Type.Method</c>, separated by commas, semicolons,
/// <c>|</c> or spaces. <c>*</c> matches any characters. A type matches the method's own type, any base type, and any
/// interface it implements, so naming the interface covers every implementation.
/// </remarks>
internal sealed class MethodPatterns
{
    /// <summary>Methods that run a database query, for WRD1003.</summary>
    public const string QueryMethodsKey = "warden.query_methods";

    /// <summary>Methods whose string parameter is SQL, for WRD5001.</summary>
    public const string SqlMethodsKey = "warden.sql_methods";

    private static readonly ConcurrentDictionary<string, MethodPatterns> Cache = new(StringComparer.Ordinal);

    private static readonly MethodPatterns Empty = new(ImmutableArray<Pattern>.Empty);

    private readonly ImmutableArray<Pattern> patterns;

    private MethodPatterns(ImmutableArray<Pattern> patterns) => this.patterns = patterns;

    public bool IsEmpty => patterns.IsEmpty;

    /// <summary>The patterns set for <paramref name="key"/> in the options that apply to <paramref name="tree"/>.</summary>
    public static MethodPatterns Read(AnalyzerOptions options, SyntaxTree tree, string key)
    {
        if (!options.AnalyzerConfigOptionsProvider.GetOptions(tree).TryGetValue(key, out var value)
            || string.IsNullOrWhiteSpace(value))
        {
            return Empty;
        }

        return Cache.GetOrAdd(value, Parse);
    }

    public bool Matches(IMethodSymbol method)
    {
        if (patterns.IsEmpty)
        {
            return false;
        }

        method = method.ReducedFrom ?? method;
        foreach (var pattern in patterns)
        {
            if (!pattern.Method.IsMatch(method.Name))
            {
                continue;
            }

            if (pattern.Type is null || TypesOf(method.ContainingType).Any(type => pattern.Type.IsMatch(type.Name) || pattern.Type.IsMatch(type.ToDisplayString())))
            {
                return true;
            }
        }

        return false;
    }

    private static System.Collections.Generic.IEnumerable<INamedTypeSymbol> TypesOf(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            yield return current.OriginalDefinition;
        }

        foreach (var implemented in type.AllInterfaces)
        {
            yield return implemented.OriginalDefinition;
        }
    }

    private static MethodPatterns Parse(string value)
    {
        var entries = value
            .Split(new[] { ',', ';', '|', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => entry.Trim())
            .Where(entry => entry.Length > 0);

        var patterns = ImmutableArray.CreateBuilder<Pattern>();
        foreach (var entry in entries)
        {
            var dot = entry.LastIndexOf('.');
            patterns.Add(dot < 0
                ? new Pattern(null, Glob(entry))
                : new Pattern(Glob(entry.Substring(0, dot)), Glob(entry.Substring(dot + 1))));
        }

        return new MethodPatterns(patterns.ToImmutable());
    }

    private static Regex Glob(string text) =>
        new("^" + Regex.Escape(text).Replace("\\*", ".*") + "$", RegexOptions.CultureInvariant);

    private sealed class Pattern(Regex? type, Regex method)
    {
        public Regex? Type { get; } = type;

        public Regex Method { get; } = method;
    }
}
