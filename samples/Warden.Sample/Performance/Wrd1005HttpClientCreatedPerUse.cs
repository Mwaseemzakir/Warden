using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Warden.Sample.Performance;

/// <summary>
/// WRD1005: an HttpClient created and disposed for each request. Nothing here sends a request.
/// </summary>
public static class Wrd1005HttpClientCreatedPerUse
{
    /// <summary>
    /// One client for the whole app. Its handler closes connections after two minutes, so DNS changes are picked up
    /// (a static client with the default handler never sees them: WRD2004).
    /// </summary>
    private static readonly HttpClient SharedClient = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) })
    {
        Timeout = TimeSpan.FromSeconds(10),
    };

    /// <summary>Recycles connections every two minutes, so DNS changes are picked up.</summary>
    private static readonly SocketsHttpHandler SharedHandler = new() { PooledConnectionLifetime = TimeSpan.FromMinutes(2) };

    // ---- Reported ----

    public static async Task<string> GetAsync(Uri uri)
    {
        using var client = new HttpClient(); // expect: WRD1005
        return await client.GetStringAsync(uri);
    }

    public static async Task<bool> IsUpAsync(Uri uri)
    {
        using (var client = new HttpClient(new SocketsHttpHandler())) // expect: WRD1005
        {
            using var response = await client.GetAsync(uri);
            return response.IsSuccessStatusCode;
        }
    }

    // ---- Not reported ----

    public static Task<string> SharedAsync(Uri uri) => SharedClient.GetStringAsync(uri);

    public static async Task<string> SharedHandlerAsync(Uri uri)
    {
        using var client = new HttpClient(SharedHandler, disposeHandler: false);
        return await client.GetStringAsync(uri);
    }

    /// <summary>IHttpClientFactory pools the handlers behind each injected HttpClient.</summary>
    public static IServiceCollection AddWeather(IServiceCollection services)
    {
        services.AddHttpClient<WeatherClient>(client => client.BaseAddress = new Uri("https://weather.example/"));
        return services;
    }

    public sealed class WeatherClient(HttpClient client)
    {
        public Task<string> TodayAsync(string city) => client.GetStringAsync("today/" + Uri.EscapeDataString(city));
    }
}
