using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5004: TLS certificate validation turned off. The callbacks are created but no request is sent.
/// </summary>
public static class Wrd5004CertificateValidationDisabled
{
    private const string PinnedThumbprint = "0000000000000000000000000000000000000000000000000000000000000000";

    // ---- Reported ----

    public static HttpClientHandler AlwaysTrue() => new()
    {
        ServerCertificateCustomValidationCallback = (message, certificate, chain, errors) => true, // expect: WRD5004
    };

    public static HttpClientHandler DangerousValidator()
    {
        var handler = new HttpClientHandler();
        handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator; // expect: WRD5004
        return handler;
    }

    public static SocketsHttpHandler SocketsHandler()
    {
        var handler = new SocketsHttpHandler();
        handler.SslOptions.RemoteCertificateValidationCallback = (sender, certificate, chain, errors) => { return true; }; // expect: WRD5004
        return handler;
    }

    public static SslClientAuthenticationOptions AnonymousMethod() => new()
    {
        RemoteCertificateValidationCallback = delegate { return true; }, // expect: WRD5004
    };

#pragma warning disable SYSLIB0014 // ServicePointManager is obsolete, and still used.
    public static void ProcessWide() =>
        ServicePointManager.ServerCertificateValidationCallback += (sender, certificate, chain, errors) => true; // expect: WRD5004
#pragma warning restore SYSLIB0014

    // ---- Not reported ----

    public static HttpClientHandler ChecksErrors() => new()
    {
        ServerCertificateCustomValidationCallback = (message, certificate, chain, errors) => errors == SslPolicyErrors.None,
    };

    public static HttpClientHandler Pinned() => new()
    {
        ServerCertificateCustomValidationCallback = (message, certificate, chain, errors) =>
            errors == SslPolicyErrors.None
            || certificate?.GetCertHashString(HashAlgorithmName.SHA256) == PinnedThumbprint,
    };

    public static HttpClientHandler AlwaysFalse() => new()
    {
        ServerCertificateCustomValidationCallback = (message, certificate, chain, errors) => false,
    };
}
