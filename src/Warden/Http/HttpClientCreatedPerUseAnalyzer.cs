using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Warden.Internal;

namespace Warden.Http;

/// <summary>
/// WRD1005: reports an <c>HttpClient</c> created in a <c>using</c>, so it is created and disposed for each use.
/// </summary>
/// <example>
/// <code>
/// using var client = new HttpClient();                  // reported
/// using (var client = new HttpClient(handler)) { }      // reported
/// using var client = new HttpClient(shared, disposeHandler: false);   // not reported: the handler and its connections live on
/// </code>
/// </example>
/// <remarks>
/// Only a client in a <c>using</c> is reported: that is the clear sign it is thrown away after one use. A client in
/// the program's entry point (<c>Main</c> or top-level statements) is not reported, since it lives as long as the program.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HttpClientCreatedPerUseAnalyzer : DiagnosticAnalyzer
{
    private const string HttpClientTypeName = "System.Net.Http.HttpClient";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(DiagnosticDescriptors.HttpClientCreatedPerUse);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var compilation = compilationContext.Compilation;
            var httpClientType = compilation.GetTypeByMetadataName(HttpClientTypeName);
            if (httpClientType is null)
            {
                return;
            }

            var entryPoint = compilation.GetEntryPoint(compilationContext.CancellationToken);

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzeCreation(operationContext, httpClientType, entryPoint),
                OperationKind.ObjectCreation);
        });
    }

    private static void AnalyzeCreation(OperationAnalysisContext context, INamedTypeSymbol httpClientType, IMethodSymbol? entryPoint)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (!SymbolEqualityComparer.Default.Equals(creation.Type, httpClientType)
            || KeepsHandlerAlive(creation)
            || !IsDisposedAfterUse(creation)
            || SymbolEqualityComparer.Default.Equals(context.ContainingSymbol, entryPoint))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.HttpClientCreatedPerUse,
            creation.Syntax.GetLocation()));
    }

    /// <summary><c>new HttpClient(handler, disposeHandler: false)</c>: disposing the client leaves the shared handler's connections open.</summary>
    private static bool KeepsHandlerAlive(IObjectCreationOperation creation) =>
        creation.Arguments.Any(argument =>
            argument.Parameter?.Name == "disposeHandler"
            && argument.Value.ConstantValue is { HasValue: true, Value: false });

    /// <summary>True for <c>using var client = new HttpClient();</c> and <c>using (var client = new HttpClient())</c>.</summary>
    private static bool IsDisposedAfterUse(IObjectCreationOperation creation)
    {
        IOperation? parent = creation.Parent;
        while (parent is IConversionOperation { IsImplicit: true })
        {
            parent = parent.Parent;
        }

        if (parent is IUsingOperation)
        {
            return true;   // using (new HttpClient()) { }
        }

        return parent is IVariableInitializerOperation
        {
            Parent: IVariableDeclaratorOperation
            {
                Parent: IVariableDeclarationOperation
                {
                    Parent: IVariableDeclarationGroupOperation { Parent: IUsingOperation or IUsingDeclarationOperation },
                },
            },
        };
    }
}
