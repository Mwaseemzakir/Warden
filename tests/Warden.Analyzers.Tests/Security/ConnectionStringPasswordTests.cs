using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.ConnectionStringPasswordAnalyzer>;

namespace Warden.Tests.Security;

public class ConnectionStringPasswordTests
{
    private static string Code(string body) => $$"""
        using System;
        using Microsoft.Data.SqlClient;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.Extensions.Hosting;

        class Connection
        {
            public string ConnectionString { get; set; }
        }

        static class Setup
        {
            private const string Shop = "Server=db;Database=Shop;User Id=app;Password=Sup3rS3cret!";

        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.EntityFrameworkCoreContext, Stubs.SqlClient, Stubs.AspNetCoreBuilder);

    // Reported

    [Fact]
    public async Task Literal_passed_to_UseSqlServer_is_reported()
    {
        await VerifyAsync("""
                static void Configure(DbContextOptionsBuilder options) =>
                    options.UseSqlServer({|WRD5013:"Server=db;Database=Shop;User Id=app;Password=Sup3rS3cret!"|});
            """);
    }

    [Fact]
    public async Task Constant_is_reported_where_it_is_used()
    {
        await VerifyAsync("""
                static void Configure(DbContextOptionsBuilder options) => options.UseSqlServer({|WRD5013:Shop|});
            """);
    }

    [Fact]
    public async Task Interpolated_string_with_a_written_password_is_reported()
    {
        await VerifyAsync("""
                static void Configure(DbContextOptionsBuilder options, string host) =>
                    options.UseSqlServer({|WRD5013:$"Server={host};Database=Shop;Pwd=Sup3rS3cret!"|});
            """);
    }

    [Fact]
    public async Task ConnectionString_property_is_reported()
    {
        await VerifyAsync("""
                static Connection Create() => new() { ConnectionString = {|WRD5013:"Host=db;Username=app;Password='p;ss'"|} };
            """);
    }

    // Not reported

    [Fact]
    public async Task Password_from_a_variable_is_not_reported()
    {
        await VerifyAsync("""
                static void Configure(DbContextOptionsBuilder options, string password) =>
                    options.UseSqlServer($"Server=db;Database=Shop;User Id=app;Password={password}");
            """);
    }

    [Fact]
    public async Task Integrated_security_is_not_reported()
    {
        await VerifyAsync("""
                static void Configure(DbContextOptionsBuilder options) =>
                    options.UseSqlServer("Server=db;Database=Shop;Integrated Security=true");
            """);
    }

    [Fact]
    public async Task Placeholders_and_empty_passwords_are_not_reported()
    {
        await VerifyAsync("""
                static void Configure(DbContextOptionsBuilder options)
                {
                    options.UseSqlServer("Server=db;User Id=app;Password=<your-password>");
                    options.UseSqlServer("Server=db;User Id=app;Password=;");
                    options.UseSqlServer("Server=db;User Id=app;Password=${DB_PASSWORD}");
                }
            """);
    }

    [Fact]
    public async Task Local_default_inside_a_development_check_is_not_reported()
    {
        await VerifyAsync("""
                static void Configure(DbContextOptionsBuilder options, IHostEnvironment environment)
                {
                    if (environment.IsDevelopment())
                    {
                        options.UseSqlServer("Server=localhost;User Id=sa;Password=Local_Dev_1");
                    }
                }
            """);
    }

    [Fact]
    public async Task Other_string_parameters_are_not_reported()
    {
        await VerifyAsync("""
                static void Log() => Console.WriteLine("Password=hunter2");
            """);
    }
}
