using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace Warden.Sample.Reliability;

/// <summary>
/// WRD2004: a static HttpClient with the default handler. Its connections stay open for the life of the process, so
/// when the service behind a host name moves to a new IP address (a failover, a blue-green deploy), the client keeps
/// calling the old one.
/// </summary>
public static class Wrd2004StaticHttpClientIgnoresDns
{
    // ---- Reported ----

    private static readonly HttpClient Default = new(); // expect: WRD2004

    private static readonly HttpClient WithOldHandler = new(new HttpClientHandler { UseCookies = false }); // expect: WRD2004

    // ---- Not reported ----

    /// <summary>Connections are closed after two minutes, so a new one looks the name up again.</summary>
    private static readonly HttpClient Refreshed = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });

    public static Task<string> PingAsync() => Default.GetStringAsync("https://status.example.com");

    public static Task<string> PingWithoutCookiesAsync() => WithOldHandler.GetStringAsync("https://status.example.com");

    public static Task<string> PingRefreshedAsync() => Refreshed.GetStringAsync("https://status.example.com");
}
