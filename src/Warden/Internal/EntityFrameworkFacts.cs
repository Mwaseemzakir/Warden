using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Warden.Internal;

/// <summary>Entity Framework Core types, resolved once per compilation, and helpers for reading queries.</summary>
internal sealed class EntityFrameworkFacts
{
    private EntityFrameworkFacts(INamedTypeSymbol dbContext, INamedTypeSymbol? dbSet)
    {
        DbContext = dbContext;
        DbSet = dbSet;
    }

    public INamedTypeSymbol DbContext { get; }

    public INamedTypeSymbol? DbSet { get; }

    /// <summary>The facts for <paramref name="compilation"/>, or null when it does not use Entity Framework Core.</summary>
    public static EntityFrameworkFacts? Create(Compilation compilation)
    {
        var dbContext = compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.DbContext");
        return dbContext is null
            ? null
            : new EntityFrameworkFacts(dbContext, compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.DbSet`1"));
    }

    public bool IsDbContext(ITypeSymbol? type) => type.IsOrInheritsFrom(DbContext);

    public bool IsDbSet(ITypeSymbol? type) => type.IsOrInheritsFrom(DbSet);

    /// <summary>
    /// True when <paramref name="operation"/> is a query that starts at a <c>DbSet</c>: <c>db.Orders</c>,
    /// <c>db.Orders.Where(...).OrderBy(...)</c>, <c>db.Set&lt;Order&gt;()</c>, or a local variable initialized with one.
    /// </summary>
    public bool IsQueryFromDbSet(IOperation? operation, bool followLocal = true)
    {
        var current = operation;
        while (current is not null)
        {
            current = current.SkipImplicitConversions();
            if (IsDbSet(current.Type))
            {
                return true;
            }

            switch (current)
            {
                case IInvocationOperation invocation:
                    current = invocation.GetReceiver();
                    continue;

                case ILocalReferenceOperation local when followLocal:
                    return IsQueryFromDbSet(local.GetLocalInitializer(), followLocal: false);

                case IAwaitOperation awaited:
                    current = awaited.Operation;
                    continue;

                default:
                    return false;
            }
        }

        return false;
    }

    /// <summary>
    /// The variable, parameter, field or property that holds the <c>DbContext</c> an operation runs on:
    /// <c>db</c> for <c>db.Orders.Where(...).ToListAsync()</c> and for <c>db.SaveChangesAsync()</c>.
    /// </summary>
    public ISymbol? GetContextSymbol(IOperation? operation)
    {
        var current = operation;
        while (current is not null)
        {
            current = current.SkipImplicitConversions();
            if (IsDbContext(current.Type))
            {
                return current switch
                {
                    ILocalReferenceOperation local => local.Local,
                    IParameterReferenceOperation parameter => parameter.Parameter,
                    IFieldReferenceOperation field => field.Field,
                    IPropertyReferenceOperation property => property.Property,
                    IInstanceReferenceOperation instance => instance.Type,
                    _ => null,
                };
            }

            current = current switch
            {
                IInvocationOperation invocation => invocation.GetReceiver(),
                IPropertyReferenceOperation property => property.Instance,
                IFieldReferenceOperation field => field.Instance,
                _ => null,
            };
        }

        return null;
    }

    /// <summary><c>SaveChanges</c> or <c>SaveChangesAsync</c> on a <c>DbContext</c>.</summary>
    public bool IsSaveChanges(IInvocationOperation invocation) =>
        invocation.TargetMethod.Name is "SaveChanges" or "SaveChangesAsync"
        && IsDbContext(invocation.TargetMethod.ContainingType);

    /// <summary>True when the compilation can call ExecuteUpdate and ExecuteDelete (Entity Framework Core 7 and later).</summary>
    public static bool HasBulkOperations(Compilation compilation) =>
        HasMethod(compilation, "Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions", "ExecuteDelete")
        || HasMethod(compilation, "Microsoft.EntityFrameworkCore.RelationalQueryableExtensions", "ExecuteDelete");

    private static bool HasMethod(Compilation compilation, string typeName, string methodName) =>
        compilation.GetTypeByMetadataName(typeName)?.GetMembers(methodName).Any() == true;
}
