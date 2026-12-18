using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Http;

/// <summary>
/// WRD2004: reports an <c>HttpClient</c> kept in a static field or property without a
/// <c>SocketsHttpHandler</c> whose <c>PooledConnectionLifetime</c> is set, so its connections never close and it never
/// sees DNS changes.
/// </summary>
/// <example>
/// <code>
/// static readonly HttpClient Client = new();                                       // reported
/// static readonly HttpClient Client = new(new HttpClientHandler());                // reported
/// static readonly HttpClient Client = new(new SocketsHttpHandler
/// {
///     PooledConnectionLifetime = TimeSpan.FromMinutes(2),
/// });                                                                              // not reported
/// </code>
/// </example>
/// <remarks>
/// Reported only where SocketsHttpHandler exists (.NET Core 2.1 and later). A client built from a handler held in a
/// variable or field is not reported, since the handler may be configured elsewhere.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StaticHttpClientIgnoresDnsAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.StaticHttpClientIgnoresDns);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var compilation = compilationContext.Compilation;
            var httpClient = compilation.GetTypeByMetadataName("System.Net.Http.HttpClient");
            var socketsHandler = compilation.GetTypeByMetadataName("System.Net.Http.SocketsHttpHandler");
            var clientHandler = compilation.GetTypeByMetadataName("System.Net.Http.HttpClientHandler");
            if (httpClient is null || socketsHandler is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeCreation(operationContext, httpClient, socketsHandler, clientHandler),
                OperationKind.ObjectCreation);
        });
    }

    private static void AnalyzeCreation(
        OperationAnalysisContext context,
        INamedTypeSymbol httpClient,
        INamedTypeSymbol socketsHandler,
        INamedTypeSymbol? clientHandler)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (!SymbolEqualityComparer.Default.Equals(creation.Type, httpClient)
            || !IsStoredInStaticMember(creation)
            || !HandlerKeepsConnectionsForever(creation, socketsHandler, clientHandler))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.StaticHttpClientIgnoresDns,
            creation.Syntax.GetLocation()));
    }

    /// <summary><c>static HttpClient Client = new();</c>, or an assignment to a static field or property.</summary>
    private static bool IsStoredInStaticMember(IObjectCreationOperation creation)
    {
        var parent = creation.Parent;
        while (parent is IConversionOperation { IsImplicit: true })
        {
            parent = parent.Parent;
        }

        return parent switch
        {
            IFieldInitializerOperation field => field.InitializedFields.Any(f => f.IsStatic),
            IPropertyInitializerOperation property => property.InitializedProperties.Any(p => p.IsStatic),
            IAssignmentOperation { Target: IFieldReferenceOperation { Field.IsStatic: true } } => true,
            IAssignmentOperation { Target: IPropertyReferenceOperation { Property.IsStatic: true } } => true,
            _ => false,
        };
    }

    /// <summary>
    /// True for the default handler, a new HttpClientHandler (which has no connection lifetime setting), and a new
    /// SocketsHttpHandler that does not set PooledConnectionLifetime.
    /// </summary>
    private static bool HandlerKeepsConnectionsForever(IObjectCreationOperation creation, INamedTypeSymbol socketsHandler, INamedTypeSymbol? clientHandler)
    {
        var handlerArgument = creation.Arguments.FirstOrDefault(argument => argument.Parameter?.Name == "handler");
        if (handlerArgument is null)
        {
            return true;
        }

        if (handlerArgument.Value.SkipImplicitConversions() is not IObjectCreationOperation handler)
        {
            return false;
        }

        if (SymbolEqualityComparer.Default.Equals(handler.Type, clientHandler))
        {
            return true;
        }

        return SymbolEqualityComparer.Default.Equals(handler.Type, socketsHandler)
            && handler.Initializer?.Initializers
                .OfType<ISimpleAssignmentOperation>()
                .Any(assignment => assignment.Target is IPropertyReferenceOperation { Property.Name: "PooledConnectionLifetime" }) != true;
    }
}
