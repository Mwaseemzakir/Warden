using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Warden.Internal;

/// <summary>Helpers for recognizing ASP.NET Core endpoints and the values they receive from the request.</summary>
internal static class AspNetCoreFacts
{
    private const string ControllerBaseName = "Microsoft.AspNetCore.Mvc.ControllerBase";
    private const string PageModelName = "Microsoft.AspNetCore.Mvc.RazorPages.PageModel";

    /// <summary>True when <paramref name="type"/> is an MVC controller or a Razor Pages page model.</summary>
    public static bool IsControllerOrPageModel(ITypeSymbol? type) =>
        InheritsFrom(type, ControllerBaseName) || InheritsFrom(type, PageModelName);

    /// <summary>
    /// True when <paramref name="parameter"/> is filled from the request by model binding: a parameter of a controller
    /// action, a Razor Pages handler, or a minimal API handler, that is not injected from services.
    /// </summary>
    public static bool IsBoundFromRequest(IParameterSymbol parameter, IOperation reference)
    {
        if (parameter.GetAttributes().Any(attribute => attribute.AttributeClass?.Name is "FromServicesAttribute" or "FromKeyedServicesAttribute"))
        {
            return false;
        }

        if (parameter.ContainingSymbol is not IMethodSymbol method)
        {
            return false;
        }

        if (method.MethodKind == MethodKind.AnonymousFunction)
        {
            return IsMinimalApiHandler(reference, method);
        }

        return IsAction(method);
    }

    /// <summary>A public instance method of a controller, or an On... handler of a Razor Pages page model.</summary>
    public static bool IsAction(IMethodSymbol method)
    {
        if (method.MethodKind != MethodKind.Ordinary
            || method.IsStatic
            || method.DeclaredAccessibility != Accessibility.Public
            || method.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == "NonActionAttribute"))
        {
            return false;
        }

        if (InheritsFrom(method.ContainingType, ControllerBaseName))
        {
            return true;
        }

        return InheritsFrom(method.ContainingType, PageModelName)
            && method.Name.StartsWith("On", StringComparison.Ordinal);
    }

    /// <summary>
    /// True when <paramref name="property"/> is filled from the request: a <c>[BindProperty]</c> property, or any
    /// public property of a page model or controller marked <c>[BindProperties]</c>.
    /// </summary>
    public static bool IsBoundFromRequest(IPropertySymbol property) =>
        property.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == "BindPropertyAttribute")
        || (property.DeclaredAccessibility == Accessibility.Public
            && property.SetMethod is not null
            && property.ContainingType.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == "BindPropertiesAttribute"));

    /// <summary>
    /// True when <paramref name="value"/> comes straight from the request: a bound parameter, <c>Request.Query["x"]</c>,
    /// <c>Request.Form["x"]</c> or <c>Request.Headers["x"]</c>, possibly through <c>ToString()</c>.
    /// </summary>
    public static bool IsRequestValue(IOperation value, out string description)
    {
        var operation = value.SkipImplicitConversions();
        if (operation is IInvocationOperation { TargetMethod.Name: "ToString", Arguments.Length: 0, Instance: { } instance })
        {
            operation = instance.SkipImplicitConversions();
        }

        description = operation.Syntax.ToString();
        switch (operation)
        {
            case IParameterReferenceOperation reference:
                return reference.Parameter.Type.SpecialType == SpecialType.System_String
                    && IsBoundFromRequest(reference.Parameter, reference);

            case IPropertyReferenceOperation { Property.IsIndexer: true } indexer:
                return indexer.Property.ContainingType.IsInNamespace("Microsoft.AspNetCore.Http")
                    && indexer.Property.ContainingType.Name is "IQueryCollection" or "IFormCollection" or "IHeaderDictionary";

            case IPropertyReferenceOperation property:
                return property.Property.Type.SpecialType == SpecialType.System_String
                    && IsBoundFromRequest(property.Property);

            default:
                return false;
        }
    }

    /// <summary>A lambda passed as the handler of <c>app.MapGet</c>, <c>MapPost</c> and the other Map methods.</summary>
    private static bool IsMinimalApiHandler(IOperation reference, IMethodSymbol lambda)
    {
        for (var parent = reference.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is IAnonymousFunctionOperation function && SymbolEqualityComparer.Default.Equals(function.Symbol, lambda))
            {
                var outer = function.Parent;
                while (outer is IDelegateCreationOperation or IConversionOperation)
                {
                    outer = outer.Parent;
                }

                return outer is IArgumentOperation { Parent: IInvocationOperation map }
                    && map.TargetMethod.Name.StartsWith("Map", StringComparison.Ordinal)
                    && map.TargetMethod.ContainingType.IsInNamespace("Microsoft.AspNetCore");
            }
        }

        return false;
    }

    private static bool InheritsFrom(ITypeSymbol? type, string fullName)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() == fullName)
            {
                return true;
            }
        }

        return false;
    }
}
