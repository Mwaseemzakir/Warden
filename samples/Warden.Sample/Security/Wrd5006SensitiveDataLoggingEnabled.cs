using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Warden.Sample.Data;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5006: Entity Framework Core sensitive data logging turned on in every environment.
/// </summary>
public static class Wrd5006SensitiveDataLoggingEnabled
{
    // ---- Reported ----

    public static IServiceCollection Always(IServiceCollection services) =>
        services.AddDbContext<ShopContext>(options => options
            .UseInMemoryDatabase("shop")
            .EnableSensitiveDataLogging()); // expect: WRD5006

    public static DbContextOptions<ShopContext> BuiltDirectly() =>
        new DbContextOptionsBuilder<ShopContext>()
            .UseInMemoryDatabase("shop")
            .EnableSensitiveDataLogging(true) // expect: WRD5006
            .Options;

    // ---- Not reported ----

    public static IServiceCollection FromEnvironment(IServiceCollection services, IHostEnvironment environment) =>
        services.AddDbContext<ShopContext>(options => options
            .UseInMemoryDatabase("shop")
            .EnableSensitiveDataLogging(environment.IsDevelopment()));

    public static IServiceCollection InsideCheck(IServiceCollection services, IHostEnvironment environment)
    {
        services.AddDbContext<ShopContext>(options =>
        {
            options.UseInMemoryDatabase("shop");
            if (environment.IsDevelopment())
            {
                options.EnableSensitiveDataLogging();
            }
        });

        return services;
    }
}
