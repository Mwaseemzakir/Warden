using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.CertificateValidationDisabledAnalyzer>;

namespace Warden.Tests.Security;

public class CertificateValidationDisabledTests
{
    private static string Code(string body) => $$"""
        using System.Net;
        using System.Net.Http;
        using System.Net.Security;

        class Clients
        {
        {{body}}
        }
        """;

    // Reported

    [Fact]
    public async Task Callback_returning_true_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                HttpClientHandler Create() => new HttpClientHandler
                {
                    {|WRD5004:ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true|},
                };
            """));
    }

    [Fact]
    public async Task DangerousAcceptAnyServerCertificateValidator_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                void Configure(HttpClientHandler handler)
                {
                    {|WRD5004:handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator|};
                }
            """));
    }

    [Fact]
    public async Task SocketsHttpHandler_ssl_options_are_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                void Configure(SocketsHttpHandler handler)
                {
                    {|WRD5004:handler.SslOptions.RemoteCertificateValidationCallback = (sender, cert, chain, errors) => { return true; }|};
                }
            """));
    }

    [Fact]
    public async Task ServicePointManager_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                #pragma warning disable SYSLIB0014
                void Configure()
                {
                    {|WRD5004:ServicePointManager.ServerCertificateValidationCallback += (sender, cert, chain, errors) => true|};
                }
            """));
    }

    [Fact]
    public async Task Anonymous_method_returning_true_is_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                SslClientAuthenticationOptions Create() => new SslClientAuthenticationOptions
                {
                    {|WRD5004:RemoteCertificateValidationCallback = delegate { return true; }|},
                };
            """));
    }

    // Not reported

    [Fact]
    public async Task Callback_that_checks_errors_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                HttpClientHandler Create() => new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => errors == SslPolicyErrors.None,
                };
            """));
    }

    [Fact]
    public async Task Callback_returning_false_is_not_reported()
    {
        await Verify.VerifyAnalyzerAsync(Code("""
                HttpClientHandler Create() => new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => false,
                };
            """));
    }
}
