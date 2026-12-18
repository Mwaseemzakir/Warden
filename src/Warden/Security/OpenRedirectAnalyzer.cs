using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Security;

/// <summary>
/// WRD5008: reports a redirect to a URL taken straight from the request, with no check that it stays on this site.
/// </summary>
/// <example>
/// <code>
/// public IActionResult Login(string returnUrl) =&gt; Redirect(returnUrl);           // reported
/// public IActionResult Login(string returnUrl) =&gt; LocalRedirect(returnUrl);      // not reported
/// if (Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);                      // not reported
/// </code>
/// </example>
/// <remarks>
/// The URL must be an action, Razor Pages handler or minimal API parameter, a [BindProperty] property, or
/// Request.Query, Request.Form or Request.Headers. Any condition that reads the parameter before the redirect counts as a
/// check, such as Url.IsLocalUrl, a comparison against an allow list or Uri.TryCreate.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OpenRedirectAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> RedirectMethods = ImmutableHashSet.Create(
        "Redirect",
        "RedirectPermanent",
        "RedirectPreserveMethod",
        "RedirectPermanentPreserveMethod");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.OpenRedirect);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        context.RegisterOperationAction(AnalyzeCreation, OperationKind.ObjectCreation);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod;
        if (!RedirectMethods.Contains(method.Name) || !IsRedirectApi(method.ContainingType))
        {
            return;
        }

        var url = call.Arguments.FirstOrDefault(argument => argument.Parameter?.Name is "url" or "location");
        if (url is not null && IsUncheckedRequestValue(url.Value, out var description))
        {
            Report(context, call.GetMethodNameLocation(), method.Name, description);
        }
    }

    /// <summary><c>new RedirectResult(returnUrl)</c>.</summary>
    private static void AnalyzeCreation(OperationAnalysisContext context)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (creation.Type is not { Name: "RedirectResult" } type
            || !type.IsInNamespace("Microsoft.AspNetCore.Mvc")
            || creation.Arguments.FirstOrDefault(argument => argument.Parameter?.Name == "url") is not { } url
            || !IsUncheckedRequestValue(url.Value, out var description))
        {
            return;
        }

        Report(context, creation.Syntax.GetLocation(), "RedirectResult", description);
    }

    /// <summary>ControllerBase, PageModel, Results, TypedResults and HttpResponse.</summary>
    private static bool IsRedirectApi(INamedTypeSymbol type) =>
        AspNetCoreFacts.IsControllerOrPageModel(type)
        || (type.IsInNamespace("Microsoft.AspNetCore.Http") && type.Name is "Results" or "TypedResults" or "HttpResponse");

    private static bool IsUncheckedRequestValue(IOperation value, out string description)
    {
        if (!AspNetCoreFacts.IsRequestValue(value, out description))
        {
            return false;
        }

        var source = value.SkipImplicitConversions();
        if (source is IInvocationOperation { TargetMethod.Name: "ToString", Instance: { } instance })
        {
            source = instance.SkipImplicitConversions();
        }

        return !IsChecked(source, value);
    }

    /// <summary>
    /// True when a condition in the same body reads the value before the redirect: <c>if (Url.IsLocalUrl(returnUrl))</c>,
    /// <c>allowed.Contains(returnUrl) ? ... : ...</c> or a switch on it.
    /// </summary>
    private static bool IsChecked(IOperation source, IOperation redirect)
    {
        var symbol = source.GetReferencedSymbol();
        var body = redirect.GetExecutableBody();
        foreach (var operation in body.DescendantsInSameBody())
        {
            var condition = operation switch
            {
                IConditionalOperation conditional => conditional.Condition,
                ISwitchOperation @switch => @switch.Value,
                ISwitchExpressionOperation switchExpression => switchExpression.Value,
                IWhileLoopOperation loop => loop.Condition,
                _ => null,
            };

            if (condition is null || condition.Syntax.SpanStart > redirect.Syntax.SpanStart)
            {
                continue;
            }

            var readsValue = condition.DescendantsAndSelf().Any(read =>
                (symbol is not null && SymbolEqualityComparer.Default.Equals(read.GetReferencedSymbol(), symbol))
                || read is IInvocationOperation { TargetMethod.Name: "IsLocalUrl" });
            if (readsValue)
            {
                return true;
            }
        }

        return false;
    }

    private static void Report(OperationAnalysisContext context, Location location, string api, string url) =>
        context.ReportDiagnostic(Diagnostic.Create(DiagnosticDescriptors.OpenRedirect, location, api, url));
}
