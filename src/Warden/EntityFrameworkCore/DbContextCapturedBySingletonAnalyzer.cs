using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.EntityFrameworkCore;

/// <summary>
/// WRD2002: reports a service registered as a singleton, or a hosted service, whose constructor takes a
/// <c>DbContext</c>: one scoped context is then kept forever and shared by every request.
/// </summary>
/// <example>
/// <code>
/// services.AddSingleton&lt;IPriceCache, PriceCache&gt;();       // reported when PriceCache(ShopContext db)
/// services.AddHostedService&lt;OrderCleanup&gt;();               // reported when OrderCleanup(ShopContext db)
/// services.AddScoped&lt;IPriceCache, PriceCache&gt;();          // not reported
/// </code>
/// </example>
/// <remarks>
/// Only direct dependencies are checked: a singleton that takes a scoped repository which takes the context is not
/// reported. A registration with a factory or an instance is not reported, since the constructor is not used. When a
/// type has several public constructors, it is reported only if every one of them takes a DbContext.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DbContextCapturedBySingletonAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.DbContextCapturedBySingleton);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var facts = EntityFrameworkFacts.Create(compilationContext.Compilation);
            if (facts is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeInvocation(operationContext, facts),
                OperationKind.Invocation);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, EntityFrameworkFacts facts)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod;
        if (method.Name is not ("AddSingleton" or "TryAddSingleton" or "AddHostedService")
            || !method.ContainingType.IsInNamespace("Microsoft.Extensions.DependencyInjection")
            || GetImplementationType(call) is not { TypeKind: TypeKind.Class, IsAbstract: false } implementation)
        {
            return;
        }

        var constructors = implementation.InstanceConstructors
            .Where(constructor => constructor.DeclaredAccessibility == Accessibility.Public)
            .ToList();
        if (constructors.Count == 0)
        {
            return;
        }

        ITypeSymbol? captured = null;
        foreach (var constructor in constructors)
        {
            var dbContextType = constructor.Parameters.FirstOrDefault(parameter => facts.IsDbContext(parameter.Type))?.Type;
            if (dbContextType is null)
            {
                return;   // DI can use a constructor without a context.
            }

            captured ??= dbContextType;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.DbContextCapturedBySingleton,
            call.GetMethodNameLocation(),
            implementation.Name,
            captured!.Name));
    }

    /// <summary>
    /// The type the container creates: <c>TImplementation</c> in <c>AddSingleton&lt;TService, TImplementation&gt;()</c>,
    /// <c>T</c> in <c>AddSingleton&lt;T&gt;()</c> and <c>AddHostedService&lt;T&gt;()</c>, or the last <c>typeof</c> argument.
    /// Null when the registration uses a factory or an instance.
    /// </summary>
    private static INamedTypeSymbol? GetImplementationType(IInvocationOperation call)
    {
        var method = call.TargetMethod;
        var arguments = call.Arguments
            .Where(argument => argument.Parameter is { } parameter && parameter.Ordinal >= (method.IsExtensionMethod ? 1 : 0))
            .Where(argument => argument.ArgumentKind != ArgumentKind.DefaultValue)
            .ToList();

        if (method.IsGenericMethod)
        {
            return arguments.Count == 0 ? method.TypeArguments[method.TypeArguments.Length - 1] as INamedTypeSymbol : null;
        }

        if (arguments.Count > 0 && arguments.All(argument => argument.Value.SkipImplicitConversions() is ITypeOfOperation))
        {
            return ((ITypeOfOperation)arguments[arguments.Count - 1].Value.SkipImplicitConversions()).TypeOperand as INamedTypeSymbol;
        }

        return null;
    }
}
