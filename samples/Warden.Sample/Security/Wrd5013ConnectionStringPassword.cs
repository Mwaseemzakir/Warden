using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5013: a database password written in the source code. It is in every clone of the repository, in its
/// history after it is removed, and in the compiled assembly; and changing it needs a new release.
/// </summary>
public static class Wrd5013ConnectionStringPassword
{
    // ---- Reported ----

    public static SqlConnection Literal() =>
        new("Server=db.example.com;Database=Shop;User Id=shop;Password=Sup3r-Secret!"); // expect: WRD5013

    public static SqlConnection Interpolated(string server)
    {
        var connection = new SqlConnection();
        connection.ConnectionString = $"Server={server};Database=Shop;User Id=shop;Pwd=Sup3r-Secret!"; // expect: WRD5013
        return connection;
    }

    // ---- Not reported ----

    /// <summary>From configuration: user secrets in development, environment variables or a vault in production.</summary>
    public static SqlConnection FromConfiguration(IConfiguration configuration) =>
        new(configuration.GetConnectionString("Shop"));

    public static SqlConnection IntegratedSecurity() =>
        new("Server=db.example.com;Database=Shop;Integrated Security=true;Encrypt=true");

    public static SqlConnection PasswordFromElsewhere(string server, string password) =>
        new($"Server={server};Database=Shop;User Id=shop;Password={password}");
}
