using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.Security.SqlBuiltFromStringsAnalyzer>;

namespace Warden.Tests.Security;

public class SqlBuiltFromStringsTests
{
    private static string Code(string body) => $$"""
        using System;
        using System.Data;
        using System.Data.Common;
        using Dapper;
        using Microsoft.Data.SqlClient;

        enum Status { Active, Closed }

        class User
        {
        }

        class Repository
        {
            const string Table = "Users";

        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.Dapper, Stubs.SqlClient);

    // Reported

    [Fact]
    public async Task Dapper_with_interpolated_string_is_reported()
    {
        await VerifyAsync("""
                object Find(IDbConnection db, string name) =>
                    db.Query<User>({|WRD5001:$"SELECT * FROM Users WHERE Name = '{name}'"|});
            """);
    }

    [Fact]
    public async Task Dapper_with_concatenation_is_reported()
    {
        await VerifyAsync("""
                int Delete(IDbConnection db, string name) =>
                    db.Execute({|WRD5001:"DELETE FROM Users WHERE Name = '" + name + "'"|});
            """);
    }

    [Fact]
    public async Task Dapper_async_and_CommandDefinition_are_reported()
    {
        await VerifyAsync("""
                async void Run(IDbConnection db, string name)
                {
                    await db.QueryAsync<User>({|WRD5001:$"SELECT * FROM Users WHERE Name = '{name}'"|});
                    var definition = new CommandDefinition({|WRD5001:"SELECT * FROM Users WHERE Name = '" + name + "'"|});
                }
            """);
    }

    [Fact]
    public async Task Sql_built_in_a_local_variable_is_reported()
    {
        await VerifyAsync("""
                object Find(IDbConnection db, string name)
                {
                    var sql = $"SELECT * FROM Users WHERE Name = '{name}'";
                    return db.Query<User>({|WRD5001:sql|});
                }
            """);
    }

    [Fact]
    public async Task String_Format_is_reported()
    {
        await VerifyAsync("""
                object Find(IDbConnection db, string name) =>
                    db.Query<User>({|WRD5001:string.Format("SELECT * FROM Users WHERE Name = '{0}'", name)|});
            """);
    }

    [Fact]
    public async Task SqlCommand_constructor_is_reported()
    {
        await VerifyAsync("""
                SqlCommand Create(string name) => new SqlCommand({|WRD5001:$"SELECT * FROM Users WHERE Name = '{name}'"|});
            """);
    }

    [Fact]
    public async Task CommandText_assignment_is_reported()
    {
        await VerifyAsync("""
                void Run(DbConnection connection, string name)
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = {|WRD5001:"SELECT * FROM Users WHERE Name = '" + name + "'"|};
                }
            """);
    }

    [Fact]
    public async Task String_Concat_is_reported()
    {
        await VerifyAsync("""
                object Find(IDbConnection db, string email) =>
                    db.Query<User>({|WRD5001:string.Concat("SELECT * FROM Users WHERE Email = '", email, "'")|});
            """);
    }

    [Fact]
    public async Task Nested_interpolation_is_reported()
    {
        await VerifyAsync("""
                object Find(IDbConnection db, string name) =>
                    db.Query<User>({|WRD5001:"SELECT * FROM Users WHERE " + $"Name = '{name}'"|});
            """);
    }

    // Not reported

    [Fact]
    public async Task Parameters_are_not_reported()
    {
        await VerifyAsync("""
                object Find(IDbConnection db, string name) =>
                    db.Query<User>("SELECT * FROM Users WHERE Name = @name", new { name });
            """);
    }

    [Fact]
    public async Task Constants_are_not_reported()
    {
        await VerifyAsync("""
                object All(IDbConnection db) => db.Query<User>($"SELECT * FROM {Table} WHERE Id > 0");
                object Some(IDbConnection db) => db.Query<User>("SELECT * FROM " + Table + " WHERE Id > 0");
            """);
    }

    [Fact]
    public async Task Numbers_dates_guids_and_enums_are_not_reported()
    {
        await VerifyAsync("""
                object Find(IDbConnection db, int id, Guid key, DateTime since, Status status, long? max) =>
                    db.Query<User>($"SELECT * FROM Users WHERE Id = {id} AND Key = '{key}' AND Created > '{since}' AND Status = {(int)status} AND Max = {max}");
            """);
    }

    [Fact]
    public async Task Nameof_is_not_reported()
    {
        await VerifyAsync("""
                object All(IDbConnection db) => db.Query<User>($"SELECT * FROM {nameof(User)}s");
            """);
    }

    [Fact]
    public async Task Sql_built_over_several_statements_is_not_reported()
    {
        // A documented limitation: only the declaration of a variable is followed.
        await VerifyAsync("""
                object Find(IDbConnection db, string name)
                {
                    var sql = "SELECT * FROM Users";
                    sql += $" WHERE Name = '{name}'";
                    return db.Query<User>(sql);
                }
            """);
    }

    [Fact]
    public async Task EF_Core_FromSqlRaw_is_left_to_EF_Cores_own_analyzer()
    {
        await Verify.VerifyAnalyzerAsync("""
            using System.Linq;
            using Microsoft.EntityFrameworkCore;

            class User
            {
            }

            class Repository
            {
                IQueryable<User> Find(DbSet<User> users, string name) => users.FromSqlRaw($"SELECT * FROM Users WHERE Name = '{name}'");
            }
            """, Stubs.EntityFrameworkCore, Stubs.EntityFrameworkCoreRelational);
    }

    [Fact]
    public async Task Strings_that_are_not_sql_are_not_reported()
    {
        await VerifyAsync("""
                string Greeting(string name) => $"Hello {name}";
            """);
    }

    // Configured SQL methods (warden.sql_methods)

    private const string SqlHelper = """
        static class Sql
        {
            public static int Run(this System.Data.IDbConnection connection, string sql) => 0;
            public static int RunWithTimeout(int timeout, string query) => 0;
            public static int Log(string message) => 0;
        }
        """;

    [Fact]
    public async Task Configured_helper_is_reported()
    {
        await Verify.VerifyAnalyzerWithOptionsAsync(
            Code("""
                int Delete(IDbConnection db, string name) =>
                    db.Run({|WRD5001:$"DELETE FROM Users WHERE Name = '{name}'"|});

                int Count(string table) =>
                    Sql.RunWithTimeout(30, {|WRD5001:"SELECT COUNT(*) FROM " + table|});
            """),
            "warden.sql_methods = Sql.Run*",
            Stubs.Dapper,
            Stubs.SqlClient,
            SqlHelper);
    }

    [Fact]
    public async Task Unconfigured_helper_is_not_reported()
    {
        await Verify.VerifyAnalyzerWithOptionsAsync(
            Code("""
                int Delete(IDbConnection db, string name) =>
                    db.Run($"DELETE FROM Users WHERE Name = '{name}'");

                int Note(string name) => Sql.Log("Deleted " + name);
            """),
            "warden.sql_methods = Sql.RunWithTimeout",
            Stubs.Dapper,
            Stubs.SqlClient,
            SqlHelper);
    }
}
