using System.Collections.Immutable;

namespace Warden.Linq;

/// <summary>
/// Method names the LINQ rules recognize. Shared by the analyzers and the code fixes.
/// </summary>
internal static class LinqFacts
{
    /// <summary><c>System.Linq.Enumerable</c> methods that run a query and load all of its rows.</summary>
    public static readonly ImmutableHashSet<string> Materializers = ImmutableHashSet.Create(
        "ToList",
        "ToArray",
        "ToHashSet");

    /// <summary>
    /// Async methods (Entity Framework Core and others) that run an <c>IQueryable</c> and load all of its rows.
    /// </summary>
    public static readonly ImmutableHashSet<string> AsyncMaterializers = ImmutableHashSet.Create(
        "ToListAsync",
        "ToArrayAsync",
        "ToHashSetAsync");

    /// <summary>
    /// Operators that return a smaller sequence. After the fix, the query still has to be loaded,
    /// so the materializer moves after the operator: <c>q.ToList().Where(p)</c> becomes <c>q.Where(p).ToList()</c>.
    /// </summary>
    public static readonly ImmutableHashSet<string> SequenceOperators = ImmutableHashSet.Create(
        "Where",
        "Skip",
        "Take");

    /// <summary>
    /// Operators that return a single value. After the fix, nothing needs loading:
    /// <c>q.ToList().Count(p)</c> becomes <c>q.Count(p)</c>.
    /// </summary>
    public static readonly ImmutableHashSet<string> ScalarOperators = ImmutableHashSet.Create(
        "Any",
        "All",
        "Count",
        "LongCount",
        "First",
        "FirstOrDefault",
        "Single",
        "SingleOrDefault",
        "Last",
        "LastOrDefault",
        "Sum",
        "Min",
        "Max",
        "Average");

    /// <summary>Queryable operators that run the query and return one value.</summary>
    public static readonly ImmutableHashSet<string> ExecutingQueryableOperators = ImmutableHashSet.Create(
        "Any",
        "All",
        "Count",
        "LongCount",
        "First",
        "FirstOrDefault",
        "Single",
        "SingleOrDefault",
        "Last",
        "LastOrDefault",
        "Sum",
        "Min",
        "Max",
        "MinBy",
        "MaxBy",
        "Average",
        "Contains",
        "ElementAt",
        "ElementAtOrDefault",
        "Aggregate");

    /// <summary><c>System.Linq.Enumerable</c> methods that run a query and load all of its rows into a collection.</summary>
    public static readonly ImmutableHashSet<string> CollectionLoaders = ImmutableHashSet.Create(
        "ToList",
        "ToArray",
        "ToHashSet",
        "ToDictionary",
        "ToLookup");

    /// <summary>
    /// Entity Framework Core methods on a <c>DbSet</c> or <c>IQueryable</c> that go to the database.
    /// Their async versions (name + "Async") count too.
    /// </summary>
    public static readonly ImmutableHashSet<string> ProviderQueryMethods = ImmutableHashSet.Create(
        "Find",
        "Load",
        "ForEach",
        "ExecuteDelete",
        "ExecuteUpdate");

    public static bool IsReducingOperator(string name) =>
        SequenceOperators.Contains(name) || ScalarOperators.Contains(name);
}
